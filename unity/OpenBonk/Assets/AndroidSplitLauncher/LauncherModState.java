package com.megabonk.launcher;

import android.content.Context;
import android.content.SharedPreferences;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Comparator;
import java.util.HashSet;
import java.util.List;
import org.json.JSONObject;

/**
 * Installed mods as the launcher and its background jobs see them: their
 * manifests, whether each one is enabled, and which ones change normal
 * progress (and so pause Steam Cloud uploads).
 */
final class LauncherModState {
    static final String PREFS = "megabonk_mod_state";

    /** Hooks that only show information; every other hook changes how runs play. */
    private static final HashSet<String> INFO_HOOKS = new HashSet<>(Arrays.asList("chest_tracker", "minimap_zoom", "run_metrics"));

    static File modsRoot(Context context) {
        File root = context.getExternalFilesDir(null);
        return root == null ? null : new File(root, "Mods");
    }

    /** The manifest of an installed mod folder, or null if the folder is not a valid mod. */
    static JSONObject readManifest(File folder) {
        File file = new File(folder, "manifest.json");
        if (!file.isFile() || file.length() > 65536 || !new File(folder, "main.lua").isFile()) return null;
        try (InputStream in = new FileInputStream(file); ByteArrayOutputStream bytes = new ByteArrayOutputStream()) {
            byte[] buffer = new byte[4096];
            int read;
            while ((read = in.read(buffer)) != -1) {
                if (bytes.size() + read > 65536) return null;
                bytes.write(buffer, 0, read);
            }
            JSONObject manifest = new JSONObject(new String(bytes.toByteArray(), StandardCharsets.UTF_8));
            if (!folder.getName().equals(manifest.optString("id"))) return null;
            return isContent(manifest) || LauncherModHookValidation.validModHooks(manifest) ? manifest : null;
        } catch (Exception ignored) { return null; }
    }

    static boolean isContent(JSONObject manifest) {
        return (manifest.optInt("api") == 3 || manifest.optInt("api") == 4) && "content".equals(manifest.optString("kind"));
    }

    static String displayName(JSONObject manifest, String id) {
        if (manifest == null) return id;
        JSONObject map = manifest.optJSONObject("map");
        String name = (map == null ? manifest.optString("name", "") : map.optString("name", "")).trim();
        return name.isEmpty() ? id : name;
    }

    /** Whether the mod is on: the launcher's choice, else the old Unity preference, else the manifest default. */
    static boolean enabled(Context context, String id, JSONObject manifest) {
        SharedPreferences prefs = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE);
        boolean content = manifest.optInt("api") == 3 || manifest.optInt("api") == 4;
        boolean initial = !content && manifest.optBoolean("enabled", false);
        if (!content) {
            SharedPreferences legacy = context.getSharedPreferences(context.getPackageName() + ".v2.playerprefs", Context.MODE_PRIVATE);
            String oldKey = android.net.Uri.encode("megabonk.lua.enabled." + android.util.Base64.encodeToString(
                id.getBytes(StandardCharsets.UTF_8), android.util.Base64.NO_WRAP));
            if (legacy.contains(oldKey)) initial = legacy.getInt(oldKey, 0) != 0;
        }
        return prefs.getBoolean(id, initial);
    }

    /**
     * Mods that change normal progress: every gameplay hook (Unlock Everything,
     * Item Lab, starting tomes, stat changes, Retry, Offer Tools...) and any
     * content mod whose manifest says "affectsProgress": true. Content mods add
     * their own characters and maps, whose progress never leaves the phone.
     */
    static boolean changesProgress(JSONObject manifest) {
        if (manifest.optBoolean("affectsProgress", false)) return true;
        if (isContent(manifest)) return false;
        if (manifest.optInt("api") == 1) return !INFO_HOOKS.contains(manifest.optString("hook", ""));
        return true;
    }

    /** Names of the enabled mods that change normal progress, sorted. */
    static List<String> enabledProgressMods(Context context) {
        List<String> names = new ArrayList<>();
        File root = modsRoot(context);
        File[] folders = root == null ? null : root.listFiles(File::isDirectory);
        if (folders == null) return names;
        Arrays.sort(folders, Comparator.comparing(File::getName));
        for (File folder : folders) {
            JSONObject manifest = readManifest(folder);
            if (manifest != null && changesProgress(manifest) && enabled(context, folder.getName(), manifest))
                names.add(displayName(manifest, folder.getName()));
        }
        return names;
    }

    private LauncherModState() {}
}
