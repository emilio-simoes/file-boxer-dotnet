# fbox

Keeps files in virtual disks: single files that hold a compressed and encrypted file system. This is the command line of
[FileBoxer](https://github.com/emilio-simoes/file-boxer-dotnet).

It needs .NET 11. To install it:

```sh
dotnet tool install --global FileBoxer.Cli
```

## Use it

```sh
# The password can also be typed when it is needed, or read from a file.
export FILEBOXER_PASSWORD=...

fbox create private.fbox --encryption Aes256Gcm --compression Zstandard
fbox add private.fbox ~/Documents
fbox tree private.fbox
fbox find private.fbox "*.pdf" --json
fbox extract private.fbox /Documents/report.pdf --output ~/Desktop
fbox backup private.fbox private.fbak
```

There are also commands to move, copy, rename, hide and delete files, to use the recycle bin, and to verify and defragment disks. `fbox --help` lists
all of them, and `fbox <command> --help` explains each one.

## Good to know

- Without `--encryption`, a disk is not encrypted.
- A lost password cannot be recovered.
- Results can be JSON, and each kind of error has its own exit code, so it is easy to use in scripts.

The [complete documentation](https://github.com/emilio-simoes/file-boxer-dotnet/blob/main/docs/cli.md) describes every command.
