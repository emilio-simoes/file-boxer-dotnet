using System.Text;
using FileBoxer.Storage;

namespace FileBoxer.FileSystem;

/// <summary>Converts the state of a disk to and from its stored form, described in docs/disk-format.md.</summary>
internal static class DiskStateSerializer {
    private const byte FormatVersion = 1;
    private const byte FileMarker = 0;
    private const byte DirectoryMarker = 1;

    public static void Write(DiskState state, Stream stream) {
        using BinaryWriter writer = new(stream, Encoding.UTF8, true);
        writer.Write(FormatVersion);
        writer.Write(state.Label);
        writer.Write(state.Owner);
        writer.Write(state.MaximumLength);
        writer.Write7BitEncodedInt(state.ApplicationData.Length);
        writer.Write(state.ApplicationData);

        Dictionary<Blob, int> blobs = [];
        foreach (Blob blob in state.Blobs()) {
            blobs.Add(blob, blobs.Count + 1);
        }

        writer.Write7BitEncodedInt(blobs.Count);
        foreach (Blob blob in blobs.Keys) {
            WriteBlob(writer, blob);
        }

        WriteNode(writer, state.Root, blobs);
        writer.Write7BitEncodedInt(state.RecycleBin.Count);
        foreach (RecycledNode item in state.RecycleBin) {
            writer.Write(item.Id.ToByteArray(true));
            writer.Write(item.OriginalPath.Value);
            writer.Write(item.RecycledOn.UtcTicks);
            WriteNode(writer, item.Node, blobs);
        }
    }

    public static DiskState Read(Stream stream) {
        try {
            using BinaryReader reader = new(stream, Encoding.UTF8, true);
            byte version = reader.ReadByte();
            if (version != FormatVersion) {
                throw new UnsupportedDiskVersionException($"Version {version} of the file system is not supported.");
            }

            string label = reader.ReadString();
            string owner = reader.ReadString();
            long maximumLength = reader.ReadInt64();
            int applicationDataLength = ReadCount(reader);
            if (applicationDataLength > VirtualDisk.MaximumApplicationDataLength) {
                throw new InvalidDataException("The application data is too long.");
            }

            byte[] applicationData = reader.ReadBytes(applicationDataLength);
            List<Blob> blobs = [];
            for (int remaining = ReadCount(reader); remaining > 0; remaining--) {
                blobs.Add(ReadBlob(reader));
            }

            DiskState state = new() {
                Label = label,
                Owner = owner,
                MaximumLength = maximumLength,
                ApplicationData = applicationData,
                Root = ReadNode(reader, blobs, 0) as DirectoryNode ?? throw new InvalidDataException("The root is not a directory.")
            };

            for (int remaining = ReadCount(reader); remaining > 0; remaining--) {
                state.RecycleBin.Add(new RecycledNode(new Guid(reader.ReadBytes(16), true), DiskPath.Parse(reader.ReadString()),
                    ReadDate(reader), ReadNode(reader, blobs, 1)));
            }

            return state;
        } catch (Exception e) when (e is EndOfStreamException or InvalidDataException or FormatException or ArgumentException or
            InvalidEntryPathException) {
            throw new DiskCorruptedException("The file system of the virtual disk is damaged.", e);
        }
    }

    private static void WriteBlob(BinaryWriter writer, Blob blob) {
        writer.Write(blob.Salt);
        writer.Write7BitEncodedInt64(blob.Length);
        writer.Write7BitEncodedInt64(blob.StoredLength);
        writer.Write(blob.IsCompressed);
        writer.Write7BitEncodedInt(blob.Extents.Count);
        foreach (Extent extent in blob.Extents) {
            writer.Write7BitEncodedInt64(extent.Start);
            writer.Write7BitEncodedInt64(extent.Count);
        }
    }

    private static Blob ReadBlob(BinaryReader reader) {
        byte[] salt = reader.ReadBytes(Blob.SaltSize);
        long length = reader.Read7BitEncodedInt64();
        long storedLength = reader.Read7BitEncodedInt64();
        bool isCompressed = reader.ReadBoolean();
        List<Extent> extents = [];
        for (int remaining = ReadCount(reader); remaining > 0; remaining--) {
            Extent extent = new(reader.Read7BitEncodedInt64(), reader.Read7BitEncodedInt64());
            if (extent.Start < 0 || extent.Count <= 0 || extent.End < 0) {
                throw new InvalidDataException("Invalid extent.");
            }

            extents.Add(extent);
        }

        if (salt.Length != Blob.SaltSize || length <= 0 || storedLength <= 0) {
            throw new InvalidDataException("Invalid contents.");
        }

        return new Blob(salt, length, storedLength, isCompressed, extents);
    }

    private static void WriteNode(BinaryWriter writer, Node node, Dictionary<Blob, int> blobs) {
        writer.Write(node is DirectoryNode ? DirectoryMarker : FileMarker);
        writer.Write(node.Name);
        writer.Write((byte)node.Attributes);
        writer.Write(node.Owner);
        writer.Write(node.CreatedOn.UtcTicks);
        writer.Write(node.ModifiedOn.UtcTicks);
        writer.Write(node.AccessedOn.UtcTicks);
        if (node is DirectoryNode directory) {
            writer.Write7BitEncodedInt(directory.Children.Count);
            foreach (Node child in directory.Children) {
                WriteNode(writer, child, blobs);
            }
        } else if (node is FileNode file) {
            writer.Write7BitEncodedInt(file.Content is null ? 0 : blobs[file.Content]);
        }
    }

    private static Node ReadNode(BinaryReader reader, List<Blob> blobs, int depth) {
        if (depth > DiskPath.MaximumDepth) {
            throw new InvalidDataException("There are too many nested directories.");
        }

        byte marker = reader.ReadByte();
        // Names are validated again because they become host file names when they are exported.
        string name = reader.ReadString();
        if (depth > 0) {
            name = DiskPath.NormalizeName(name);
        }

        Node node = marker switch {
            FileMarker      => new FileNode { Name = name },
            DirectoryMarker => new DirectoryNode { Name = name },
            _               => throw new InvalidDataException("Unknown entry.")
        };

        node.Attributes = (EntryAttributes)reader.ReadByte();
        node.Owner = reader.ReadString();
        node.CreatedOn = ReadDate(reader);
        node.ModifiedOn = ReadDate(reader);
        node.AccessedOn = ReadDate(reader);
        if (node is DirectoryNode directory) {
            for (int remaining = ReadCount(reader); remaining > 0; remaining--) {
                if (!directory.TryAdd(ReadNode(reader, blobs, depth + 1))) {
                    throw new InvalidDataException("Two entries have the same name.");
                }
            }
        } else if (node is FileNode file) {
            int index = ReadCount(reader);
            if (index > blobs.Count) {
                throw new InvalidDataException("Unknown contents.");
            }

            file.Content = index == 0 ? null : blobs[index - 1];
        }

        return node;
    }

    private static DateTimeOffset ReadDate(BinaryReader reader) {
        return new DateTimeOffset(reader.ReadInt64(), TimeSpan.Zero);
    }

    private static int ReadCount(BinaryReader reader) {
        int count = reader.Read7BitEncodedInt();
        return count >= 0 ? count : throw new InvalidDataException("Invalid count.");
    }
}
