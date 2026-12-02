#!/usr/bin/env python3
"""Refresh runtime code in an existing launcher Gradle project, preserving its data.

The preserved launcher must already have a generated SplitExpectedData SHA256.
The refreshed IL2CPP runtime gets the source patches in unity/il2cpp-patches.
PROJECT_EDITS brings the preserved launcher build setup up to date.
This does not build an APK, regenerate import plans, or update version numbers.
"""
import argparse
from pathlib import Path
import re
import shutil
import subprocess


METADATA = (
    "Managed/Metadata/global-metadata.dat",
    "RuntimeInitializeOnLoads.json",
    "ScriptingAssemblies.json",
)
# SplitExpectedData.java is generated per build; the checked-in file is a
# placeholder and must never replace the exported hash.
GENERATED_LAUNCHER_SOURCES = {"SplitExpectedData.java"}
MAIN = Path("unityLibrary/src/main")
JAVA = Path("java/com/megabonk/launcher")
# Source patches for the IL2CPP runtime that Unity 2023.2.22f1 exports. Each
# snippet goes right before an anchor that must occur exactly once, so another
# runtime version fails before anything is refreshed.
IL2CPP_PATCHES = Path(__file__).resolve().parents[1] / "unity/il2cpp-patches"
BDWGC_STOP_WORLD = "IL2CPP/external/bdwgc/pthread_stop_world.c"
IL2CPP_PATCH_POINTS = (
    # Issues #35 and #52: never scan an impossible thread stack range.
    (BDWGC_STOP_WORLD, "GC_INNER void GC_push_all_stacks(void)\n", "bdwgc-stack-guard-helpers.c"),
    (BDWGC_STOP_WORLD, "        GC_push_all_stack_sections(lo, hi, traced_stack_sect);\n", "bdwgc-stack-guard-check.c"),
    (BDWGC_STOP_WORLD, '#   ifdef DEBUG_THREADS\n      GC_log_printf("World started\\n");\n', "bdwgc-stack-guard-log.c"),
)


# Steam sign-in (JavaSteam): its libraries, a newer R8 because the D8 in the
# Android Gradle Plugin 7.3.1 that Unity uses cannot dex them, the background
# job that uploads Steam Cloud progress, and the libraries' license notices.
# Each launcher edit is (file, marker, anchor, operation, text).
# An edit that has not been applied needs exactly one anchor.
STEAM_DEPENDENCIES = """    // OpenBonk Steam sign-in: JavaSteam plus the runtime pieces it needs on Android.
    implementation 'in.dragonbra:javasteam:1.8.0'
    implementation 'org.jetbrains.kotlinx:kotlinx-coroutines-core:1.10.2'
    implementation 'com.google.protobuf:protobuf-java:4.31.1'
    implementation 'com.squareup.okhttp3:okhttp:5.3.2'
    implementation('com.madgag.spongycastle:prov:1.58.0.0') {
        exclude group: 'junit'
        exclude group: 'org.hamcrest'
    }
    implementation 'com.madgag.spongycastle:core:1.58.0.0'
    implementation 'org.tukaani:xz:1.11'
    implementation 'com.github.luben:zstd-jni:1.5.7-6@aar'
    implementation 'com.google.zxing:core:3.5.3'
"""
R8_BUILDSCRIPT = """// OpenBonk: D8 in AGP 7.3.1 cannot dex JavaSteam and its dependencies (javac 21 MethodParameters).
buildscript {
    repositories {
        google()
        mavenCentral()
    }
    dependencies {
        classpath "com.android.tools:r8:8.2.47"
    }
}

"""
NETWORK_STATE = '  <uses-permission android:name="android.permission.ACCESS_NETWORK_STATE" />\n'
STEAM_SYNC_SERVICE = ('    <service android:name="com.megabonk.launcher.LauncherSteamSyncJob" '
                      'android:permission="android.permission.BIND_JOB_SERVICE" android:exported="false" />\n')
PROJECT_EDITS = (
    ("unityLibrary/build.gradle", "in.dragonbra:javasteam", "    implementation project('ModPicker.androidlib')\n", "after", STEAM_DEPENDENCIES),
    ("build.gradle", "com.android.tools:r8:", "plugins {\n", "before", R8_BUILDSCRIPT),
    ("unityLibrary/src/main/AndroidManifest.xml", "LauncherSteamSyncJob", "  </application>\n", "before", STEAM_SYNC_SERVICE),
    ("unityLibrary/src/main/AndroidManifest.xml", 'android:name="com.megabonk.launcher.OpenBonkGameActivity"',
     'android:name="com.unity3d.player.UnityPlayerGameActivity"', "replace",
     'android:name="com.megabonk.launcher.OpenBonkGameActivity"'),
    # The upload job waits for a network connection, which needs this permission.
    ("launcher/src/main/AndroidManifest.xml", "ACCESS_NETWORK_STATE",
     '  <uses-permission android:name="android.permission.INTERNET" />\n', "after", NETWORK_STATE),
)
STEAM_NOTICES = Path(__file__).resolve().parents[1] / "third_party/openbonk-steam-notices"


def require_file(path):
    if path.is_symlink() or not path.is_file():
        raise ValueError(f"Missing regular file: {path}")


