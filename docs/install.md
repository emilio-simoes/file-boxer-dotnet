# Installing FileBoxer

Each [release](https://github.com/emilio-simoes/file-boxer-dotnet/releases) has these packages. All of them include the desktop application and the
`fbox` command, and none needs .NET. In the commands, replace `<version>` with the version that you downloaded.

| System | File |
|---|---|
| Windows, x64 | `fileboxer-dotnet-<version>-windows-x64.msi` |
| Debian and Ubuntu, x64 | `fileboxer-dotnet-<version>-linux-x64.deb` |
| Fedora, x64 | `fileboxer-dotnet-<version>-linux-x64.rpm` |
| Other Linux systems, x64 | `fileboxer-dotnet-<version>-linux-x64.flatpak` or `.snap` |
| macOS, Apple processors | `fileboxer-dotnet-<version>-macos-arm64.pkg` |

The packages are not signed, so the systems cannot tell who made them. To check that a file is the one that was published, compare it with `SHA256SUMS`,
in the same release:

```sh
sha256sum --check --ignore-missing SHA256SUMS          # Linux
shasum -a 256 fileboxer-dotnet-<version>-macos-arm64.pkg   # macOS
```

```powershell
Get-FileHash fileboxer-dotnet-<version>-windows-x64.msi    # Windows
```

## Windows

Open the file. If Windows shows "Windows protected your PC", choose **More info** and **Run anyway**. Open a new terminal to use `fbox`.

## Linux

```sh
sudo apt install ./fileboxer-dotnet-<version>-linux-x64.deb
sudo dnf install ./fileboxer-dotnet-<version>-linux-x64.rpm
flatpak install --user fileboxer-dotnet-<version>-linux-x64.flatpak
sudo snap install --dangerous fileboxer-dotnet-<version>-linux-x64.snap
```

`--dangerous` only means that the snap does not come from the store.

Flatpak and Snap have another name for the command:

```sh
flatpak run --command=fbox io.github.emilio_simoes.FileBoxerDotnet --help
fileboxer-dotnet.fbox --help
sudo snap alias fileboxer-dotnet.fbox fbox      # to call it fbox
```

The snap can only use files in the home folder that are not hidden. For removable drives, run `sudo snap connect fileboxer-dotnet:removable-media`.

## macOS

Open the file. macOS blocks it the first time. Go to **System Settings**, **Privacy & Security**, and choose **Open Anyway**.

macOS has no uninstaller for packages. To remove FileBoxer:

```sh
sudo rm -r /Applications/FileBoxer.app /usr/local/bin/fbox
sudo pkgutil --forget io.github.emilio-simoes.FileBoxerDotnet
```
