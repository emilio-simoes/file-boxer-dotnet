# FileBoxer

[![Build](https://github.com/emilio-simoes/file-boxer-dotnet/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/emilio-simoes/file-boxer-dotnet/actions/workflows/build.yml)
[![FileBoxer on NuGet](https://img.shields.io/nuget/v/FileBoxer?label=FileBoxer)](https://www.nuget.org/packages/FileBoxer)
[![FileBoxer.Cli on NuGet](https://img.shields.io/nuget/v/FileBoxer.Cli?label=FileBoxer.Cli)](https://www.nuget.org/packages/FileBoxer.Cli)
[![Licence: MIT](https://img.shields.io/github/license/emilio-simoes/file-boxer-dotnet)](LICENSE)

Keeps files in virtual disks: single files that hold a compressed and encrypted file system. There is a desktop application, a command line tool
and a .NET library, and the first two are built on the third.

This is the .NET implementation. The [format of the disks](docs/disk-format.md) does not depend on the language.

<img src="src/FileBoxer.Desktop/Assets/fileboxer.svg" width="128" alt="">

- **Safe**: AES-256-GCM or ChaCha20-Poly1305. A changed or damaged byte is detected, and a crash never leaves a disk half-written.
- **Compact**: Zstandard or Brotli. The disk only takes the space that its contents need.
- **Complete**: recycle bin, search, backups, defragmentation, attributes, drag and drop, moving files between disks.
- **In your language**: English, Portuguese, French and Spanish.

## Install it

The [releases](https://github.com/emilio-simoes/file-boxer-dotnet/releases) have packages for Windows, Linux and macOS, with the desktop application
and the command line. They are not signed, so [read how to install them](docs/install.md).

To install only the command line, with the .NET 11 SDK:

```sh
dotnet tool install --global FileBoxer.Cli
```

## Use it

To run it from the source, it needs the [.NET 11 SDK](https://dotnet.microsoft.com/download).

```sh
dotnet run --project src/FileBoxer.Desktop            # the desktop application
dotnet run --project src/FileBoxer.Cli -- --help      # the command line
```

With the command line installed:

```sh
export FILEBOXER_PASSWORD=...
fbox create private.fbox --encryption Aes256Gcm --compression Zstandard
fbox add private.fbox ~/Documents
fbox find private.fbox "*.pdf" --json
```

## Work on it

```sh
dotnet build
dotnet test
```

Set `FILEBOXER_SCREENSHOTS` to an existing folder when testing to get an image of every window in every language.

| Document | About |
|---|---|
| [src/FileBoxer/README.md](src/FileBoxer/README.md) | Using the library |
| [docs/install.md](docs/install.md) | Installing the packages on each system |
| [docs/cli.md](docs/cli.md) | The command line: scripts, passwords, exit codes |
| [docs/architecture.md](docs/architecture.md) | The projects and why they are organised this way |
| [docs/disk-format.md](docs/disk-format.md) | The format of a virtual disk, byte by byte |

### Adding a language

1. Copy `src/FileBoxer.Desktop/Localization/Strings.resx` to `Strings.<language>.resx` and translate it.
2. Add the language to `Localizer.Languages`.
3. Add it to the lists in `LocalizationTests`, which check that no text or placeholder is missing.

## Licence

[MIT](LICENSE)
