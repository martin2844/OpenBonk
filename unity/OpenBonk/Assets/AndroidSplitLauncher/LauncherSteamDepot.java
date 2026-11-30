package com.megabonk.launcher;

import java.io.BufferedOutputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Comparator;
import java.util.HashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.concurrent.CancellationException;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.concurrent.atomic.AtomicLong;
import java.util.zip.Deflater;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;
import in.dragonbra.javasteam.enums.EResult;
import in.dragonbra.javasteam.steam.cdn.Client;
import in.dragonbra.javasteam.steam.cdn.Server;
import in.dragonbra.javasteam.steam.handlers.steamapps.PICSProductInfo;
import in.dragonbra.javasteam.steam.handlers.steamapps.PICSRequest;
import in.dragonbra.javasteam.steam.handlers.steamapps.SteamApps;
import in.dragonbra.javasteam.steam.handlers.steamapps.callback.DepotKeyCallback;
import in.dragonbra.javasteam.steam.handlers.steamapps.callback.PICSProductInfoCallback;
import in.dragonbra.javasteam.steam.handlers.steamapps.callback.PICSTokensCallback;
import in.dragonbra.javasteam.steam.handlers.steamcontent.SteamContent;
import in.dragonbra.javasteam.types.AsyncJobMultiple;
import in.dragonbra.javasteam.types.ChunkData;
import in.dragonbra.javasteam.types.DepotManifest;
import in.dragonbra.javasteam.types.FileData;
import in.dragonbra.javasteam.types.KeyValue;

/**
 * Downloads the Megabonk files OpenBonk needs from Steam, for an account that
 * owns the game, and writes them into a ZIP laid out like the PC helper's
 * (Megabonk_Data/...), so the normal import can take over. Every file is
 * checked against LauncherSteamInventory before the ZIP is finished.
 */
final class LauncherSteamDepot {
    interface Progress { void update(long doneBytes, long totalBytes); }

    static final class NotOwnedException extends IOException {
        NotOwnedException() { super("This Steam account does not own Megabonk"); }
    }

    /** Steam serves a Megabonk build this OpenBonk version does not support yet. */
    static final class VersionMismatchException extends IOException {
        VersionMismatchException(String path) { super("Steam has a different version of " + path); }
    }

    private static final int PARALLEL = 6, WINDOW = 12, ATTEMPTS = 6;
    private static final long CHUNK_TIMEOUT_SECONDS = 120;
    private static final String PREFIX = "Megabonk_Data/";

    static void download(LauncherSteamClient steam, File zip, Progress progress, AtomicBoolean cancelled) throws IOException {
        int app = LauncherSteamInventory.APP_ID, depot = LauncherSteamInventory.DEPOT_ID;
        SteamApps apps = steam.handler(SteamApps.class);
        DepotKeyCallback key = LauncherSteamClient.await(apps.getDepotDecryptionKey(depot, app).toFuture(), "get the depot key");
        if (key.getResult() != EResult.OK) throw new NotOwnedException();
        byte[] depotKey = key.getDepotKey();
        long manifestId = publicManifest(apps);
        SteamContent content = steam.handler(SteamContent.class);
        List<Server> servers = cdnServers(steam, content);
        long requestCode = steam.await(content.getManifestRequestCode(depot, app, manifestId, "public", null, steam.scope),
            "get permission to download the file list");
        Client cdn = new Client(steam.client); // Not closed: it shares the SteamClient's HTTP client.
        DepotManifest manifest = manifest(cdn, servers, manifestId, requestCode, depotKey);

        Map<String, FileData> byName = new HashMap<>();
        for (FileData file : manifest.getFiles()) byName.put(file.getFileName().replace('\\', '/'), file);
        int count = LauncherSteamInventory.PATHS.length;
        FileData[] picked = new FileData[count];
        long total = 0;
        for (int i = 0; i < count; i++) {
            FileData file = byName.get(PREFIX + LauncherSteamInventory.PATHS[i]);
            if (file == null || file.getTotalSize() != LauncherSteamInventory.SIZES[i])
                throw new VersionMismatchException(LauncherSteamInventory.PATHS[i]);
            picked[i] = file;
            for (ChunkData chunk : file.getChunks()) total += chunk.getCompressedLength();
        }
        AtomicLong done = new AtomicLong();
        progress.update(0, total);
        ExecutorService pool = Executors.newFixedThreadPool(PARALLEL);
        try (FileOutputStream out = new FileOutputStream(zip);
             ZipOutputStream archive = new ZipOutputStream(new BufferedOutputStream(out, 1 << 16))) {
            archive.setLevel(Deflater.NO_COMPRESSION);
            for (int i = 0; i < count; i++)
                writeFile(archive, i, picked[i], pool, cdn, servers, depotKey, done, total, progress, cancelled);
            archive.finish();
            archive.flush();
            out.getFD().sync();
        } catch (IOException | RuntimeException e) {
            zip.delete();
            throw e;
        } finally {
            pool.shutdownNow();
        }
    }

