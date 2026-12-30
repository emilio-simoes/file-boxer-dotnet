# FileBoxer

A file system that lives in a single file, with optional compression and authenticated encryption. It has no dependencies besides .NET.

```csharp
using FileBoxer;
using FileBoxer.FileSystem;
using FileBoxer.Search;

using VirtualDisk disk = VirtualDisk.Create("private.fbox", new VirtualDiskOptions {
    Label = "Private",
    Compression = CompressionType.Zstandard,
    Encryption = EncryptionType.Aes256Gcm,
    Password = "correct horse battery staple"
});

// Paths use "/". Missing directories are created.
disk.Files.WriteAllText("/Notes/today.txt", "Remember the milk");
string text = disk.Files.ReadAllText("/Notes/today.txt");

// Several changes that happen together, or not at all.
using (DiskTransaction transaction = disk.BeginTransaction()) {
    disk.Files.Copy("/Notes", "/Archive");
    disk.Files.Rename("/Notes/today.txt", "yesterday.txt");
    transaction.Commit();
}

// Search by name, size, dates or a filter of your own.
IReadOnlyList<VirtualEntry> found = disk.Finder.Find(new SearchQuery("*.txt") {
    Filters = [SizeFilter.AtMost(1024), DateFilter.On(DateField.Modified, DateOnly.FromDateTime(DateTime.Today))]
});
```

Open it again with `VirtualDisk.Open("private.fbox", "correct horse battery staple")`.

| Member | What it does |
|---|---|
| `Files` | Creates, reads, writes, moves, copies and deletes files and directories |
| `Transfer` | Imports from and exports to the computer, with progress and cancellation |
| `Finder` | Searches with wildcards, regular expressions, text or exact names, and filters |
| `RecycleBin` | Recycles, restores and deletes |
| `Maintenance` | Defragments, verifies, formats and backs up |
| `BeginTransaction()` | Groups changes |

## Good to know

- A change is on the disk when the method returns. If the process or the computer stops in the middle, the previous state is still there.
- Errors are exceptions: `VirtualDiskException` and the types derived from it, such as `EntryNotFoundException`, `DiskFullException` and
  `InvalidPasswordException`. Problems with files of the computer are `IOException`.
- Paths are case-sensitive.
- A lost password cannot be recovered.
