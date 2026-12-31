# Architecture

FileBoxer is a library, and two programs that use it: a command line and a desktop application. This document explains how they are organised, how a
change travels through the code, and where to add things. The bytes of a virtual disk are in [disk-format.md](disk-format.md).

- [The projects](#the-projects)
- [The library](#the-library)
- [How it works](#how-it-works)
- [Errors](#errors)
- [The command line](#the-command-line)
- [The desktop application](#the-desktop-application)
- [The tests](#the-tests)
- [The install packages](#the-install-packages)
- [How to add something](#how-to-add-something)
- [Decisions](#decisions)

## The projects

```
src/
  FileBoxer/           the library: everything about virtual disks
  FileBoxer.Shell/     opens .fbox files with the application (Linux and Windows)
  FileBoxer.Cli/       fbox, the command line
  FileBoxer.Desktop/   the Avalonia application
tests/                 one test project for each of the library, the command line and the application
packaging/             the install packages of each operating system
```

```mermaid
flowchart TD
    D[FileBoxer.Desktop<br>Avalonia] --> L[FileBoxer<br>the library]
    D --> S[FileBoxer.Shell<br>file associations]
    C[FileBoxer.Cli<br>System.CommandLine] --> L
    C --> S
```

The arrows only go down. The library knows nothing about the interfaces, does not write to the console and has no packages.

- **The layers of the library are folders, not projects.** Nobody would use the encryption without the rest, and the parts change together. In a
  single assembly, clusters and keys can be `internal`, and only the useful part is public.
- **One package.** Other people install `FileBoxer` and nothing else.
- **`src` and `tests`** separate what is delivered from what is not. The settings that all projects share are in `Directory.Build.props`, and the
  versions of packages in `Directory.Packages.props`.

A folder should become a project when it needs a dependency that the others should not have, or when somebody wants it alone. That is why
`FileBoxer.Shell` is separate: it changes the settings of the user's desktop, which a library must not do. It does not support macOS.

## The library

`VirtualDisk` is the entrance. It gives access to services with a single purpose, each with an interface:

```mermaid
flowchart TD
    V[VirtualDisk] --> F["Files<br>IVirtualFileSystem"] & R["RecycleBin<br>IRecycleBin"] & T["Transfer<br>IFileTransfer"] & Q["Finder<br>IFileFinder"] & M["Maintenance<br>IDiskMaintenance"]
    F & R & T & Q --> X[FileTree<br>finds and changes entries]
    X --> S[DiskSession<br>state, lock and saving]
    M --> S
    S --> B[BlobStore<br>contents in clusters]
    S --> A[ClusterAllocator<br>free space]
    B --> K[BlockFormat<br>one block]
    K --> Z[ICompressor]
    K --> P[IBlockProtector<br>encryption or checksum]
    B --> D[DiskFile<br>the file in the computer]
```

Only the first two rows are public. This is what each folder has:

| Folder | Purpose | Start reading at |
|---|---|---|
| `FileSystem` | The tree of entries, the operations on it, the recycle bin, and saving | `DiskSession` |
| `Storage` | The header, the superblocks, the allocation of clusters and the blobs with the contents of files | `BlobStore` |
| `Security` | Deriving keys, wrapping the master key, and encrypting or verifying blocks | `AeadProtectorFactory` |
| `Compression` | Compressing blocks | `Compressors` |
| `Transfer` | Importing from the computer and exporting to it | `FileTransfer` |
| `Search` | Patterns and filters | `FileFinder` |
| `Maintenance` | Verifying and defragmenting disks, and backups | `DiskMaintenance` |

These are the types that appear everywhere:

| Type | What it is |
|---|---|
| `DiskSession` | An open disk. All services share it. It has the lock, and is the only one that saves |
| `DiskState` | Everything that can change and is saved: the label, the tree and the recycle bin |
| `Node` | A file or directory of the tree. `internal`, and it can change |
| `VirtualEntry` | A description of a file or directory for who uses the library. It never changes, even if the disk does |
| `DiskPath` | A path that was already validated and normalised |
| `Blob` | Where some contents are, and the salt of their key. It never changes, so copies of a file share it |

The difference between `Node` and `VirtualEntry` is important: nobody outside the library can reach the tree, so nobody can change it without the lock.

## How it works

### Opening a disk

The whole tree of names, dates and folders is read to memory, but not the contents of the files. Therefore listing and searching do not read the disk
file, and the memory in use depends on the number of files and not on their size.

### Changing a disk

Every change goes through `DiskSession.Change`, which saves it or undoes it. This is what happens in
`disk.Files.WriteAllText("/notes.txt", "Hello")`:

```mermaid
sequenceDiagram
    participant U as Caller
    participant F as VirtualFileSystem
    participant S as DiskSession
    participant B as BlobStore
    participant D as Disk file
    U->>F: WriteFile
    F->>S: Change
    activate S
    Note over S: Takes the lock
    S->>B: Write the contents
    B->>D: Blocks, in free clusters
    Note over S: Changes the tree<br>in memory
    S->>D: The metadata, in free clusters
    S->>D: Flush, superblock, flush
    Note over S: Releases the lock
    deactivate S
    S-->>U: Changed event
    S-->>U: FileEntry
```

If anything fails before the superblock, the session reads the previous state again from the disk file, where it is still intact. There is no code to
undo each operation.

### Transactions

Without a transaction, each change is saved on its own. Inside one, the changes stay in memory until `Commit`:

```csharp
using DiskTransaction transaction = disk.BeginTransaction();
disk.Files.CreateDirectory("/2024");
disk.Files.Move("/january", "/2024/january");
transaction.Commit();   // Without this, Dispose undoes both changes.
```

The contents of new files are written immediately, but nothing refers to them until the commit. Saving writes all the metadata, so a transaction is
also much faster for many small changes.

### Reading files

`OpenRead` returns a stream that decrypts one block at a time, and can go directly to any position. If the file is deleted or replaced in the meantime,
the stream still gives the previous contents: the session does not reuse their clusters until it is closed.

### Threads

One lock protects a disk, so it can be used from several threads.

- Reading the stream of a file does not hold the lock.
- Everything else does, including long operations such as importing, exporting and verifying. Others wait for them.
- A transaction belongs to the disk, and not to a thread. What other threads change while it is open is part of it too.
- `Changed` occurs after saving, outside the lock, in the thread that made the change.

A file can be opened by one process to write, or by several to read.

## Errors

Errors are exceptions, and each kind has its type. The command line shows the message of the exception, in English, and the application chooses a text
in the language of the user by its type:

| Exception | Exit code of `fbox` | In the application |
|---|---|---|
| `InvalidDiskOperationException` | 1 | A message |
| `InvalidEntryPathException` | 2 | A message |
| `EntryNotFoundException` | 3 | A message |
| `EntryAlreadyExistsException`, `HostFileExistsException`, `ReadOnlyEntryException` | 4 | Asks whether to continue, when adding, copying or deleting |
| `InvalidPasswordException` | 5 | Asks again |
| `DiskFullException` | 6 | A message |
| `DiskCorruptedException`, `InvalidDiskFormatException`, `UnsupportedDiskVersionException` | 7 | A message |
| A type that nobody expects, such as `NullReferenceException` | Not handled | A mistake in the code: offers to save a report |

All those of the library derive from `VirtualDiskException`, which is an `IOException`. `HostFileExistsException`, about files of the computer, is only an
`IOException`. All the exit codes are in [cli.md](cli.md).

## The command line

`Program` only creates a `CommandLineApplication`, which builds the commands, runs one and converts exceptions to exit codes.

| Part | Purpose |
|---|---|
| `Commands/` | Groups of related commands. Each one implements `ICommandGroup` |
| `GlobalOptions` | What all commands share: passwords, JSON, quiet mode, and opening the disk |
| `ITerminal` | The input, the outputs, the questions and the environment variables. Tests replace it |

A command does not write directly. It gives its result to `GlobalOptions.Show` or `Confirm`, which write JSON or text.

## The desktop application

It follows MVVM, with the CommunityToolkit:

```mermaid
flowchart LR
    V[Views<br>XAML] -->|bindings and<br>commands| M[View models]
    M --> L[FileBoxer]
    M --> I[IDialogService<br>ISettingsStore<br>IFileAssociation]
    I -.-> R[Real windows,<br>files and system]
    I -.-> F[Fakes in tests]
```

| Folder | Purpose |
|---|---|
| `ViewModels` | `MainViewModel` has the open disks, and there is a `DiskViewModel` for each one |
| `ViewModels/Dialogs` | One for each dialog, derived from `DialogViewModel` |
| `Views`, `Controls` | What is drawn, and handling the mouse, the keyboard and dragging |
| `Services` | Dialogs, settings, the clipboard, the log, and running long operations |
| `Localization` | The texts in each language, and how to show errors, dates and sizes |

- **View models do not know any control.** They ask for dialogs and file pickers through `IDialogService`, so tests answer them without a window.
- **Every dialog is a view model** shown by the same `DialogWindow`. `ViewLocator` lists which view belongs to which view model.
- **Long operations go through `OperationRunner`.** It runs them outside the interface thread, one at a time for each disk, shows the progress, allows
  cancelling and explains the errors that are expected.
- **Texts are in `Localization/Strings*.resx`.** `{l:Tr Key}` in XAML follows changes of language without restarting.
- **`App.axaml.cs` puts everything together.** There is no dependency injection container, because one method is enough.

## The tests

| Project | How it tests |
|---|---|
| `FileBoxer.Tests` | Real disks in a temporary folder, with a clock that the test controls. It also damages files on purpose, to check that it is noticed |
| `FileBoxer.Cli.Tests` | Runs whole commands with a `FakeTerminal`, and checks the output and the exit code |
| `FileBoxer.Desktop.Tests` | View models with fake dialogs, and real windows without a screen, using Avalonia Headless |

The tests of the application also check that every text exists in every language.

## The install packages

Every package has both applications and the .NET runtime, in one folder that `packaging/publish.sh` creates. The rest of `packaging` puts that folder in
the format of each system:

| Folder | Package | Tool | Builds on |
|---|---|---|---|
| `linux` | deb and rpm | nFPM | Linux |
| `flatpak` | Flatpak | flatpak-builder | Linux |
| `snap` | Snap | snapcraft, after `prepare.sh` | Linux |
| `windows` | MSI | WiX, whose licence the project accepts | Windows |
| `macos` | pkg | The tools of Xcode | macOS |

`packaging/test.sh` checks a package that is installed. The Package workflow builds and tests all of them, and adds them to a release.

The packages declare the association of `.fbox` files. They have a file called `installed-package`, which tells `FileBoxer.Shell` not to change it.

## How to add something

### A search filter

Implement `IEntryFilter`. The finder does not need to know it, so it can even be outside the library:

```csharp
public sealed class ExtensionFilter(string extension) : IEntryFilter {
    public bool Matches(VirtualEntry entry) {
        return entry is FileEntry && entry.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
    }
}

IReadOnlyList<VirtualEntry> photos = disk.Finder.Find(new SearchQuery { Filters = [new ExtensionFilter(".jpg")] });
```

### A compression or encryption algorithm

1. Add a value to `CompressionType` or `EncryptionType`. The number is written to disks, so it can never change.
2. Implement `ICompressor`, and add it to `Compressors.Create`. For encryption, implement `IBlockProtector`, and add it to
   `AeadProtectorFactory.Create`.
3. Add it to the lists of `NewDiskViewModel`. The command line finds it alone.
4. Describe it in [disk-format.md](disk-format.md). The implementations in other languages also need it to open those disks.

### A command

Add it to one of the groups in `Commands`, or create a group and add it to the list in `CommandLineApplication`.

### A dialog

1. Create a view model derived from `DialogViewModel`, and its view in `Views/Dialogs`.
2. Add both to `ViewLocator`.
3. Show it with `IDialogService.ShowAsync`, and check `IsAccepted` afterwards.

### An operation on files

Add it to `IVirtualFileSystem`, and implement it inside `session.Change` if it changes the disk, or `session.Read` if it does not. Check everything that
can fail before changing the tree, and call `session.Report` so that the `Changed` event includes it.

## Decisions

| Decision | Why |
|---|---|
| The tree of entries is in memory, and is saved whole | Searching and listing never read the disk, and one small write is enough to go from one complete state to the next. The cost is that saving takes longer with more entries, so many changes should share a transaction |
| Copies of a file share its contents | Copying is immediate and takes almost no space |
| Compress, and then encrypt | Encrypted data cannot be compressed |
| A random key for each disk and for each file | Equal contents do not look equal, and changing the password does not encrypt everything again |
| Authenticated encryption: AES-256-GCM and ChaCha20-Poly1305 | It also detects changes |
| Copy on write | A crash cannot destroy the disk |
| Defragmenting writes a new disk file next to the current one, with the data still encrypted | Decrypted files never reach the temporary folder |
| Searching is one pass, with cheap checks first | Speed |
| Paths are compared by segment | `/foobar` is not inside `/foo` |
| Recycled entries have identifiers | Any name can be recycled, more than once |
| Typed exceptions | The caller can tell what happened |
| Importing skips links to folders and reads links to files | Following links to folders may never end |
| Deleting read-only files needs a confirmation, or `--force` in the command line | Safety |
| Error reports are saved in a file, and the user decides what to do with them | Privacy |
