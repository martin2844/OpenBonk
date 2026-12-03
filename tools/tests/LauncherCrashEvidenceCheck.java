package com.megabonk.launcher;

import java.time.Instant;

public final class LauncherCrashEvidenceCheck {
    public static void main(String[] args) {
        long start = Instant.parse("2026-12-03T06:00:00Z").toEpochMilli();
        long exit = start + 3000;
        String current = "Timestamp: 2026-12-03 07:00:02.321654+0100\n"
            + "pid: 123, tid: 456, name: UnityMain >>> game <<<\n"
            + "signal 11 (SIGSEGV), code 1 (SEGV_MAPERR)\n\nbacktrace:\n#00 pc ...";
        require(LauncherCrashEvidence.matchesTombstone(current, 123, 11, start, exit), "matching tombstone");
        require(!LauncherCrashEvidence.matchesTombstone(current.replace("12-03", "11-29"), 123, 11, start, exit), "stale tombstone");
        require(!LauncherCrashEvidence.matchesTombstone(current, 124, 11, start, exit), "different PID");
        require(!LauncherCrashEvidence.matchesTombstone(current, 123, 7, start, exit), "different signal");
        require(!LauncherCrashEvidence.matchesTombstone(current, 123, 11, start, start + 2000), "later launch");
        require(!LauncherCrashEvidence.matchesTombstone(current.replace("+0100", ""), 123, 11, start, exit), "missing timestamp offset");
        long seconds = start / 1000;
        String kept = (seconds + 1) + ".300 123 456 F libc: matching crash";
        String logs = (seconds - 1) + ".900 123 456 F libc: stale PID\n"
            + (seconds + 1) + ".200 124 456 F libc: unrelated crash\n" + kept + "\n"
            + (seconds + 3) + ".010 123 456 F libc: next attempt";
        require(LauncherCrashEvidence.matchingLogcat(logs, 123, start, exit).equals(kept + "\n"), "only matching logcat rows");
        System.out.println("LauncherCrashEvidenceCheck PASS");
    }

    private static void require(boolean valid, String message) {
        if (!valid) throw new AssertionError(message);
    }
}
