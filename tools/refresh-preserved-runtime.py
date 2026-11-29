#!/usr/bin/env python3
"""Refresh runtime code in an existing launcher Gradle project, preserving its data.

The preserved launcher must already have a generated SplitExpectedData SHA256.
The refreshed IL2CPP runtime gets the source patches in unity/il2cpp-patches.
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
    copies =[(source / "assets/bin/Data" / name, target / "assets/bin/Data" / name) for name in METADATA]
    launcher_assets = assets_root / "AndroidSplitLauncher"
    launcher_sources = sorted(path for path in launcher_assets.glob("*.java") if path.name not in GENERATED_LAUNCHER_SOURCES)
    if not launcher_sources:
        raise ValueError(f"Missing launcher Java sources: {launcher_assets}")
    copies += [(path, target / JAVA / path.name) for path in launcher_sources]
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
    for origin, destination in copies:
        print(f"{'Would copy' if dry_run else 'Copy'} {origin} -> {destination}")
    if dry_run:
        return
    subprocess.run(command, check=True)
    for relative, data in il2cpp_patches.items():
        destination = il2cpp_target / relative
        require_file(destination)
        destination.write_bytes(data)
    for origin, destination in copies:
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