    private static long publicManifest(SteamApps apps) throws IOException {
        int app = LauncherSteamInventory.APP_ID;
        PICSTokensCallback tokens = LauncherSteamClient.await(apps.picsGetAccessTokens(app, null).toFuture(), "get the app token");
        Long token = tokens.getAppTokens().get(app);
        AsyncJobMultiple.ResultSet<PICSProductInfoCallback> results = LauncherSteamClient.await(
            apps.picsGetProductInfo(new PICSRequest(app, token == null ? 0L : token), null, false).toFuture(), "get the app info");
        for (PICSProductInfoCallback callback : results.getResults()) {
            PICSProductInfo info = callback.getApps().get(app);
            if (info == null) continue;
            KeyValue manifests = info.getKeyValues().get("depots").get(String.valueOf(LauncherSteamInventory.DEPOT_ID)).get("manifests");
            String gid = manifests.get("public").get("gid").asString();
            if (gid == null) gid = manifests.get("public").asString(); // older app info format
            if (gid == null || gid.isEmpty()) throw new IOException("Steam did not list Megabonk's public files");
            return Long.parseUnsignedLong(gid);
        }
        throw new IOException("Steam did not return Megabonk's app info");
    }

    private static List<Server> cdnServers(LauncherSteamClient steam, SteamContent content) throws IOException {
        List<Server> all = steam.await(content.getServersForSteamPipe(steam.client.getCellID(), 20, steam.scope), "find download servers");
        List<Server> usable = new ArrayList<>();
        for (Server server : all) {
            String type = server.getType();
            if (!"SteamCache".equals(type) && !"CDN".equals(type)) continue;
            if (server.getSteamChinaOnly() || server.getHost() == null) continue;
            int[] allowed = server.getAllowedAppIds();
            boolean ok = allowed.length == 0;
            for (int id : allowed) if (id == LauncherSteamInventory.APP_ID) ok = true;
            if (ok) usable.add(server);
        }
        if (usable.isEmpty()) throw new IOException("Steam did not offer a download server");
        usable.sort(Comparator.comparingDouble(Server::getWeightedLoad));
        return usable;
    }

    private static DepotManifest manifest(Client cdn, List<Server> servers, long manifestId, long requestCode, byte[] depotKey) throws IOException {
        IOException last = null;
        for (int i = 0; i < Math.min(4, servers.size()); i++) {
            try {
                DepotManifest manifest = LauncherSteamClient.await(cdn.downloadManifestFuture(LauncherSteamInventory.DEPOT_ID,
                    manifestId, requestCode, servers.get(i), depotKey, null, null), "download the file list", 90);
                if (manifest.getFilenamesEncrypted() && !manifest.decryptFilenames(depotKey))
                    throw new IOException("could not read the file list");
                return manifest;
            } catch (IOException e) { last = e; }
        }
        throw last;
    }

    private static final class Pending {
        final ChunkData chunk; final Future<byte[]> data;
        Pending(ChunkData chunk, Future<byte[]> data) { this.chunk = chunk; this.data = data; }
    }

