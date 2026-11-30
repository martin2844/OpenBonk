package com.megabonk.launcher;

/**
 * Checks the Steam Cloud sync decisions. Run from the repository root:
 * javac -d /tmp/plan unity/OpenBonk/Assets/AndroidSplitLauncher/LauncherSteamCloudPlan.java tools/tests/LauncherSteamCloudPlanCheck.java
 * java -cp /tmp/plan com.megabonk.launcher.LauncherSteamCloudPlanCheck
 */
public final class LauncherSteamCloudPlanCheck {
    private static final String A = "a", B = "b", C = "c";

    private static void expect(LauncherSteamCloudPlan.Action want, String[] local, String[] cloud, String[] synced, String label) {
        LauncherSteamCloudPlan.Action got = LauncherSteamCloudPlan.decide(local, cloud, synced);
        if (got != want) throw new AssertionError(label + ": expected " + want + ", got " + got);
    }

    private static String[] of(String... values) { return values; }

    public static void main(String[] args) {
        expect(LauncherSteamCloudPlan.Action.NONE, of(A, B), of(A, B), of(null, null), "already identical, never synced");
        expect(LauncherSteamCloudPlan.Action.NONE, of(null, null), of(null, null), of(null, null), "nothing anywhere");
        expect(LauncherSteamCloudPlan.Action.DOWNLOAD, of(null, null), of(A, B), of(null, null), "fresh device");
        expect(LauncherSteamCloudPlan.Action.UPLOAD, of(A, B), of(null, null), of(null, null), "empty cloud");
        expect(LauncherSteamCloudPlan.Action.DOWNLOAD, of(A, B), of(C, B), of(A, B), "played on the PC");
        expect(LauncherSteamCloudPlan.Action.UPLOAD, of(C, B), of(A, B), of(A, B), "played on this device");
        expect(LauncherSteamCloudPlan.Action.UPLOAD, of(C, C), of(A, B), of(A, B), "both files changed here");
        expect(LauncherSteamCloudPlan.Action.CONFLICT, of(C, B), of(B, B), of(A, B), "both sides changed one file");
        expect(LauncherSteamCloudPlan.Action.CONFLICT, of(C, B), of(A, C), of(A, B), "each side changed a different file");
        expect(LauncherSteamCloudPlan.Action.CONFLICT, of(A, B), of(C, B), of(null, null), "never synced and different");
        expect(LauncherSteamCloudPlan.Action.DOWNLOAD, of(null, B), of(A, B), of(null, B), "one file missing here");
        try {
            LauncherSteamCloudPlan.decide(of(A), of(A, B), of(A, B));
            throw new AssertionError("mismatched lengths accepted");
        } catch (IllegalArgumentException expected) { }
        System.out.println("PASS: Steam Cloud sync decisions");
    }
}
