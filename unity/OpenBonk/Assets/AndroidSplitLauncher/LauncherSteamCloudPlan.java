package com.megabonk.launcher;

/**
 * Decides how to reconcile this device's save files with Steam Cloud. Pure
 * logic, so it can be checked on a desktop JVM.
 *
 * For each save file the caller passes three SHA-1 digests (null when absent):
 * the file on this device, the file in Steam Cloud, and the file as it was at
 * this device's last successful sync. The files are reconciled as one unit, so
 * progression and stats never come from different devices.
 */
final class LauncherSteamCloudPlan {
    enum Action { NONE, DOWNLOAD, UPLOAD, CONFLICT }

    static Action decide(String[] local, String[] cloud, String[] synced) {
        if (local.length != cloud.length || local.length != synced.length) throw new IllegalArgumentException("file count");
        boolean download = false, upload = false, conflict = false;
        for (int i = 0; i < local.length; i++) {
            String l = local[i], c = cloud[i], s = synced[i];
            if (same(l, c)) continue;
            if (c == null) upload = true;                       // nothing in the cloud yet
            else if (l == null) download = true;                // nothing on this device yet
            else if (s != null && s.equals(l)) download = true; // only the cloud changed
            else if (s != null && s.equals(c)) upload = true;   // only this device changed
            else conflict = true;                               // both changed, or never synced and different
        }
        if (conflict || (download && upload)) return Action.CONFLICT;
        if (download) return Action.DOWNLOAD;
        return upload ? Action.UPLOAD : Action.NONE;
    }

    private static boolean same(String a, String b) { return a == null ? b == null : a.equals(b); }

    private LauncherSteamCloudPlan() {}
}
