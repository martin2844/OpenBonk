package com.megabonk.launcher;

import java.io.ByteArrayOutputStream;
import java.nio.charset.StandardCharsets;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;

// Package and catalog metadata are testable without Android or network access.
final class LauncherMapScannerPackage {
    static byte[] bytes() throws java.io.IOException {
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();
        try (ZipOutputStream zip = new ZipOutputStream(bytes)) {
            put(zip, "manifest.json", "{\"id\":\"map-scanner\",\"name\":\"Map Scanner\",\"version\":\"1.0.0\",\"api\":1,\"enabled\":false,\"hook\":\"map_scanner\"}");
            put(zip, "main.lua", "return 1\n");
        }
        return bytes.toByteArray();
    }
    static org.json.JSONArray catalog(org.json.JSONArray remote) throws org.json.JSONException {
        org.json.JSONArray result = new org.json.JSONArray();
        result.put(new org.json.JSONObject().put("id", "map-scanner").put("name", "Map Scanner")
            .put("version", "1.0.0").put("description", "Included with this build. Enable in Manage mods, then open Pause > Map Scanner. Search Forest / Desert starting maps by targets or score."));
        for (int i = 0; i < remote.length(); i++) {
            org.json.JSONObject entry = remote.optJSONObject(i);
            if (entry != null && !"map-scanner".equals(entry.optString("id"))) result.put(entry);
        }
        return result;
    }
    private static void put(ZipOutputStream zip, String name, String value) throws java.io.IOException {
        zip.putNextEntry(new ZipEntry(name)); zip.write(value.getBytes(StandardCharsets.UTF_8)); zip.closeEntry();
    }
}
