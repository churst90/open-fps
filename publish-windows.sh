#!/usr/bin/env bash
# Builds the Windows client as a self-contained zip, from Linux, for someone who has nothing installed.
#
#   ./publish-windows.sh            -> dist/OpenFPS-<version>-windows-<build>.zip
#
# Release, always: engines are synthesised inside the mixer callback, and a Debug build renders about
# a third as fast, which is heard as dropouts. Self-contained: the zip carries the .NET runtime.
#
# <build> is WireContract.Hash, the hash of OpenFPS.Common and the library it is built on (Geometry,
# Acoustics, Sound but its synthesis) that the server checks at login. A zip only talks to a server
# built from the same sources, so rebuild this whenever the server is updated, and the name says which
# server it is for.
set -e

REPO="$(cd "$(dirname "$0")" && pwd)"
DOTNET="${DOTNET:-$HOME/.dotnet/dotnet}"
VERSION=$(grep -oP '(?<=<Version>)[^<]+' "$REPO/Directory.Build.props")
# Not /tmp: that is 8 GB of RAM shared with every other build and log, and this output (the
# assets twice, plus the zip) filled it and broke the GTK build. Not the repo either: build output stays
# out of the checkout (it was once on ntfs3, where MSBuild's output phase hung).
ART="${OPENFPS_PUBLISH_DIR:-$HOME/.cache/openfps-publish}/win"
OUT="$ART/publish/OpenFPS.Client/release_win-x64"

for f in fmod.dll fmodstudio.dll phonon.dll nvdaControllerClient64.dll; do
  [ -f "$REPO/lib/$f" ] || { echo "!! lib/$f is missing; the zip would not start." >&2; exit 1; }
done
# The pictures (docs/GRAPHICS.md): the DLL GitHub Actions built from these sources. Without it the zip starts but the
# Graphics setting fails, so it is required; OPENFPS_ZIP_WITHOUT_PICTURES=1 makes a zip without it on purpose.
PICTURES=openfps_filament.dll
if [ "${OPENFPS_ZIP_WITHOUT_PICTURES:-}" = 1 ]; then
  PICTURES=
  rm -f "$REPO/lib/openfps_filament.dll"
else
  "$REPO/tools/fetch-filament-windows.sh"
fi

rm -rf "$OUT" "$ART/obj/OpenFPS.Common" "$ART/obj/OpenFPS.Sound"   # one WireContract.g.cs and one DoorModelFingerprint.g.cs, this build's
# ReadyToRun (the project turns it on for a runtime identifier): code that runs for the first time has
# already been compiled, so the first city load is not competing with the JIT. A plain `dotnet build`
# (the GTK client, a development run) does not get it and relies on the login screen's warm-up instead.
DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_CLI_USE_MSBUILD_SERVER=0 \
  "$DOTNET" publish "$REPO/OpenFPS.Client/OpenFPS.Client.csproj" -c Release -r win-x64 --self-contained true \
  --artifacts-path "$ART" -nodeReuse:false -p:UseSharedCompilation=false -p:PublishReadyToRun=true -v minimal

BUILD=$(grep -rho '"[0-9a-f]\{12\}"' "$ART"/obj/OpenFPS.Common/*/WireContract.g.cs | head -1 | tr -d '"')

# What must be there, or the zip is not worth sending.
for f in OpenFPS.Client.exe fmod.dll phonon.dll joltc.dll nvdaControllerClient64.dll $PICTURES machines ASSETS/SOUNDS; do
  [ -e "$OUT/$f" ] || { echo "!! $f is missing from the publish output." >&2; exit 1; }
done
"$REPO/tools/publish-renders.sh" "$ART" "$OUT"

# The logging builds are for debugging here, not for players.
rm -f "$OUT/fmodL.dll" "$OUT/fmodstudioL.dll"
cp "$REPO/docs/WINDOWS_README.txt" "$OUT/README.txt"
cp "$REPO/LICENSE" "$REPO/THIRD_PARTY_NOTICES.md" "$OUT/"
echo "$BUILD" > "$OUT/BUILD.txt"

mkdir -p "$REPO/dist"
ZIP="$REPO/dist/OpenFPS-$VERSION-windows-$BUILD.zip"
rm -f "$ZIP"
STAGE="$ART/stage"
rm -rf "$STAGE"; mkdir -p "$STAGE"
ln -s "$OUT" "$STAGE/OpenFPS"
(cd "$STAGE" && zip -qr -9 "$ZIP" OpenFPS/)
echo
echo "Windows client $VERSION, build $BUILD:"
echo "  $ZIP ($(du -h "$ZIP" | cut -f1))"
echo "It will log in only to a server built from the same OpenFPS.Common (build $BUILD)."
