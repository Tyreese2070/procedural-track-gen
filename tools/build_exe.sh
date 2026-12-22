#!/usr/bin/env bash
# Makes build/TrackGenerator/TrackGenerator.exe. Run in Git Bash: tools/build_exe.sh /path/to/Godot_console.exe
set -euo pipefail
godot="${1:?Give the path of the Godot console program}"
cd "$(dirname "$0")/.."
template=tools/godot-template/windows_release_x86_64.exe
if [ ! -f "$template" ]; then
  echo "Missing $template."
  echo "Take templates/windows_release_x86_64.exe out of the Godot 4.8 .NET export templates (a .tpz is a zip) and put it there."
  exit 1
fi
rm -rf build/TrackGenerator
mkdir -p build/TrackGenerator
"$godot" --path game --headless --import
"$godot" --path game --headless --export-release Windows "../build/TrackGenerator/TrackGenerator.exe"
test -f build/TrackGenerator/TrackGenerator.exe
du -sh build/TrackGenerator
