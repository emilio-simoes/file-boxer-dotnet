#!/usr/bin/env bash
# Creates the deb and rpm packages in artifacts/packages. It needs nFPM: https://nfpm.goreleaser.com
set -euo pipefail
cd "$(dirname "$0")/../.."
VERSION=$(dotnet msbuild src/FileBoxer -getProperty:Version)
export VERSION

packaging/publish.sh linux-x64 artifacts/linux/app
rm -rf artifacts/linux/share
packaging/linux/desktop-files.sh fileboxer-dotnet /opt/fileboxer-dotnet/FileBoxer.Desktop artifacts/linux/share
mkdir -p artifacts/packages
for format in deb rpm; do
  nfpm package --config packaging/linux/nfpm.yaml --packager "$format" \
    --target "artifacts/packages/fileboxer-dotnet-$VERSION-linux-x64.$format"
done
