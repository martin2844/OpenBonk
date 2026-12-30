# Experimental WebGL player and mobile touch input

Each player must own and use their own legitimate, compatible Steam copy of
Megabonk. Prepare the assets locally from that copy. Keep builds, game-data
ZIPs, extracted assets, saves, profiles and account information private.
This contribution contains source and documentation only.

## Developer setup

Use Unity 2023.2.22f1 with WebGL Build Support in an isolated, assembled
OpenBonk workspace. This experiment assumes that the original scenes,
readable terrain meshes, localization tables and package references have
already been restored. The Android build guide alone does not produce a
WebGL-ready workspace. Asset preparation is still manual.

1. Switch the isolated workspace to WebGL. Keep native Android and Windows
   plugins out of the WebGL player. Verify the scene list and table references.
2. Select **OpenBonk > Build local WebGL Release**. Use **Build local
   experimental WebGL** for development diagnostics. The output is a new
   timestamped sibling directory. The scene callback must process terrain.
3. Run the following commands from the repository root, substituting the
   actual output directory. Serve only the private build directory.

```sh
python3 tools/prepare-webgl-performance-page.py /path/to/build
python3 -m http.server 64755 --bind 127.0.0.1 --directory /path/to/build
```

Open http://127.0.0.1:64755/performance.html on that computer. A phone's
loopback address points to the phone itself. Use a private device test setup
for Safari. Do not publish a playable build.

## Test plan and limitations

- Desktop — start a run, hold WASD, click to look, select a level-up or chest
  reward and check camera recapture. Escape and focus loss should release it.
  Browser activation rules can require another click.
- Touch — test landscape on an iPhone. Move on the left, drag on the right
  and tap jump concurrently. Check pause, map, selection screens, orientation
  changes and interrupted touches. Verify that the controls clear on blur.
- Settings — test remapping, duplicate rejection, reset, graphics presets,
  audio categories and reload at the same origin. Back up progress separately.
  Browser settings are local. Persistence of progression is unverified.
- The desktop prototype ran on Windows and macOS before the latest touch
  and pointer changes. The mobile adapter has only been checked in isolated
  tests. Safari, WebGL linking on current main, Android regression testing
  and a reproducible asset pipeline are still pending. Touch labels currently
  use Spanish. Mobile audio, memory pressure and performance need device tests.
