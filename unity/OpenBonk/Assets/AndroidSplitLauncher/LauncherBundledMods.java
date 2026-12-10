package com.megabonk.launcher;

import android.content.Context;
import android.content.SharedPreferences;
import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.nio.charset.StandardCharsets;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;

/** Offer the matching host-backed scanner offline, disabled, once per profile.
 * The marker respects subsequent removal; existing packages are left untouched.
 */
final class LauncherBundledMods {
    static void offerScanner(Context context) {
        SharedPreferences offered = context.getSharedPreferences("openbonk_bundled_mods", Context.MODE_PRIVATE);
        if (offered.getBoolean("map-scanner-v1", false)) return;
        File root = LauncherModState.modsRoot(context);
        if (root == null) return;
        try {
            if (!new File(root, "map-scanner").exists()) {
                LauncherModImporter.install(new ByteArrayInputStream(LauncherMapScannerPackage.bytes()), root,
                    context.getSharedPreferences(LauncherModState.PREFS, Context.MODE_PRIVATE));
            }
            offered.edit().putBoolean("map-scanner-v1", true).apply();
        } catch (Exception e) { android.util.Log.w("OpenBonk", "Could not prepare bundled Map Scanner", e); }
    }
}
