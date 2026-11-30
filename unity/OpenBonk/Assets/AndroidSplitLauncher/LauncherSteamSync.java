package com.megabonk.launcher;

import android.app.ActivityManager;
import android.content.Context;
import java.io.File;
import java.io.IOException;
import java.util.Date;
import java.util.List;

/**
 * Plans and applies Steam Cloud syncs. The launcher syncs before the game
 * starts (asking the player on a conflict); LauncherSteamSyncJob uploads after
 * the game closes.
 */
final class LauncherSteamSync {
    static final class Plan {
        final LauncherSteamCloudPlan.Action action;
        final LauncherSteamCloud.Remote remote;
        final Date localTime;
        /** Enabled mods that change normal progress: uploads wait while any is on. */
        final List<String> progressMods;
        /** A run was played with such mods since the last sync: the player decides before it is uploaded. */
        final boolean modded;
        Plan(LauncherSteamCloudPlan.Action action, LauncherSteamCloud.Remote remote, Date localTime, List<String> progressMods, boolean modded) {
            this.action = action; this.remote = remote; this.localTime = localTime; this.progressMods = progressMods; this.modded = modded;
        }
        boolean uploadPaused() { return !progressMods.isEmpty(); }
    }

    static boolean enabled(Context context) {
        return LauncherSteamAccount.signedIn(context) && LauncherSteamAccount.cloudEnabled(context);
    }

    static Plan plan(Context context, LauncherSteamClient steam, LauncherSteamAccount account) throws IOException {
        LauncherSteamCloud.Remote remote = LauncherSteamCloud.remote(steam, account.steamId);
        String[] local = LauncherSteamCloud.localHashes(context);
        String[] synced = LauncherSteamAccount.syncedHashes(context, account.steamId, LauncherSteamCloud.FILES);
        LauncherSteamCloudPlan.Action action = LauncherSteamCloudPlan.decide(local, remote.sha, synced);
        android.util.Log.i("OpenBonk", "Steam Cloud plan " + action + " (change " + remote.changeNumber + "; local/cloud/synced "
            + summary(local) + " / " + summary(remote.sha) + " / " + summary(synced) + ")");
        // Progression and stats travel together; a half-present side cannot be copied.
        if (action == LauncherSteamCloudPlan.Action.UPLOAD && !complete(local)) action = LauncherSteamCloudPlan.Action.NONE;
        if (action == LauncherSteamCloudPlan.Action.DOWNLOAD && !complete(remote.sha)) action = LauncherSteamCloudPlan.Action.NONE;
        if (action == LauncherSteamCloudPlan.Action.NONE && java.util.Arrays.equals(local, remote.sha) && complete(local))
            LauncherSteamAccount.setSyncedHashes(context, LauncherSteamCloud.FILES, local);
        return new Plan(action, remote, LauncherSteamCloud.localNewest(context),
            LauncherModState.enabledProgressMods(context), LauncherSteamAccount.moddedSinceSync(context));
    }

    /** Applies DOWNLOAD or UPLOAD (also as the player's choice after a conflict). */
    static void apply(Context context, LauncherSteamClient steam, LauncherSteamAccount account, Plan plan,
                      LauncherSteamCloudPlan.Action action) throws IOException {
        if (action == LauncherSteamCloudPlan.Action.DOWNLOAD) {
            // Never replace save files under a running game, even one in the background.
            if (LauncherSteamCloud.gameRunning(context)) throw new IOException("close the game before syncing");
            LauncherSteamCloud.download(context, steam, plan.remote);
            LauncherSteamAccount.setSyncedHashes(context, LauncherSteamCloud.FILES, plan.remote.sha);
            LauncherSteamAccount.setModdedSinceSync(context, false); // the modded progress was replaced (and backed up)
        } else if (action == LauncherSteamCloudPlan.Action.UPLOAD) {
            String[] uploaded = LauncherSteamCloud.upload(context, steam, account, plan.remote);
            if (!java.util.Arrays.equals(uploaded, LauncherSteamCloud.localHashes(context))) throw new IOException("save files changed during the upload");
            LauncherSteamAccount.setSyncedHashes(context, LauncherSteamCloud.FILES, uploaded);
            LauncherSteamAccount.setModdedSinceSync(context, false);
        }
    }

    /**
     * Uploads this device's progress when only this device changed. Used after
     * the game closes; downloads and conflicts wait for the launcher, where the
     * player can choose. Returns false when the game is still in use.
     */
    static boolean uploadIfOnlyLocalChanged(Context context) throws IOException {
        if (!enabled(context)) return true;
        if (gameInUse(context)) return false;
        if (!LauncherSteamCloud.LOCK.tryLock()) return true;
        try {
            LauncherSteamAccount account = LauncherSteamAccount.load(context);
            if (account == null) return true;
            try (LauncherSteamClient steam = LauncherSteamClient.open(context, account)) {
                Plan plan = plan(context, steam, account);
                // Progress made with progress-changing mods waits for the player, in the launcher.
                if (plan.action == LauncherSteamCloudPlan.Action.UPLOAD && !plan.uploadPaused() && !plan.modded) {
                    if (gameInUse(context)) return false;
                    apply(context, steam, account, plan, LauncherSteamCloudPlan.Action.UPLOAD);
                    android.util.Log.i("OpenBonk", "Uploaded progress to Steam Cloud");
                }
                return true;
            }
        } finally {
            LauncherSteamCloud.LOCK.unlock();
        }
    }

    /**
     * The game is in use while its process is visible, or while it saved
     * moments ago. A game left in the background stops blocking the upload once
     * its save files have been quiet for a while.
     */
    static boolean gameInUse(Context context) throws IOException {
        ActivityManager manager = (ActivityManager) context.getSystemService(Context.ACTIVITY_SERVICE);
        List<ActivityManager.RunningAppProcessInfo> processes = manager == null ? null : manager.getRunningAppProcesses();
        if (processes == null) return false;
        String game = context.getPackageName() + ":game";
        for (ActivityManager.RunningAppProcessInfo process : processes) {
            if (!game.equals(process.processName)) continue;
            if (process.importance <= ActivityManager.RunningAppProcessInfo.IMPORTANCE_VISIBLE) return true;
            long newest = 0;
            for (String name : LauncherSteamCloud.FILES) newest = Math.max(newest, new File(LauncherSteamCloud.localDir(context), name).lastModified());
            return System.currentTimeMillis() - newest < 60_000;
        }
        return false;
    }

    private static String summary(String[] hashes) {
        StringBuilder out = new StringBuilder();
        for (String hash : hashes) out.append(out.length() == 0 ? "" : ",").append(hash == null ? "-" : hash.substring(0, 8));
        return out.toString();
    }

    private static boolean complete(String[] hashes) {
        for (String hash : hashes) if (hash == null) return false;
        return true;
    }

    private LauncherSteamSync() {}
}
