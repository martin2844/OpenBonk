#!/bin/sh
set -eu
repo=$(CDPATH= cd -- "$(dirname "$0")/../.." && pwd)
: "${OPENBONK_MONO:?Set OPENBONK_MONO}"
: "${OPENBONK_CSC:?Set OPENBONK_CSC}"
out=$(mktemp -d)
trap 'rm -rf "$out"' EXIT
"$OPENBONK_MONO" "$OPENBONK_CSC" -nologo -out:"$out/check.exe" "$repo/unity/OpenBonk/Assets/Scripts/Assembly-CSharp/ControllerActivators.cs" "$repo/tools/controller-activators-check/PolicyCheck.cs"
"$OPENBONK_MONO" "$out/check.exe"
