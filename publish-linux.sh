#!/usr/bin/env bash
# Builds the Linux client (GTK) as a self-contained folder, from Linux, for someone with only GTK 4 and
# speech-dispatcher installed.
#
#   ./publish-linux.sh              -> dist/OpenFPS-<version>-linux-<build>.tar.gz
#
# Release and ReadyToRun, for the reasons publish-windows.sh gives. <build> is WireContract.Hash: the download
# talks only to a server built from the same sources.
set -e

REPO="$(cd "$(dirname "$0")" && pwd)"
DOTNET="${DOTNET:-$HOME/.dotnet/dotnet}"
VERSION=$(grep -oP '(?<=<Version>)[^<]+' "$REPO/Directory.Build.props")
# Not /tmp, and not the checkout: see publish-windows.sh.
ART="${OPENFPS_PUBLISH_DIR:-$HOME/.cache/openfps-publish}/linux"
OUT="$ART/publish/OpenFPS.Client.Gtk/release_linux-x64"

for f in libfmod.so libphonon.so; do
  [ -f "$REPO/lib/$f" ] || { echo "!! lib/$f is missing; the client would not start." >&2; exit 1; }
done
"$REPO/tools/check-filament.sh" >&2 || { echo "!! run tools/build-filament.sh; the pictures would not start." >&2; exit 1; }

rm -rf "$OUT" "$ART/obj/OpenFPS.Common" "$ART/obj/OpenFPS.Sound"   # one WireContract.g.cs and one fingerprint, this build's
DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_CLI_USE_MSBUILD_SERVER=0 \
  "$DOTNET" publish "$REPO/OpenFPS.Client.Gtk/OpenFPS.Client.Gtk.csproj" -c Release -r linux-x64 --self-contained true \
  --artifacts-path "$ART" -nodeReuse:false -p:UseSharedCompilation=false -p:PublishReadyToRun=true -v minimal

BUILD=$(grep -rho '"[0-9a-f]\{12\}"' "$ART"/obj/OpenFPS.Common/*/WireContract.g.cs | head -1 | tr -d '"')

for f in OpenFPS.Client.Gtk libfmod.so libphonon.so machines ASSETS/SOUNDS; do
  [ -e "$OUT/$f" ] || { echo "!! $f is missing from the publish output." >&2; exit 1; }
done
"$REPO/tools/check-filament.sh" "$OUT/libopenfps_filament.so" >&2 || exit 1
"$REPO/tools/publish-renders.sh" "$ART" "$OUT"

# The logging builds are for debugging here, not for players.
rm -f "$OUT/libfmodL.so" "$OUT/libfmodstudioL.so"
cp "$REPO/docs/LINUX_README.txt" "$OUT/README.txt"
cp "$REPO/LICENSE" "$REPO/THIRD_PARTY_NOTICES.md" "$OUT/"
# The client reads machines/ from its working folder, so the launcher starts it from its own.
cat > "$OUT/openfps" <<'LAUNCH'
#!/bin/sh
cd "$(dirname "$0")" && exec ./OpenFPS.Client.Gtk "$@"
LAUNCH
chmod +x "$OUT/openfps" "$OUT/OpenFPS.Client.Gtk"
echo "$BUILD" > "$OUT/BUILD.txt"

mkdir -p "$REPO/dist"
TGZ="$REPO/dist/OpenFPS-$VERSION-linux-$BUILD.tar.gz"
tar -C "$ART/publish/OpenFPS.Client.Gtk" -czf "$TGZ" --transform "s|^release_linux-x64|OpenFPS|" release_linux-x64
echo
echo "Linux client $VERSION, build $BUILD:"
echo "  $TGZ ($(du -h "$TGZ" | cut -f1))"
echo "It will log in only to a server built from the same OpenFPS.Common (build $BUILD)."
