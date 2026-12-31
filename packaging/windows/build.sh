#!/usr/bin/env bash
# Creates the MSI package in artifacts/packages. It only works on Windows, with Git Bash.
set -euo pipefail
cd "$(dirname "$0")/../.."
version=$(dotnet msbuild src/FileBoxer -getProperty:Version)
packaging/publish.sh win-x64 artifacts/windows/app
dotnet build packaging/windows/FileBoxer.Installer.wixproj --configuration Release --output artifacts/windows/installer \
  -p:Version="$version" -p:Application="$(cygpath -w "$PWD/artifacts/windows/app")"
mkdir -p artifacts/packages
cp "artifacts/windows/installer/fileboxer-dotnet-$version-windows-x64.msi" artifacts/packages/
