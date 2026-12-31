#!/usr/bin/env bash
# Prepares artifacts/snap, where snapcraft creates the package.
set -euo pipefail
cd "$(dirname "$0")/../.."
rm -rf artifacts/snap
packaging/publish.sh linux-x64 artifacts/snap/files/app
# In a snap, the command of the desktop entry is the name of the application.
packaging/linux/desktop-files.sh fileboxer-dotnet fileboxer-dotnet artifacts/snap/files/share
# shellcheck disable=SC2016 # snapd replaces the variable
sed -i 's|^Icon=.*|Icon=${SNAP}/share/icons/hicolor/256x256/apps/fileboxer-dotnet.png|' \
  artifacts/snap/files/share/applications/fileboxer-dotnet.desktop
dotnet msbuild src/FileBoxer -getProperty:Version > artifacts/snap/files/version
mkdir -p artifacts/snap/snap
cp packaging/snap/snapcraft.yaml artifacts/snap/snap/snapcraft.yaml
