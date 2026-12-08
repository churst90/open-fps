#!/usr/bin/env bash
# Puts lib/openfps_filament.dll, the Windows build of the C face on Filament, there from GitHub Actions
# (.github/workflows/filament-windows.yml), the one built from these same sources (docs/GRAPHICS.md).
#
#   tools/fetch-filament-windows.sh
#
# MSVC builds it on a Windows runner, since Filament's Windows release is built with MSVC; this machine cannot. The
# artifact is named by the git hash of OpenFPS.Native/Filament/native, so a DLL built from other sources is never
# taken. Needs `gh`, logged in to the repository.
set -e

REPO="$(cd "$(dirname "$0")/.." && pwd)"
NATIVE=OpenFPS.Native/Filament/native
if ! git -C "$REPO" diff --quiet HEAD -- "$NATIVE"; then
  echo "!! $NATIVE has uncommitted changes; no Windows build of them exists." >&2; exit 1
fi
HASH=$(git -C "$REPO" rev-parse "HEAD:$NATIVE" | cut -c1-12)
NAME="openfps_filament-windows-$HASH"
CACHE="${OPENFPS_PUBLISH_DIR:-$HOME/.cache/openfps-publish}/filament-win/$HASH"

if [ ! -f "$CACHE/openfps_filament.dll" ]; then
  rm -rf "$CACHE"
  if ! (cd "$REPO" && gh run download -n "$NAME" -D "$CACHE"); then
    echo "!! no $NAME on GitHub Actions. It is built when these sources reach main on GitHub, or by hand:" >&2
    echo "!!   gh workflow run filament-windows.yml   (then run this again when it has finished)" >&2
    exit 1
  fi
fi
cp "$CACHE/openfps_filament.dll" "$REPO/lib/"
echo "lib/openfps_filament.dll for sources $HASH"
