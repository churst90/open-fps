#!/usr/bin/env bash
# Build + run the OpenFPS server, the build kept out of the checkout.
#
# Builds with --artifacts-path on tmpfs (the repo was once on ntfs3, where a plain `dotnet run` hung; it is
# on btrfs now, 2026-10), then runs the prebuilt DLL with the working directory set to OpenFPS.Server so it finds its
# data (maps/, prefabs/, openfps.db — all resolved relative to cwd).
#
# Usage:
#   ./run-server.sh              the map claiming IsDefault (UDP 33288; Ctrl-C to stop)
#   ./run-server.sh speedway     the speedway, named explicitly
#   ./run-server.sh <map-id>     any other map id in maps/
#   ./run-server.sh --port 34288 ... and anything else goes straight to the server
#
# The map named here is the landing map: where every player arrives at login. Players move to another
# map in play with F6 or /join.
set -e

REPO="$(cd "$(dirname "$0")" && pwd)"
DOTNET="${DOTNET:-$HOME/.dotnet/dotnet}"
ART=/tmp/openfps-srv
# Release: Debug runs the simulation several times slower, and the city overran its ticks on it
# (docs/SERVER_PLAN.md). OPENFPS_CONFIG=Debug for a debugger.
CONFIG="${OPENFPS_CONFIG:-Release}"
OUT="$ART/bin/OpenFPS.Server/${CONFIG,,}"

# A bare first word that is not a flag is a map name. The rooms map (default.json) is a test fixture
# now, in OpenFPS.Tests/maps, and the server does not serve it.
MAPARGS=()
if [ $# -gt 0 ] && [[ "$1" != -* ]]; then
  MAPARGS=(--map "$1")
  shift
fi

# ── Is one already running? ─────────────────────────────────────────────────────────────────────
#
# The client script rebuilds on every launch, so client changes always take. A server is
# long-running, and one left up keeps serving the maps and presets it read when it started.
#
# And the failure is quiet: a second server on the same port binds nothing, logs "Address already in
# use" in the middle of a normal-looking startup (maps load, vehicles spawn) and then serves no one.
# So say so, loudly, and stop. Starting a second one silently is never wanted.
#
# The port is --port if given, else OPENFPS_PORT, else 33288. OPENFPS_PORT alone is passed on to
# the server as --port.
PORT=""
for ((i = 1; i <= $#; i++)); do
  if [ "${!i}" = "--port" ]; then j=$((i + 1)); PORT="${!j}"; fi
done
if [ -z "$PORT" ]; then
  PORT="${OPENFPS_PORT:-33288}"
  [ -n "${OPENFPS_PORT:-}" ] && set -- "$@" --port "$PORT"
fi
EXISTING="$(ss -lunp 2>/dev/null | grep -E "[:.]${PORT}\b" | head -1)"
if [ -n "$EXISTING" ]; then
  OLDPID="$(printf '%s' "$EXISTING" | grep -oE 'pid=[0-9]+' | head -1 | cut -d= -f2)"
  echo "!! A server is ALREADY running on UDP $PORT${OLDPID:+ (pid $OLDPID)}." >&2
  if [ -n "$OLDPID" ]; then
    STARTED="$(ps -o lstart= -p "$OLDPID" 2>/dev/null | sed 's/^ *//')"
    [ -n "$STARTED" ] && echo "   It started $STARTED and has the map it read THEN." >&2
  fi
  echo "   Starting another would bind nothing and serve nobody, which looks like success." >&2
  echo "   Stop it first:  kill ${OLDPID:-<pid>}" >&2
  echo "   (or run this one elsewhere: ./run-server.sh $* --port 33289)" >&2
  exit 1
fi

echo "Building server ($CONFIG) to tmpfs ($ART) ..."
DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_CLI_USE_MSBUILD_SERVER=0 \
  "$DOTNET" build "$REPO/OpenFPS.Server" -c "$CONFIG" --artifacts-path "$ART" \
  -nodeReuse:false -p:UseSharedCompilation=false -v minimal

if [ ${#MAPARGS[@]} -gt 0 ]; then echo "Launching server on map '${MAPARGS[1]}' (cwd=OpenFPS.Server, port $PORT) ..."
else echo "Launching server (cwd=OpenFPS.Server, port $PORT) ..."; fi
cd "$REPO/OpenFPS.Server"     # so maps/, prefabs/, openfps.db resolve
exec "$DOTNET" "$OUT/OpenFPS.Server.dll" "${MAPARGS[@]}" "$@"
