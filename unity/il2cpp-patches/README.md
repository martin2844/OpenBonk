# IL2CPP runtime patches

`tools/refresh-preserved-runtime.py` inserts these snippets into the IL2CPP
runtime that Unity 2023.2.22f1 exports, before `BuildIl2CppTask` compiles it.
The patch points (file and anchor for each snippet) are listed in
`IL2CPP_PATCH_POINTS` in that script.

## Boehm GC stack range guard (issues #35, #52)

On an AYN Thor (Android 13) and a Pixel 9 Pro XL (Android 17), the first
garbage collection in Unity's startup crashed with SIGBUS in `GC_mark_from`.
Resolving the tombstones against the build's `libil2cpp.so` symbols showed the
collector scanning a thread "stack" that started just below the kernel's
`[vvar]` mapping and ended at the top of the main thread's stack: 15 to 40 GB.
It faulted reading the second `[vvar]` page. That page is the time-namespace
page, and reading it raises SIGBUS when the process has no time namespace. The
stack pointer saved for that thread was not on its stack, most likely on its
signal stack.

- `bdwgc-stack-guard-helpers.c` goes before `GC_push_all_stacks` in
  `external/bdwgc/pthread_stop_world.c`. A saved range is suspicious when it is
  inverted or larger than 64 MB, far above any stack in use. For such a range,
  the helper finds the mappings of `lo` and of the stack top. It reads
  `/proc/self/maps` using only system calls and a stack buffer, because other
  threads are stopped. It then scans what can hold that thread's pointers:
  - from `lo` to the end of its own mapping (the signal frames and their saved
    registers);
  - the whole mapping below the stack top.

  Only readable, writable mappings without a backing device are scanned, so
  `[vvar]` and device memory never are.
- `bdwgc-stack-guard-check.c` makes `GC_push_all_stacks` use the helper for
  suspicious ranges. Ordinary ranges are pushed exactly as before.
- `bdwgc-stack-guard-log.c` makes `GC_start_world` log
  `OpenBonk: GC: thread stack range ... was not a stack` once the other threads
  run again, so a later startup report shows whether the guard triggered.
