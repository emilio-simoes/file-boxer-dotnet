# Instructions for coding agents

FileBoxer keeps files in virtual disks: a library, a command line (`fbox`) and an Avalonia application. This is the .NET implementation.

Read [docs/architecture.md](docs/architecture.md) before changing the structure, and [docs/disk-format.md](docs/disk-format.md) before changing
what is written to a disk.

## Commands

```sh
dotnet build
dotnet test                                                     # everything
dotnet test tests/FileBoxer.Tests                               # one project
dotnet test tests/FileBoxer.Tests --filter "Name=<test name>"   # one test
```

After changing a view, set `FILEBOXER_SCREENSHOTS` to an existing folder, run `tests/FileBoxer.Desktop.Tests` and look at the images.

## Boundaries

- `src/FileBoxer` has no packages, does not write to the console and knows nothing about the interfaces. Only what its users need is `public`.
- View models do not use controls. They ask for dialogs and file pickers through `IDialogService`.
- Changes to the user's desktop, such as file associations, belong in `src/FileBoxer.Shell`.

## The disk format

It is a contract: implementations in other languages must read the same disks.

- Do not change what is written to a disk or a backup unless the task asks for it.
- If it changes, update `docs/disk-format.md` in the same commit, and ask whether the version of the format must change.
- Data read from a disk is not trusted. Validate it, and throw an exception derived from `VirtualDiskException`.

## Conventions

- Warnings are errors, and `.editorconfig` has the code style.
- Versions of packages go in `Directory.Packages.props`, and settings that all projects share in `Directory.Build.props`.
- Tests use NUnit, and their names are sentences: `Disks_with_an_unknown_version_are_rejected`. Tests of the library that need a disk derive from
  `DiskTest`, and those of the application from `DesktopTest`.
- Texts of the application go in all the `src/FileBoxer.Desktop/Localization/Strings*.resx` files. Tests fail if one is missing or unused.
- Documentation is short and in plain British English. Update it together with the behaviour that it describes.
