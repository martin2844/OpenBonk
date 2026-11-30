package com.megabonk.launcher;

import android.content.Context;
import android.content.SharedPreferences;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.security.SecureRandom;
import java.util.Arrays;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

/**
 * The Steam account signed in to this launcher. OpenBonk never stores the
 * password: only the session token Steam returns, encrypted with an Android
 * Keystore key that cannot leave this device. If the key is lost (for example
 * after a backup is restored on another phone), the player is signed out.
 */
final class LauncherSteamAccount {
    private static final String PREFS = "openbonk_steam";
    private static final String KEY_ALIAS = "openbonk_steam_session";
    private static final String ACCOUNT = "account_name", STEAM_ID = "steam_id", TOKEN = "refresh_token",
        GUARD = "guard_data", CLIENT_ID = "client_id", LOGIN_ID = "login_id", CELL_ID = "cell_id", PERSONA = "persona_name", MODDED = "modded_since_sync",
        CLOUD = "cloud_sync", SYNCED = "cloud_synced_";

    final String accountName;
    final long steamId;
    final String refreshToken;
    final String guardData;
    final long clientId;

    private LauncherSteamAccount(String accountName, long steamId, String refreshToken, String guardData, long clientId) {
        this.accountName = accountName; this.steamId = steamId; this.refreshToken = refreshToken;
        this.guardData = guardData; this.clientId = clientId;
    }

    private static SharedPreferences prefs(Context context) {
        return context.getApplicationContext().getSharedPreferences(PREFS, Context.MODE_PRIVATE);
    }

    /** The signed-in account, or null. */
    static synchronized LauncherSteamAccount load(Context context) {
        SharedPreferences p = prefs(context);
        String name = p.getString(ACCOUNT, null), token = p.getString(TOKEN, null);
        if (name == null || token == null) return null;
        try {
            String guard = p.getString(GUARD, null);
            return new LauncherSteamAccount(name, p.getLong(STEAM_ID, 0L), decrypt(token),
                guard == null ? null : decrypt(guard), p.getLong(CLIENT_ID, 0L));
        } catch (Exception e) {
            android.util.Log.w("OpenBonk", "Steam session can no longer be read; signing out", e);
            clear(context);
            return null;
        }
    }

    static boolean signedIn(Context context) {
        SharedPreferences p = prefs(context);
        return p.contains(ACCOUNT) && p.contains(TOKEN);
    }

    /** The account name, without reading the session token. */
    static String accountName(Context context) { return prefs(context).getString(ACCOUNT, null); }

    /** The Steam profile name, once Steam has sent it. */
    static String personaName(Context context) { return prefs(context).getString(PERSONA, null); }

    static void setPersonaName(Context context, String name) {
        if (name != null && !name.trim().isEmpty()) prefs(context).edit().putString(PERSONA, name.trim()).apply();
    }

    /** The name to show: the profile name, or the account name until Steam sends it. */
    static String displayName(Context context) {
        String persona = personaName(context);
        return persona != null ? persona : accountName(context);
    }

    static synchronized void save(Context context, String accountName, long steamId, String refreshToken,
                                  String guardData, long clientId) throws Exception {
        SharedPreferences p = prefs(context);
        SharedPreferences.Editor edit = p.edit();
        // A different account starts with a clean sync history.
        if (p.getLong(STEAM_ID, 0L) != steamId) clearSyncedHashes(p, edit);
        edit.putString(ACCOUNT, accountName).putLong(STEAM_ID, steamId).putString(TOKEN, encrypt(refreshToken))
            .putLong(CLIENT_ID, clientId);
        if (guardData != null) edit.putString(GUARD, encrypt(guardData));
        if (!edit.commit()) throw new java.io.IOException("cannot save the Steam session");
    }

    /** Signs out. Keeps the per-install login ID and the cloud preference. */
    static synchronized void clear(Context context) {
        SharedPreferences p = prefs(context);
        SharedPreferences.Editor edit = p.edit().remove(ACCOUNT).remove(STEAM_ID).remove(TOKEN).remove(GUARD).remove(CLIENT_ID).remove(PERSONA);
        clearSyncedHashes(p, edit);
        edit.commit();
    }

