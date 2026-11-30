package com.megabonk.launcher;

import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.Iterator;
import java.util.List;
import java.util.Set;
import org.json.JSONArray;
import org.json.JSONObject;

/**
 * Checks progression.json and stats.json before they leave the phone. The PC
 * game shares them through Steam Cloud and must not receive mod-only data: the
 * game keeps that in openbonk-mod-progress.json (OpenBonkModSaveSplit.cs) and
 * these rules mirror the split.
 */
final class LauncherSaveCheck {
    /** OpenBonkContentIds puts every mod ID at or above this value. */
    private static final long MOD_BASE = 0x40000000L;

    /** Thrown when a save still mixes mod data into the shared files. */
    static final class ModDataException extends IOException {
        final List<String> found;
        ModDataException(List<String> found) { super("save still contains mod data: " + found); this.found = found; }
    }

    /** Decrypts both files and checks their shape. */
    static JSONObject[] read(byte[] progression, byte[] stats) throws IOException {
        try {
            JSONObject p = LauncherProfileZipValidator.decrypt(new String(progression, StandardCharsets.US_ASCII));
            JSONObject s = LauncherProfileZipValidator.decrypt(new String(stats, StandardCharsets.US_ASCII));
            if (!LauncherProfileZipValidator.validProfile(p, s)) throw new IOException("save files have an unexpected layout");
            return new JSONObject[] { p, s };
        } catch (IOException e) {
            throw e;
        } catch (Exception e) {
            throw new IOException("save files cannot be read: " + e.getMessage(), e);
        }
    }

    /** Refuses files that still carry mod-only data. */
    static void requireVanilla(byte[] progression, byte[] stats) throws IOException {
        JSONObject[] files = read(progression, stats);
        List<String> found = modData(files[0], files[1]);
        if (!found.isEmpty()) throw new ModDataException(found);
    }

    /** Where mod-only data sits in the decrypted files (empty when they are safe for the PC game). */
    static List<String> modData(JSONObject progression, JSONObject stats) {
        List<String> found = new ArrayList<>();
        JSONObject characters = progression.optJSONObject("characterProgression");
        for (String key : keys(characters)) if (modNumber(key)) found.add("characterProgression/" + key);
        JSONObject meta = progression.optJSONObject("menuMeta");
        if (meta != null) {
            if (meta.has("lastSelectedModMap") && !meta.isNull("lastSelectedModMap")) found.add("menuMeta/lastSelectedModMap");
            JSONObject maps = meta.optJSONObject("mapsProgress");
            for (String map : keys(maps)) {
                if (modNumber(map)) { found.add("mapsProgress/" + map); continue; }
                JSONObject progress = maps.optJSONObject(map);
                JSONObject tiers = progress == null ? null : progress.optJSONObject("tierCompletionsWithCharacters");
                for (String tier : keys(tiers)) {
                    JSONArray winners = tiers.optJSONArray(tier);
                    if (winners == null) continue;
                    for (int i = 0; i < winners.length(); i++)
                        if (modValue(winners.opt(i))) { found.add("mapsProgress/" + map + "/" + tier); break; }
                }
            }
        }
        Set<String> achieved = strings(progression.optJSONArray("achievements"));
        for (String claim : strings(progression.optJSONArray("claimedAchievements")))
            if (!achieved.contains(claim)) found.add("claimedAchievements/" + claim);
        for (String key : keys(stats.optJSONObject("stats")))
            if (!key.isEmpty() && (Character.isDigit(key.charAt(0)) || key.indexOf(':') >= 0)) found.add("stats/" + key);
        for (String dictionary : new String[] { "enemyLogs", "times" })
            for (String key : keys(stats.optJSONObject(dictionary))) if (modNumber(key)) found.add(dictionary + "/" + key);
        return found;
    }

    private static boolean modNumber(String text) {
        try { return Long.parseLong(text.trim()) >= MOD_BASE; }
        catch (NumberFormatException e) { return false; }
    }

    private static boolean modValue(Object value) {
        if (value instanceof Number) return ((Number) value).longValue() >= MOD_BASE;
        return value instanceof String && modNumber((String) value);
    }

    private static List<String> keys(JSONObject object) {
        List<String> keys = new ArrayList<>();
        if (object == null) return keys;
        for (Iterator<String> it = object.keys(); it.hasNext(); ) keys.add(it.next());
        return keys;
    }

    private static Set<String> strings(JSONArray array) {
        Set<String> values = new HashSet<>();
        if (array != null) for (int i = 0; i < array.length(); i++) values.add(String.valueOf(array.opt(i)));
        return values;
    }

    private LauncherSaveCheck() {}
}
