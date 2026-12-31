#!/usr/bin/env bash
# Puts both applications and the .NET runtime in one folder, which is the content of every package.
# Usage: packaging/publish.sh <runtime identifier> <folder>
set -euo pipefail
cd "$(dirname "$0")/.."
runtime=$1
folder=$2

rm -rf "$folder"
for project in Desktop Cli; do
  dotnet publish "src/FileBoxer.$project" --configuration Release --runtime "$runtime" --self-contained \
    -p:DebugType=none -p:GenerateDocumentationFile=false -p:ContinuousIntegrationBuild=true --output "$folder"
done
cp LICENSE "$folder/LICENSE"
# FileBoxer.Shell looks for this file. See FileAssociation.PackageMarker.
echo "The install package manages the association of .fbox files." > "$folder/installed-package"