    private static void clearSyncedHashes(SharedPreferences p, SharedPreferences.Editor edit) {
        for (String key : p.getAll().keySet()) if (key.startsWith(SYNCED)) edit.remove(key);
    }

    /** A stable ID for this install, so Steam does not confuse its session with the PC's. */
    static synchronized int loginId(Context context) {
        SharedPreferences p = prefs(context);
        int id = p.getInt(LOGIN_ID, 0);
        if (id == 0) {
            do id = new SecureRandom().nextInt() & 0x7fffffff; while (id == 0);
            p.edit().putInt(LOGIN_ID, id).commit();
        }
        return id;
    }

    static int cellId(Context context) { return prefs(context).getInt(CELL_ID, 0); }
    static void setCellId(Context context, int cellId) { if (cellId > 0) prefs(context).edit().putInt(CELL_ID, cellId).apply(); }

    /** Whether a run was played with progress-changing mods since this phone last synced. */
    static boolean moddedSinceSync(Context context) { return prefs(context).getBoolean(MODDED, false); }
    static void setModdedSinceSync(Context context, boolean modded) { prefs(context).edit().putBoolean(MODDED, modded).commit(); }

    static boolean cloudEnabled(Context context) { return prefs(context).getBoolean(CLOUD, true); }
    static void setCloudEnabled(Context context, boolean enabled) { prefs(context).edit().putBoolean(CLOUD, enabled).commit(); }

    /** SHA-1 digests of the save files at the last sync, or nulls. */
    static String[] syncedHashes(Context context, long steamId, String[] files) {
        SharedPreferences p = prefs(context);
        String[] result = new String[files.length];
        if (p.getLong(STEAM_ID, 0L) != steamId) return result;
        for (int i = 0; i < files.length; i++) result[i] = p.getString(SYNCED + files[i], null);
        return result;
    }

    static boolean setSyncedHashes(Context context, String[] files, String[] hashes) {
        SharedPreferences.Editor edit = prefs(context).edit();
        for (int i = 0; i < files.length; i++) {
            if (hashes[i] == null) edit.remove(SYNCED + files[i]);
            else edit.putString(SYNCED + files[i], hashes[i]);
        }
        return edit.commit();
    }

    private static SecretKey key() throws Exception {
        KeyStore store = KeyStore.getInstance("AndroidKeyStore");
        store.load(null);
        KeyStore.Entry entry = store.getEntry(KEY_ALIAS, null);
        if (entry instanceof KeyStore.SecretKeyEntry) return ((KeyStore.SecretKeyEntry) entry).getSecretKey();
        KeyGenerator generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
        generator.init(new KeyGenParameterSpec.Builder(KEY_ALIAS, KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
            .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
            .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
            .setKeySize(256)
            .build());
        return generator.generateKey();
    }

    private static String encrypt(String plain) throws Exception {
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.ENCRYPT_MODE, key());
        byte[] iv = cipher.getIV(), sealed = cipher.doFinal(plain.getBytes(StandardCharsets.UTF_8));
        byte[] out = Arrays.copyOf(iv, iv.length + sealed.length);
        System.arraycopy(sealed, 0, out, iv.length, sealed.length);
        return iv.length + ":" + Base64.encodeToString(out, Base64.NO_WRAP);
    }

    private static String decrypt(String stored) throws Exception {
        int colon = stored.indexOf(':');
        int ivLength = Integer.parseInt(stored.substring(0, colon));
        byte[] data = Base64.decode(stored.substring(colon + 1), Base64.NO_WRAP);
        if (ivLength < 12 || ivLength > 16 || data.length <= ivLength) throw new java.io.IOException("damaged Steam session");
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.DECRYPT_MODE, key(), new GCMParameterSpec(128, data, 0, ivLength));
        return new String(cipher.doFinal(data, ivLength, data.length - ivLength), StandardCharsets.UTF_8);
    }
}
