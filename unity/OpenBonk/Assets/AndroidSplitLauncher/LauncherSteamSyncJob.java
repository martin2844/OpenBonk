package com.megabonk.launcher;

import android.app.job.JobInfo;
import android.app.job.JobParameters;
import android.app.job.JobScheduler;
import android.app.job.JobService;
import android.content.ComponentName;
import android.content.Context;

/**
 * Uploads progress to Steam Cloud after the game closes. The launcher exits
 * when the game starts, so it schedules this job first; the job checks every
 * couple of minutes until the game is no longer in use.
 */
public final class LauncherSteamSyncJob extends JobService {
    private static final int JOB_ID = 0x0B0C5;
    private static final long RECHECK_MS = 2 * 60_000L, RETRY_MS = 10 * 60_000L;

    static void schedule(Context context, long delayMs) {
        JobScheduler scheduler = context.getSystemService(JobScheduler.class);
        if (scheduler == null) return;
        JobInfo job = new JobInfo.Builder(JOB_ID, new ComponentName(context, LauncherSteamSyncJob.class))
            .setRequiredNetworkType(JobInfo.NETWORK_TYPE_ANY)
            .setMinimumLatency(delayMs)
            .build();
        try { scheduler.schedule(job); }
        catch (RuntimeException e) { android.util.Log.w("OpenBonk", "Could not schedule the Steam Cloud upload", e); }
    }

    static void cancel(Context context) {
        JobScheduler scheduler = context.getSystemService(JobScheduler.class);
        if (scheduler != null) scheduler.cancel(JOB_ID);
    }

    @Override public boolean onStartJob(JobParameters params) {
        Context context = getApplicationContext();
        new Thread(() -> {
            long again = 0;
            try {
                if (!LauncherSteamSync.uploadIfOnlyLocalChanged(context)) again = RECHECK_MS;
            } catch (Exception e) {
                android.util.Log.w("OpenBonk", "Steam Cloud upload after the game failed", e);
                if (!(e instanceof LauncherSteamClient.SessionRefusedException) && LauncherSteamSync.enabled(context)) again = RETRY_MS;
            } finally {
                if (again > 0) schedule(context, again);
                jobFinished(params, false);
            }
        }, "openbonk-steam-sync-job").start();
        return true;
    }

    @Override public boolean onStopJob(JobParameters params) {
        return true; // Run again later; the sync is safe to repeat.
    }
}
