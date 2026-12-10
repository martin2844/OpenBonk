#!/bin/sh
set -eu
repo=$(CDPATH= cd -- "$(dirname "$0")/../.." && pwd)
: "${OPENBONK_MONO:?Set OPENBONK_MONO to the Mono executable}"
: "${OPENBONK_CSC:?Set OPENBONK_CSC to csc.exe}"
out=$(mktemp -d)
trap 'rm -rf "$out"' EXIT
# Run inside steam-run on NixOS, or use the tools directly on a compatible host.
"$OPENBONK_MONO" "$OPENBONK_CSC" -nologo -out:"$out/check.exe" "$repo/unity/OpenBonk/Assets/Scripts/Assembly-CSharp/OpenBonkMapScanner.cs" "$repo/tools/map-scanner-check/PolicyCheck.cs"
"$OPENBONK_MONO" "$out/check.exe"