    /** Streams one file into the ZIP in offset order, downloading a window of chunks ahead in parallel. */
    private static void writeFile(ZipOutputStream archive, int index, FileData file, ExecutorService pool, Client cdn,
                                  List<Server> servers, byte[] depotKey, AtomicLong done, long total, Progress progress,
                                  AtomicBoolean cancelled) throws IOException {
        String path = LauncherSteamInventory.PATHS[index];
        long size = LauncherSteamInventory.SIZES[index];
        List<ChunkData> chunks = new ArrayList<>(file.getChunks());
        chunks.sort(Comparator.comparingLong(ChunkData::getOffset));
        MessageDigest sha;
        try { sha = MessageDigest.getInstance("SHA-256"); }
        catch (NoSuchAlgorithmException e) { throw new IOException(e); }
        archive.putNextEntry(new ZipEntry(PREFIX + path));
        ArrayDeque<Pending> window = new ArrayDeque<>();
        int next = 0;
        long position = 0;
        try {
            while (next < chunks.size() && window.size() < WINDOW) window.add(submit(pool, cdn, servers, depotKey, chunks.get(next), next++, done, total, progress, cancelled));
            while (!window.isEmpty()) {
                if (cancelled.get()) throw new CancellationException("download cancelled");
                Pending pending = window.poll();
                byte[] data = result(pending.data);
                long offset = pending.chunk.getOffset();
                if (offset < position || offset + data.length > size) throw new IOException("unexpected file layout: " + path);
                position = zeros(archive, sha, position, offset);
                archive.write(data);
                sha.update(data);
                position += data.length;
                if (next < chunks.size()) window.add(submit(pool, cdn, servers, depotKey, chunks.get(next), next++, done, total, progress, cancelled));
            }
            position = zeros(archive, sha, position, size);
        } finally {
            for (Pending pending : window) pending.data.cancel(true);
        }
        archive.closeEntry();
        if (position != size || !hex(sha.digest()).equals(LauncherSteamInventory.SHA256[index]))
            throw new IOException("downloaded file failed verification: " + path);
    }

    /** Steam leaves all-zero regions out of a file's chunks. */
    private static long zeros(ZipOutputStream archive, MessageDigest sha, long position, long until) throws IOException {
        byte[] zero = null;
        while (position < until) {
            if (zero == null) zero = new byte[65536];
            int n = (int) Math.min(zero.length, until - position);
            archive.write(zero, 0, n);
            sha.update(zero, 0, n);
            position += n;
        }
        return position;
    }

    private static Pending submit(ExecutorService pool, Client cdn, List<Server> servers, byte[] depotKey, ChunkData chunk,
                                  int ordinal, AtomicLong done, long total, Progress progress, AtomicBoolean cancelled) {
        return new Pending(chunk, pool.submit(() -> {
            IOException last = null;
            for (int attempt = 0; attempt < ATTEMPTS; attempt++) {
                if (cancelled.get()) throw new CancellationException("download cancelled");
                Server server = servers.get((ordinal + attempt) % servers.size());
                byte[] buffer = new byte[Math.max(chunk.getCompressedLength(), chunk.getUncompressedLength())];
                try {
                    int written = LauncherSteamClient.await(cdn.downloadDepotChunkFuture(LauncherSteamInventory.DEPOT_ID, chunk,
                        server, buffer, depotKey, null, null), "download game data", CHUNK_TIMEOUT_SECONDS);
                    if (written != chunk.getUncompressedLength()) throw new IOException("chunk length differs");
                    progress.update(done.addAndGet(chunk.getCompressedLength()), total);
                    return written == buffer.length ? buffer : Arrays.copyOf(buffer, written);
                } catch (IOException e) {
                    last = e;
                    Thread.sleep(400L * (attempt + 1));
                }
            }
            throw last;
        }));
    }

    private static byte[] result(Future<byte[]> future) throws IOException {
        try { return future.get(); }
        catch (InterruptedException e) { Thread.currentThread().interrupt(); throw new CancellationException("download cancelled"); }
        catch (ExecutionException e) {
            Throwable cause = e.getCause();
            if (cause instanceof IOException) throw (IOException) cause;
            if (cause instanceof CancellationException) throw (CancellationException) cause;
            throw new IOException("download failed: " + cause, cause);
        }
    }

    static String hex(byte[] bytes) {
        StringBuilder out = new StringBuilder(bytes.length * 2);
        for (byte b : bytes) out.append(String.format(Locale.ROOT, "%02x", b & 255));
        return out.toString();
    }

    private LauncherSteamDepot() {}
}
