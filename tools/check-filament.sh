#!/usr/bin/env bash
# Says whether lib/libopenfps_filament.so has every function the client calls (OpenFPS.Native/Filament/Filament.cs).
# A library built before the client last grew a call loads, then fails at that call, and the pictures turn off: 0.7.0's
# Linux download shipped one built before the street lamps. Prints what is missing; exits 1 if anything is, 2 if
# there is no library at all.
#
#   tools/check-filament.sh [LIBRARY]        LIBRARY defaults to the checkout's lib/libopenfps_filament.so
set -euo pipefail
REPO="$(cd "$(dirname "$0")/.." && pwd)"
LIB="${1:-$REPO/lib/libopenfps_filament.so}"

[ -f "$LIB" ] || { echo "no $LIB"; exit 2; }
missing=$(comm -23 <(grep -o 'ofg_[a-z_0-9]*' "$REPO/OpenFPS.Native/Filament/Filament.cs" | sort -u) \
                   <(nm -D --defined-only "$LIB" | grep -o 'ofg_[a-z_0-9]*' | sort -u))
[ -z "$missing" ] && exit 0
echo "$LIB is older than the client; it lacks:" $missing
exit 1