def patched_il2cpp_sources(il2cpp_root):
    """Return {path relative to il2cpp_root: patched bytes} for IL2CPP_PATCH_POINTS."""
    patched = {}
    for relative, anchor, snippet in IL2CPP_PATCH_POINTS:
        path = il2cpp_root / relative
        if relative not in patched:
            require_file(path)
            patched[relative] = path.read_bytes().decode("utf-8")
        count = patched[relative].count(anchor)
        if count != 1:
            raise ValueError(f"IL2CPP patch {snippet} needs exactly one anchor in {path}, found {count}")
        insert = (IL2CPP_PATCHES / snippet).read_text(encoding="utf-8")
        patched[relative] = patched[relative].replace(anchor, insert + anchor)
    return {relative: text.encode("utf-8") for relative, text in patched.items()}


def project_edits(preserved_project):
    """Return {path relative to preserved_project: new bytes} for PROJECT_EDITS not yet applied."""
    edited = {}
    for relative, marker, anchor, where, text in PROJECT_EDITS:
        path = preserved_project / relative
        require_file(path)
        current = edited.get(relative) or path.read_bytes()
        content = current.decode("utf-8")
        if marker in content:
            continue
        count = content.count(anchor)
        if count != 1:
            raise ValueError(f"Project edit for {relative} needs exactly one anchor, found {count}")
        if where == "after":
            text = anchor + text
        elif where == "before":
            text += anchor
        content = content.replace(anchor, text)
        edited[relative] = content.encode("utf-8")
    return edited


def refresh(exported_project, preserved_project, assets_root, *, dry_run=False):
    exported_project = exported_project.resolve(strict=True)
    preserved_project = preserved_project.resolve(strict=True)
    assets_root = assets_root.resolve(strict=True)
    if exported_project.is_relative_to(preserved_project) or preserved_project.is_relative_to(exported_project):
        raise ValueError("Exported and preserved projects must be separate directories")
    source = exported_project / MAIN
    target = preserved_project / MAIN
    generated = target / JAVA / "SplitExpectedData.java"
    require_file(generated)
    hashes = re.findall(r'\bSHA256\s*=\s*"([^"\r\n]*)"', generated.read_text(encoding="utf-8"))
    if len(hashes) != 1 or not re.fullmatch(r"[0-9a-fA-F]{64}", hashes[0]) or int(hashes[0], 16) == 0:
        raise ValueError("SplitExpectedData.java needs a generated SHA256; EMBEDDED/unresolved values are not allowed")

    il2cpp_source, il2cpp_target = (p / "Il2CppOutputProject" for p in (source, target))
    for directory in (il2cpp_source, il2cpp_target):
        if directory.is_symlink() or not directory.is_dir():
            raise ValueError(f"Missing regular IL2CPP directory: {directory}")
    # Refuse an empty/wrong export before rsync --delete can remove old code.
    require_file(il2cpp_source / "Source/il2cppOutput/Il2CppCodeRegistration.cpp")
    # rsync copies the export verbatim, so patching its copy is validated here.
    il2cpp_patches = patched_il2cpp_sources(il2cpp_source)
    edits = project_edits(preserved_project)
    copies =[(source / "assets/bin/Data" / name, target / "assets/bin/Data" / name) for name in METADATA]
    launcher_assets = assets_root / "AndroidSplitLauncher"
    launcher_sources = sorted(path for path in launcher_assets.glob("*.java") if path.name not in GENERATED_LAUNCHER_SOURCES)
    if not launcher_sources:
        raise ValueError(f"Missing launcher Java sources: {launcher_assets}")
    copies += [(path, target / JAVA / path.name) for path in launcher_sources]
    copies += [(path, target / "assets/openbonk-diagnostic/notices" / path.name) for path in sorted(STEAM_NOTICES.glob("*.txt"))]
    for origin, destination in copies:
        require_file(origin)
        # Existing runtime files must be regular files. A new launcher class is
        # allowed so a source added to the checkout reaches the preserved build.
        if destination.exists() or destination.is_symlink():
            require_file(destination)
        # Copying through a redirected ancestor could replace generated data.
        for path in (origin, destination):
            if any(parent.is_symlink() for parent in path.parents):
                raise ValueError(f"Symbolic link in refresh path: {path}")
    rsync = shutil.which("rsync")
    if rsync is None:
        raise ValueError("rsync is required")
    command = [rsync, "-a", "--delete", "--", str(il2cpp_source) + "/", str(il2cpp_target) + "/"]
    print(f"{'Would refresh' if dry_run else 'Refreshing'} IL2CPP: {il2cpp_source} -> {il2cpp_target}")
    for relative in il2cpp_patches:
        print(f"{'Would patch' if dry_run else 'Patch'} IL2CPP runtime: {il2cpp_target / relative}")
    for relative in edits:
        print(f"{'Would edit' if dry_run else 'Edit'} build setup: {preserved_project / relative}")
    for origin, destination in copies:
        print(f"{'Would copy' if dry_run else 'Copy'} {origin} -> {destination}")
    if dry_run:
        return
    subprocess.run(command, check=True)
    for relative, data in il2cpp_patches.items():
        destination = il2cpp_target / relative
        require_file(destination)
        destination.write_bytes(data)
    for relative, data in edits.items():
        (preserved_project / relative).write_bytes(data)
    for origin, destination in copies:
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(origin, destination)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("exported_project", type=Path, help="fresh exported Unity Gradle project root")
    parser.add_argument("preserved_project", type=Path, help="existing packaged launcher Gradle project root")
    parser.add_argument("assets_root", type=Path, help="checkout unity/OpenBonk/Assets directory")
    parser.add_argument("--dry-run", action="store_true", help="validate inputs and print the refresh without changing files")
    args = parser.parse_args()
    try:
        refresh(args.exported_project, args.preserved_project, args.assets_root, dry_run=args.dry_run)
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        parser.exit(1, f"Runtime refresh failed: {error}\n")


if __name__ == "__main__":
    main()
