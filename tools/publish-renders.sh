#!/usr/bin/env bash
# The door renders and cart takes a client download ships, rendered by the lab built from the same sources.
#
#   tools/publish-renders.sh ART OUT     ART: the client publish's --artifacts-path; OUT: its publish folder
#
# Shared by publish-windows.sh and publish-linux.sh: the renders are raw samples, the same on either system.
set -e

REPO="$(cd "$(dirname "$0")/.." && pwd)"
DOTNET="${DOTNET:-$HOME/.dotnet/dotnet}"
ART="${1:?artifacts path of the client publish}"; OUT="${2:?publish folder of the client}"

# Every door model sound the client renders at start, rendered here and shipped: a door's simulation
# takes seconds (a glass door up to forty), and a first hearing that is not ready is silent. The lab is
# built from the same sources, so its renders are this build's (DoorRenderCache checks the name).
LAB_ART="$ART/lab"
rm -rf "$LAB_ART/obj/OpenFPS.Common" "$LAB_ART/obj/OpenFPS.Sound"   # the same here
DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_CLI_USE_MSBUILD_SERVER=0 \
  "$DOTNET" build "$REPO/OpenFPS.AudioLab/OpenFPS.AudioLab.csproj" -c Release \
  --artifacts-path "$LAB_ART" -nodeReuse:false -p:UseSharedCompilation=false -v minimal
# The renders are named by the door models' fingerprint (DoorRenderCache.Name), not the build, so a
# zip made after a change elsewhere reuses the renders already made here.
# OpenFPS.Sound writes it, beside the door models (stage 3 of docs/SOUND_LIBRARY_BOUNDARY.md).
DOORHASH=$(grep -rho '"[0-9a-f]\{12\}"' "$ART"/obj/OpenFPS.Sound/*/DoorModelFingerprint.g.cs | head -1 | tr -d '"')
LAB_DOORHASH=$(grep -rho '"[0-9a-f]\{12\}"' "$LAB_ART"/obj/OpenFPS.Sound/*/DoorModelFingerprint.g.cs | head -1 | tr -d '"')
[ -n "$DOORHASH" ] || { echo "!! no DoorModelFingerprint.g.cs under $ART/obj/OpenFPS.Sound." >&2; exit 1; }
[ "$LAB_DOORHASH" = "$DOORHASH" ] || { echo "!! the lab's door models are $LAB_DOORHASH, the client's $DOORHASH: renders would not be used." >&2; exit 1; }
DOORVER=$(grep -o 'const int Version = [0-9]*' "$REPO/OpenFPS.Audio/Core/DoorRenderCache.cs" | grep -o '[0-9]*$')
DOORS="$DOORHASH-v$DOORVER"
CACHES="${OPENFPS_PUBLISH_DIR:-$HOME/.cache/openfps-publish}/rendercache"
find "$CACHES" -mindepth 1 -maxdepth 1 -type d ! -name "$DOORS" ! -name "cart-*" -exec rm -rf {} + 2>/dev/null || true
CACHE="$CACHES/$DOORS"
(cd "$LAB_ART/bin/OpenFPS.AudioLab/release" && nice ./OpenFPS.AudioLab --prerender-doors "out=$CACHE")
mkdir -p "$OUT/ASSETS/rendercache/$DOORS"
cp "$CACHE"/*.pcm "$OUT/ASSETS/rendercache/$DOORS/"

# The shopping cart's stored takes (CartRenderCache): CarrierSolver is too slow for the game's frame, so each take is
# rendered here and shipped beside the doors'. Named by the cart model's fingerprint, so a door change renders no cart
# and a solver change renders no door.
CARTHASH=$(grep -rho '"[0-9a-f]\{12\}"' "$ART"/obj/OpenFPS.Sound/*/CartModelFingerprint.g.cs | head -1 | tr -d '"')
LAB_CARTHASH=$(grep -rho '"[0-9a-f]\{12\}"' "$LAB_ART"/obj/OpenFPS.Sound/*/CartModelFingerprint.g.cs | head -1 | tr -d '"')
[ -n "$CARTHASH" ] || { echo "!! no CartModelFingerprint.g.cs under $ART/obj/OpenFPS.Sound." >&2; exit 1; }
[ "$LAB_CARTHASH" = "$CARTHASH" ] || { echo "!! the lab's cart model is $LAB_CARTHASH, the client's $CARTHASH: takes would not be used." >&2; exit 1; }
CARTVER=$(grep -o 'const int Version = [0-9]*' "$REPO/OpenFPS.Audio/Core/CartRenderCache.cs" | grep -o '[0-9]*$')
CARTS="cart-$CARTHASH-v$CARTVER"
find "$CACHES" -mindepth 1 -maxdepth 1 -type d ! -name "$DOORS" ! -name "$CARTS" -exec rm -rf {} + 2>/dev/null || true
CARTCACHE="$CACHES/$CARTS"
(cd "$LAB_ART/bin/OpenFPS.AudioLab/release" && nice ./OpenFPS.AudioLab --prerender-carts "out=$CARTCACHE")
mkdir -p "$OUT/ASSETS/rendercache/$CARTS"
cp "$CARTCACHE"/*.pcm "$OUT/ASSETS/rendercache/$CARTS/"
