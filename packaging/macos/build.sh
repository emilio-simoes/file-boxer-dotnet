#!/usr/bin/env bash
# Creates the macOS package in artifacts/packages. It only works on macOS, with the command line tools of Xcode.
set -euo pipefail
cd "$(dirname "$0")/../.."
version=$(dotnet msbuild src/FileBoxer -getProperty:Version)
work=artifacts/macos
root=$work/root
bundle=$root/Applications/FileBoxer.app

rm -rf "$work"
packaging/publish.sh osx-arm64 "$bundle/Contents/MacOS"

icons=$work/FileBoxer.iconset
mkdir -p "$icons" "$bundle/Contents/Resources"
for size in 16 32 128 256 512; do
  sips -z $size $size packaging/macos/icon.png --out "$icons/icon_${size}x$size.png" > /dev/null
  sips -z $((size * 2)) $((size * 2)) packaging/macos/icon.png --out "$icons/icon_${size}x$size@2x.png" > /dev/null
done
iconutil --convert icns --output "$bundle/Contents/Resources/FileBoxer.icns" "$icons"

# The oldest macOS that the .NET runtime supports.
minimum=$(vtool -show-build "$bundle/Contents/MacOS/libcoreclr.dylib" | awk '$1 == "minos" { print $2; exit }')
sed -e "s|@VERSION@|$version|" -e "s|@MINIMUM@|$minimum|" packaging/macos/Info.plist > "$bundle/Contents/Info.plist"
plutil -lint "$bundle/Contents/Info.plist"

# This signature has no identity, but Macs with Apple processors do not run programs without one.
codesign --force --deep --sign - "$bundle"

mkdir -p "$root/usr/local/bin" artifacts/packages
ln -s /Applications/FileBoxer.app/Contents/MacOS/fbox "$root/usr/local/bin/fbox"

# Without this, the installer updates any other copy of the application that it finds, instead of the one in /Applications.
pkgbuild --analyze --root "$root" "$work/components.plist"
plutil -replace 0.BundleIsRelocatable -bool NO "$work/components.plist"
pkgbuild --root "$root" --component-plist "$work/components.plist" --identifier io.github.emilio-simoes.FileBoxerDotnet \
  --version "$version" --install-location / "artifacts/packages/fileboxer-dotnet-$version-macos-arm64.pkg"
