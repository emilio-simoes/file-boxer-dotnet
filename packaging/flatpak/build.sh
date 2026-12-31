#!/usr/bin/env bash
# Creates the Flatpak bundle in artifacts/packages. It needs flatpak-builder and the Flathub repository, which has the runtime.
set -euo pipefail
cd "$(dirname "$0")/../.."
id=io.github.emilio_simoes.FileBoxerDotnet
version=$(dotnet msbuild src/FileBoxer -getProperty:Version)

rm -rf artifacts/flatpak
packaging/publish.sh linux-x64 artifacts/flatpak/files/app
packaging/linux/desktop-files.sh "$id" fileboxer artifacts/flatpak/files/share
flatpak-builder --user --install-deps-from=flathub --state-dir=artifacts/flatpak/state --repo=artifacts/flatpak/repository \
  artifacts/flatpak/build "packaging/flatpak/$id.yaml"
mkdir -p artifacts/packages
flatpak build-bundle --runtime-repo=https://dl.flathub.org/repo/flathub.flatpakrepo \
  artifacts/flatpak/repository "artifacts/packages/fileboxer-dotnet-$version-linux-x64.flatpak" "$id"
