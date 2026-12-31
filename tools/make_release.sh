#!/bin/bash
# Packs a version of the game that needs nothing installed: engine, .NET runtime, game and a small start program.
# Usage: bash tools/make_release.sh <target folder>
set -e
cd "$(dirname "$0")/.."
OUT="$1"; [ -n "$OUT" ] || { echo "Where to? Give a target folder."; exit 1; }
[ ! -e "$OUT" ] || { echo "$OUT already exists. Move it away first."; exit 1; }
GODOT="${GODOT:-/d/Godot_dotnet/Godot_v4.8-stable_mono_win64}"
DOTNET="${DOTNET:-/c/Program Files/dotnet}"
NET="$(ls "$DOTNET/host/fxr" | grep '^10\.' | sort -V | tail -1)"
mkdir -p "$OUT/engine" "$OUT/game" "$OUT/dotnet/host/fxr" "$OUT/dotnet/shared/Microsoft.NETCore.App" "$OUT/licenses"
# The game, without debug files, so that no paths of this computer are in it.
rm -rf .godot/mono/temp/obj .godot/mono/temp/bin/Debug Sim/obj/Debug Sim/bin/Debug
dotnet build IsekaiDungeonSim.csproj -c Debug -v q --nologo -p:DebugType=none -p:DebugSymbols=false "-p:PathMap=$(cygpath -w "$PWD")=game"
cp project.godot Main.tscn icon.ico "$OUT/game/"
cp -r data mods "$OUT/game/"
mkdir -p "$OUT/game/scripts" "$OUT/game/.godot/mono/temp/bin"
for f in scripts/*.cs; do echo "// The compiled game lies in .godot/mono." > "$OUT/game/$f"; done
cp scripts/*.cs.uid "$OUT/game/scripts/" 2>/dev/null || true
cp -r .godot/mono/temp/bin/Debug "$OUT/game/.godot/mono/temp/bin/"
rm -f "$OUT/game/.godot/mono/temp/bin/Debug/"*.pdb
for f in global_script_class_cache.cfg uid_cache.bin; do [ -f ".godot/$f" ] && cp ".godot/$f" "$OUT/game/.godot/"; done
cp "$GODOT"/Godot_v*_win64.exe "$OUT/engine/IsekaiDungeonSim.exe"
cp -r "$GODOT/GodotSharp" "$OUT/engine/"
cp -r "$DOTNET/host/fxr/$NET" "$OUT/dotnet/host/fxr/"
cp -r "$DOTNET/shared/Microsoft.NETCore.App/$NET" "$OUT/dotnet/shared/Microsoft.NETCore.App/"
cp "$DOTNET/LICENSE.txt" "$OUT/licenses/dotnet-LICENSE.txt"; cp "$DOTNET/ThirdPartyNotices.txt" "$OUT/licenses/dotnet-ThirdPartyNotices.txt"
cp data/fonts/*LICENSE* "$OUT/licenses/"
"$GODOT"/Godot_v*_console.exe --headless --path . -- --licenses "$(cygpath -m "$OUT")/licenses/godot-LICENSE.txt" --seed 1 --world cave --check-licenses > /dev/null 2>&1 &
for i in $(seq 1 30); do [ -s "$OUT/licenses/godot-LICENSE.txt" ] && break; sleep 1; done; kill %1 2>/dev/null || true
cp LICENSE "$OUT/licenses/Isekai-Dungeon-Simulator-LICENSE.txt"
cp MODDING.md "$OUT/MODDING.md"; cp tools/release/*.txt "$OUT/"
/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe -nologo -target:winexe -optimize+ "-win32icon:$(cygpath -w icon.ico)" "-out:$(cygpath -w "$OUT/Isekai Dungeon Simulator.exe")" "$(cygpath -w tools/release/Start.cs)"
du -sh "$OUT"
