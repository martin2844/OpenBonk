package com.megabonk.launcher;

import android.app.ActivityManager;
import android.content.Context;
import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.file.Files;
import java.nio.file.LinkOption;
import java.security.MessageDigest;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Date;
import java.util.List;
import java.util.Locale;
import java.util.concurrent.locks.ReentrantLock;
import java.util.zip.ZipEntry;
import java.util.zip.ZipInputStream;
import in.dragonbra.javasteam.enums.EResult;
import in.dragonbra.javasteam.protobufs.steamclient.Enums.ECloudStoragePersistState;
import in.dragonbra.javasteam.steam.handlers.steamcloud.AppFileChangeList;
import in.dragonbra.javasteam.steam.handlers.steamcloud.AppFileInfo;
import in.dragonbra.javasteam.steam.handlers.steamcloud.AppUploadBatchResponse;
import in.dragonbra.javasteam.steam.handlers.steamcloud.FileDownloadInfo;
import in.dragonbra.javasteam.steam.handlers.steamcloud.FileUploadBlockDetails;
import in.dragonbra.javasteam.steam.handlers.steamcloud.FileUploadInfo;
import in.dragonbra.javasteam.steam.handlers.steamcloud.HttpHeaders;
import in.dragonbra.javasteam.steam.handlers.steamcloud.SteamCloud;
import in.dragonbra.javasteam.enums.ESteamRealm;

/**
 * Syncs Megabonk's progress with Steam Cloud. On PC, Steam Auto-Cloud keeps
 * Saves/CloudDir/&lt;SteamID64&gt;/*.json in the cloud under the
 * %WinAppDataLocalLow% root. On Android the game keeps the same files in
 * Saves/CloudDir/0. Only progression.json and stats.json are synced; the PC's
 * controller_config.json is never touched. Callers must make sure the game is
 * not running.
 */
final class LauncherSteamCloud {
    static final String[] FILES = { "progression.json", "stats.json" };
    static final String LOCAL_ACCOUNT = "0";
    private static final String ROOT = "%WinAppDataLocalLow%";
    private static final String CLOUD_DIR = "Ved/Megabonk/Saves/CloudDir/";
    private static final int FILE_LIMIT = 8 * 1024 * 1024;
    private static final int KEEP_BACKUPS = 5;
    /** Sync runs from the launcher and from the background job; never both at once. */
    static final ReentrantLock LOCK = new ReentrantLock();

    /** The cloud's copy of the save files. */
    static final class Remote {
        final String[] sha = new String[FILES.length];
        final String[] names = new String[FILES.length];
        final Date[] time = new Date[FILES.length];
        long changeNumber;
        long buildId;
        Date newest() {
            Date best = null;
            for (Date d : time) if (d != null && (best == null || d.after(best))) best = d;
            return best;
        }
    }

    static File cloudRoot(Context context) throws IOException {
        File root = context.getExternalFilesDir(null);
        if (root == null) throw new IOException("storage unavailable");
        return new File(root, "Saves/CloudDir");
    }

    static File localDir(Context context) throws IOException { return new File(cloudRoot(context), LOCAL_ACCOUNT); }

    static String cloudPrefix(long steamId) { return ROOT + CLOUD_DIR + Long.toUnsignedString(steamId) + "/"; }

    /** True while Megabonk's game process is alive. */
    static boolean gameRunning(Context context) {
        ActivityManager manager = (ActivityManager) context.getSystemService(Context.ACTIVITY_SERVICE);
        List<ActivityManager.RunningAppProcessInfo> processes = manager == null ? null : manager.getRunningAppProcesses();
        if (processes == null) return false;
        String game = context.getPackageName() + ":game";
        for (ActivityManager.RunningAppProcessInfo process : processes) if (game.equals(process.processName)) return true;
        return false;
    }

    static Remote remote(LauncherSteamClient steam, long steamId) throws IOException {
        AppFileChangeList list = LauncherSteamClient.await(
            steam.handler(SteamCloud.class).getAppFileListChange(LauncherSteamInventory.APP_ID, 0L, steam.scope), "list Steam Cloud files");
        Remote remote = new Remote();
        remote.changeNumber = list.getCurrentChangeNumber();
        remote.buildId = list.getAppBuildIDHwm();
        String prefix = cloudPrefix(steamId).toLowerCase(Locale.ROOT);
        List<String> prefixes = list.getPathPrefixes();
        for (AppFileInfo file : list.getFiles()) {
            if (file.getPersistState() != ECloudStoragePersistState.k_ECloudStoragePersistStatePersisted) continue;
            int index = file.getPathPrefixIndex();
            String name = index >= 0 && index < prefixes.size() ? join(prefixes.get(index), file.getFilename()) : file.getFilename();
            for (int i = 0; i < FILES.length; i++) {
                if (!name.toLowerCase(Locale.ROOT).equals(prefix + FILES[i])) continue;
                remote.sha[i] = LauncherSteamDepot.hex(file.getShaFile());
                remote.names[i] = name;
                remote.time[i] = file.getTimestamp();
            }
        }
        return remote;
    }

