#!/bin/sh
set -eu
repo=$(CDPATH= cd -- "$(dirname "$0")/../.." && pwd)
: "${OPENBONK_JAVAC:?Set OPENBONK_JAVAC}"
: "${OPENBONK_JAVA:?Set OPENBONK_JAVA}"
: "${OPENBONK_ANDROID_JAR:?Set OPENBONK_ANDROID_JAR}"
: "${OPENBONK_JSON_JAR:?Set OPENBONK_JSON_JAR}"
out=$(mktemp -d)
trap 'rm -rf "$out"' EXIT
cp="$OPENBONK_JSON_JAR:$OPENBONK_ANDROID_JAR"
"$OPENBONK_JAVAC" -cp "$cp" -d "$out" "$repo/unity/OpenBonk/Assets/AndroidSplitLauncher/LauncherControllerRules.java" "$repo/tools/controller-activators-check/ConfigCheck.java"
"$OPENBONK_JAVA" -cp "$out:$cp" com.megabonk.launcher.ConfigCheck
