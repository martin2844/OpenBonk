#!/usr/bin/env python3
"""Build the President Android model bundle from the sources in this folder.

Runs model/build_model.py in Blender to make president.fbx, creates a fresh
throwaway Unity project in the work folder (Packages/manifest.json with the
animation, assetbundle and audio modules, ProjectVersion.txt copied from
unity/OpenBonk), imports the FBX and content/chainsaw.wav, runs
unity/OpenBonkPresidentBundleBuild.cs in batch mode and copies the checked
bundle to bundle/president-model. Logs and intermediates stay in the work
folder, which must be outside the repository.

  python3 mods/president/build_bundle.py --blender /path/to/blender \\
      --unity /path/to/Unity/Hub/Editor/2023.2.22f1/Editor/Unity \\
      [--runner steam-run] [--unity-library-path /path/to/libxml2/lib] \\
      --work /path/to/work-folder

On NixOS the editor runs through steam-run and needs libxml2.so.2 from the
Nix store on LD_LIBRARY_PATH; --unity-library-path prepends such folders.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parent
REPO = ROOT.parent.parent
MARKER = '.openbonk-president-throwaway'


def run(label, command, log, env):
    print(label, flush=True)
    with log.open('w', encoding='utf-8') as stream:
        result = subprocess.run(command, env=env, stdout=stream, stderr=subprocess.STDOUT)
    if result.returncode:
        raise SystemExit(f'{label} failed with exit code {result.returncode}; see {log}')


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--blender', required=True, type=Path)
    parser.add_argument('--unity', required=True, type=Path)
    parser.add_argument('--work', required=True, type=Path, help='work folder outside the repository')
    parser.add_argument('--runner', help='optional wrapper for the Unity editor, such as steam-run')
    parser.add_argument('--unity-library-path', action='append', default=[], type=Path,
                        help='folder to prepend to LD_LIBRARY_PATH for Unity (repeatable)')
    args = parser.parse_args()
    blender, unity = args.blender.expanduser().resolve(strict=True), args.unity.expanduser().resolve(strict=True)
    for exe in (blender, unity):
        if not exe.is_file() or not os.access(exe, os.X_OK):
            parser.error(f'{exe} is not an executable file')
    if args.runner and not shutil.which(args.runner):
        parser.error('runner not found')
    work = args.work.expanduser().absolute()
    if work.is_relative_to(REPO):
        parser.error('the work folder must be outside the repository')
    work.mkdir(parents=True, exist_ok=True)
    # Some shells export an LD_LIBRARY_PATH (for example a newer alsa-lib) that
    # breaks the self-contained Blender build, so Blender runs without it.
    env = {k: v for k, v in os.environ.items() if k != 'LD_LIBRARY_PATH'}

    model_dir = work / 'model'
    run('Building the model in Blender', [str(blender), '--factory-startup', '-b', '--python-exit-code', '1',
        '--python', str(ROOT / 'model/build_model.py'), '--', str(model_dir)], work / 'blender.log', env)
    fbx = model_dir / 'president.fbx'
    if not fbx.is_file():
        raise SystemExit('Blender did not write president.fbx')
    for line in (work / 'blender.log').read_text(encoding='utf-8', errors='replace').splitlines():
        if line.startswith('PRESIDENT_REPORT '):
            report = json.loads(line.split(' ', 1)[1])
            print(f"  Blender: {report['triangles_total']} triangles, height {report['height']}")

    project = work / 'unity-project'
    if project.exists():
        if not (project / MARKER).is_file():
            raise SystemExit(f'{project} exists and was not made by this script; remove it first')
        shutil.rmtree(project)
    assets = project / 'Assets/OpenBonkModAuthoring/President'
    assets.mkdir(parents=True)
    (project / 'Assets/Editor').mkdir()
    (project / 'Packages').mkdir()
    (project / 'ProjectSettings').mkdir()
    (project / MARKER).write_text('Throwaway Unity project made by mods/president/build_bundle.py\n', encoding='utf-8')
    modules = {'com.unity.modules.animation': '1.0.0', 'com.unity.modules.assetbundle': '1.0.0',
               'com.unity.modules.audio': '1.0.0'}
    (project / 'Packages/manifest.json').write_text(json.dumps({'dependencies': modules}, indent=2) + '\n', encoding='utf-8')
    shutil.copy2(REPO / 'unity/OpenBonk/ProjectSettings/ProjectVersion.txt', project / 'ProjectSettings/ProjectVersion.txt')
    shutil.copy2(fbx, assets / 'president.fbx')
    shutil.copy2(ROOT / 'content/chainsaw.wav', assets / 'chainsaw.wav')
    shutil.copy2(ROOT / 'unity/OpenBonkPresidentBundleBuild.cs', project / 'Assets/Editor/OpenBonkPresidentBundleBuild.cs')

    out_dir = work / 'android-bundle'
    if out_dir.exists():
        shutil.rmtree(out_dir)
    unity_env = dict(os.environ, OPENBONK_PRESIDENT_BUNDLE_OUTPUT=str(out_dir))
    libs = [str(path.expanduser().resolve(strict=True)) for path in args.unity_library_path]
    if libs:
        unity_env['LD_LIBRARY_PATH'] = os.pathsep.join(libs + [p for p in [os.environ.get('LD_LIBRARY_PATH')] if p])
    unity_log = work / 'unity.log'
    command = ([args.runner] if args.runner else []) + [
        str(unity), '-batchmode', '-nographics', '-quit', '-projectPath', str(project), '-buildTarget', 'Android',
        '-executeMethod', 'OpenBonkPresidentBundleBuild.Build', '-logFile', str(unity_log)]
    run('Building the Android bundle in Unity', command, work / 'unity-console.log', unity_env)
    log = unity_log.read_text(encoding='utf-8', errors='replace')
    if 'is not supported because the module' in log:
        raise SystemExit(f'Unity left out a required module; see {unity_log}')
    bundle = out_dir / 'president-model'
    if not bundle.is_file():
        raise SystemExit(f'Unity did not produce the bundle; see {unity_log}')
    for line in log.splitlines():
        if line.startswith('OPENBONK_PRESIDENT '):
            print('  ' + line[len('OPENBONK_PRESIDENT '):])
    target = ROOT / 'bundle/president-model'
    target.parent.mkdir(exist_ok=True)
    shutil.copyfile(bundle, target)
    data = target.read_bytes()
    print(f'{target} {len(data)} bytes sha256 {hashlib.sha256(data).hexdigest()}')


if __name__ == '__main__':
    main()