    private static String join(String prefix, String name) {
        if (prefix.isEmpty() || prefix.endsWith("/")) return prefix + name;
        return prefix + "/" + name;
    }

    /** SHA-1 of each local save file, or null when it is missing. */
    static String[] localHashes(Context context) throws IOException {
        File dir = localDir(context);
        String[] result = new String[FILES.length];
        for (int i = 0; i < FILES.length; i++) {
            File file = new File(dir, FILES[i]);
            if (file.isFile()) result[i] = LauncherSteamDepot.hex(sha1(read(file)));
        }
        return result;
    }

    static Date localNewest(Context context) throws IOException {
        long newest = 0;
        for (String name : FILES) newest = Math.max(newest, new File(localDir(context), name).lastModified());
        return newest == 0 ? null : new Date(newest);
    }

    /** Replaces the local save files with the cloud's, keeping the previous ones as a backup. */
    static void download(Context context, LauncherSteamClient steam, Remote remote) throws IOException {
        byte[][] data = new byte[FILES.length][];
        for (int i = 0; i < FILES.length; i++) {
            if (remote.names[i] == null) throw new IOException("Steam Cloud has no " + FILES[i]);
            data[i] = fetch(steam, remote.names[i]);
            if (!LauncherSteamDepot.hex(sha1(data[i])).equals(remote.sha[i])) throw new IOException("Steam Cloud sent a damaged " + FILES[i]);
        }
        // Readable and shaped like a save, or nothing is replaced.
        LauncherSaveCheck.read(data[0], data[1]);
        publish(context, data);
    }

    /** Saves the cloud's copy next to the local backups before this device's progress replaces it. */
    static void backupRemote(Context context, LauncherSteamClient steam, Remote remote) throws IOException {
        File root = cloudRoot(context);
        String stamp = new SimpleDateFormat("yyyyMMdd-HHmmss", Locale.ROOT).format(new Date());
        File backup = new File(root, ".profile-backup-" + LOCAL_ACCOUNT + "-steam-cloud-" + stamp);
        if (!backup.mkdirs()) throw new IOException("cannot back up the Steam Cloud save");
        for (int i = 0; i < FILES.length; i++) if (remote.names[i] != null) write(new File(backup, FILES[i]), fetch(steam, remote.names[i]));
        pruneBackups(root);
    }

    private static byte[] fetch(LauncherSteamClient steam, String name) throws IOException {
        FileDownloadInfo info = LauncherSteamClient.await(steam.handler(SteamCloud.class).clientFileDownload(
            LauncherSteamInventory.APP_ID, name, ESteamRealm.SteamGlobal, false, steam.scope), "find a Steam Cloud file");
        URL url = new URL((info.getUseHttps() ? "https://" : "http://") + info.getUrlHost() + info.getUrlPath());
        HttpURLConnection connection = (HttpURLConnection) url.openConnection();
        try {
            connection.setConnectTimeout(20000); connection.setReadTimeout(30000);
            for (HttpHeaders header : info.getRequestHeaders()) connection.setRequestProperty(header.getName(), header.getValue());
            int code = connection.getResponseCode();
            if (code / 100 != 2) throw new IOException("Steam Cloud download failed: HTTP " + code);
            byte[] body;
            try (InputStream in = connection.getInputStream()) { body = readLimited(in, FILE_LIMIT); }
            if (info.getFileSize() != info.getRawFileSize()) body = unzipSingle(body);
            if (body.length != info.getRawFileSize()) throw new IOException("Steam Cloud file has the wrong size");
            return body;
        } finally {
            connection.disconnect();
        }
    }

    /**
     * Uploads, as one batch, the local save files that differ from the cloud's.
     * Returns the SHA-1 digests of the files now in the cloud.
     */
    static String[] upload(Context context, LauncherSteamClient steam, LauncherSteamAccount account, Remote remote) throws IOException {
        File dir = localDir(context);
        byte[][] data = new byte[FILES.length][];
        String[] hashes = new String[FILES.length];
        long[] modified = new long[FILES.length];
        List<String> names = new ArrayList<>();
        for (int i = 0; i < FILES.length; i++) {
            File file = new File(dir, FILES[i]);
            modified[i] = file.lastModified();
            data[i] = read(file);
            if (data[i].length == 0) throw new IOException("empty save file " + FILES[i]);
            if (file.lastModified() != modified[i]) throw new IOException("save file changed while reading");
            hashes[i] = LauncherSteamDepot.hex(sha1(data[i]));
            if (!hashes[i].equals(remote.sha[i])) names.add(cloudPrefix(account.steamId) + FILES[i]);
        }
        // The PC game must never receive mod-only data (FILES is progression, stats).
        LauncherSaveCheck.requireVanilla(data[0], data[1]);
        if (names.isEmpty()) return hashes;
        SteamCloud cloud = steam.handler(SteamCloud.class);
        AppUploadBatchResponse batch = LauncherSteamClient.await(cloud.beginAppUploadBatch(LauncherSteamInventory.APP_ID,
            "OpenBonk (" + android.os.Build.MODEL + ")", names, new ArrayList<>(), account.clientId, remote.buildId, steam.scope),
            "start the Steam Cloud upload");
        boolean ok = false;
        try {
            for (int i = 0; i < FILES.length; i++) {
                String name = cloudPrefix(account.steamId) + FILES[i];
                if (names.contains(name)) uploadFile(steam, cloud, batch.getBatchID(), name, data[i], modified[i]);
            }
            ok = true;
        } finally {
            try {
                LauncherSteamClient.await(cloud.completeAppUploadBatch(LauncherSteamInventory.APP_ID, batch.getBatchID(),
                    ok ? EResult.OK : EResult.Fail, steam.scope), "finish the Steam Cloud upload");
            } catch (IOException e) {
                if (ok) throw e;
            }
        }
        // Read the result back: only a cloud that now matches this device counts as synced.
        Remote after = remote(steam, account.steamId);
        if (!Arrays.equals(after.sha, hashes)) throw new IOException("Steam Cloud does not show the uploaded progress");
        return hashes;
    }

    private static void uploadFile(LauncherSteamClient steam, SteamCloud cloud, long batchId, String name, byte[] data, long modified) throws IOException {
        byte[] sha = sha1(data);
        Integer cell = steam.client.getCellID();
        FileUploadInfo info = LauncherSteamClient.await(cloud.beginFileUpload(LauncherSteamInventory.APP_ID, data.length, data.length,
            sha, new Date(modified), name, -1, cell == null ? 0 : cell, false, false, null, batchId, steam.scope), "start a Steam Cloud upload");
        if (info.getEncryptFile()) throw new IOException("Steam Cloud asked for an encrypted upload");
        // No blocks: the cloud already stores this exact file, and committing would only report false.
        if (info.getBlockRequests().isEmpty()) return;
        boolean sent = false;
        try {
            for (FileUploadBlockDetails block : info.getBlockRequests()) put(block, data);
            sent = true;
        } finally {
            Boolean committed = LauncherSteamClient.await(cloud.commitFileUpload(sent, LauncherSteamInventory.APP_ID, sha, name, steam.scope),
                "save the Steam Cloud upload");
            if (sent && !Boolean.TRUE.equals(committed)) throw new IOException("Steam Cloud did not accept " + name);
        }
    }

    private static void put(FileUploadBlockDetails block, byte[] data) throws IOException {
        long offset = block.getBlockOffset();
        int length = block.getBlockLength();
        if (offset < 0 || length < 0 || offset + length > data.length) throw new IOException("unexpected upload block");
        URL url = new URL((block.getUseHttps() ? "https://" : "http://") + block.getUrlHost() + block.getUrlPath());
        HttpURLConnection connection = (HttpURLConnection) url.openConnection();
        try {
            connection.setConnectTimeout(20000); connection.setReadTimeout(30000);
            connection.setRequestMethod("PUT");
            connection.setDoOutput(true);
            connection.setFixedLengthStreamingMode(length);
            // Steam's own client headers; Steam's per-block headers below take precedence.
            connection.setRequestProperty("User-Agent", "Valve/Steam HTTP Client 1.0");
            connection.setRequestProperty("Content-Type", "application/octet-stream");
            for (HttpHeaders header : block.getRequestHeaders()) connection.setRequestProperty(header.getName(), header.getValue());
            try (OutputStream out = connection.getOutputStream()) { out.write(data, (int) offset, length); }
            int code = connection.getResponseCode();
            if (code / 100 != 2) throw new IOException("Steam Cloud upload failed: HTTP " + code);
        } finally {
            connection.disconnect();
        }
    }

    /**
     * Writes new save files the way the game's own profile import does: the
     * account folder is rebuilt in a staging folder and swapped in, and the
     * previous folder is kept as a backup.
     */
    private static void publish(Context context, byte[][] data) throws IOException {
        File root = cloudRoot(context);
        if (!root.isDirectory() && !root.mkdirs()) throw new IOException("cannot create the save folder");
        File current = new File(root, LOCAL_ACCOUNT), previous = new File(root, ".profile-previous-" + LOCAL_ACCOUNT);
        if (previous.exists()) throw new IOException("an earlier profile change needs recovery; start the game once first");
        File stage = new File(root, ".profile-stage-steam-" + System.nanoTime());
        boolean moved = false, published = false;
        try {
            if (!stage.mkdir()) throw new IOException("cannot create a staging folder");
            if (current.isDirectory()) copyFlat(current, stage);
            for (int i = 0; i < FILES.length; i++) {
                write(new File(stage, FILES[i]), data[i]);
                write(new File(stage, FILES[i] + ".bak"), data[i]);
            }
            if (current.exists()) { if (!current.renameTo(previous)) throw new IOException("cannot keep the previous save"); moved = true; }
            if (!stage.renameTo(current)) throw new IOException("cannot publish the new save");
            published = true;
            if (moved) {
                String stamp = new SimpleDateFormat("yyyyMMdd-HHmmss", Locale.ROOT).format(new Date());
                if (!previous.renameTo(new File(root, ".profile-backup-" + LOCAL_ACCOUNT + "-steam-" + stamp)))
                    android.util.Log.w("OpenBonk", "Previous save kept at " + previous);
                pruneBackups(root);
            }
        } finally {
            if (!published && moved && !current.exists()) previous.renameTo(current);
            deleteTree(stage);
        }
    }

    private static void copyFlat(File from, File to) throws IOException {
        File[] files = from.listFiles();
        if (files == null) throw new IOException("cannot read the save folder");
        for (File file : files) {
            if (Files.isSymbolicLink(file.toPath())) continue;
            if (file.isDirectory()) {
                File dir = new File(to, file.getName());
                if (!dir.mkdir()) throw new IOException("cannot copy the save folder");
                copyFlat(file, dir);
            } else if (Files.isRegularFile(file.toPath(), LinkOption.NOFOLLOW_LINKS)) {
                write(new File(to, file.getName()), read(file));
            }
        }
    }

    private static void pruneBackups(File root) {
        File[] backups = root.listFiles((dir, name) -> name.startsWith(".profile-backup-" + LOCAL_ACCOUNT + "-steam-"));
        if (backups == null || backups.length <= KEEP_BACKUPS) return;
        Arrays.sort(backups, (a, b) -> a.getName().compareTo(b.getName()));
        for (int i = 0; i < backups.length - KEEP_BACKUPS; i++) deleteTree(backups[i]);
    }

    private static void write(File file, byte[] data) throws IOException {
        try (FileOutputStream out = new FileOutputStream(file)) { out.write(data); out.getFD().sync(); }
    }

    static byte[] read(File file) throws IOException {
        if (!Files.isRegularFile(file.toPath(), LinkOption.NOFOLLOW_LINKS)) throw new IOException("missing " + file.getName());
        try (InputStream in = new FileInputStream(file)) { return readLimited(in, FILE_LIMIT); }
    }

    private static byte[] readLimited(InputStream in, int limit) throws IOException {
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        byte[] buffer = new byte[16384];
        for (int n; (n = in.read(buffer)) != -1; ) {
            if (out.size() + n > limit) throw new IOException("file too large");
            out.write(buffer, 0, n);
        }
        return out.toByteArray();
    }

    private static byte[] unzipSingle(byte[] zipped) throws IOException {
        try (ZipInputStream zip = new ZipInputStream(new ByteArrayInputStream(zipped))) {
            ZipEntry entry = zip.getNextEntry();
            if (entry == null) throw new IOException("empty Steam Cloud archive");
            return readLimited(zip, FILE_LIMIT);
        }
    }

    static byte[] sha1(byte[] data) throws IOException {
        try { return MessageDigest.getInstance("SHA-1").digest(data); }
        catch (java.security.NoSuchAlgorithmException e) { throw new IOException(e); }
    }

    private static void deleteTree(File file) {
        if (file.isDirectory() && !Files.isSymbolicLink(file.toPath())) {
            File[] children = file.listFiles();
            if (children != null) for (File child : children) deleteTree(child);
        }
        file.delete();
    }

    private LauncherSteamCloud() {}
}
