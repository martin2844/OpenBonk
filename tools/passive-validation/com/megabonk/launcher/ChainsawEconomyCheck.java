package com.megabonk.launcher;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.nio.file.*;
import java.util.*;
import java.util.function.Consumer;
import java.util.zip.*;
import org.json.*;

/** The chainsaw weapon settings and economy passive accept only valid values. */
public class ChainsawEconomyCheck {
 static void rewrite(Path source, Path dest, Consumer<JSONObject> edit) throws Exception {
  try (ZipFile in = new ZipFile(source.toFile()); ZipOutputStream out = new ZipOutputStream(Files.newOutputStream(dest))) {
   Enumeration<? extends ZipEntry> entries = in.entries();
   while (entries.hasMoreElements()) {
    ZipEntry entry = entries.nextElement(); if (entry.isDirectory()) continue;
    byte[] data; try (InputStream stream = in.getInputStream(entry)) { data = PassiveCheck.bytes(stream); }
    if (entry.getName().equals("manifest.json")) {
     JSONObject manifest = new JSONObject(new String(data, StandardCharsets.UTF_8));
     edit.accept(manifest);
     data = manifest.toString().getBytes(StandardCharsets.UTF_8);
    }
    out.putNextEntry(new ZipEntry(entry.getName())); out.write(data); out.closeEntry();
   }
  }
 }
 static Consumer<JSONObject> weapon(Object... pairs) {
  return manifest -> { JSONObject weapon = manifest.getJSONObject("weapon"); for (int i = 0; i < pairs.length; i += 2) weapon.put((String) pairs[i], pairs[i + 1]); };
 }
 static Consumer<JSONObject> passive(Object economy, boolean perLevel) {
  return manifest -> {
   JSONObject passive = new JSONObject().put("name", "No Inflation").put("description", "Price rules");
   if (economy != null) passive.put("economy", economy);
   if (perLevel) passive.put("perLevel", new JSONArray().put(new JSONObject().put("stat", "Luck").put("amount", .01)));
   manifest.put("passive", passive);
  };
 }
 static JSONObject economy(Object reduction, Object cards) {
  JSONObject economy = new JSONObject().put("priceIncreaseReduction", reduction);
  if (cards != null) economy.put("ignoreCreditCardPrices", cards);
  return economy;
 }
 public static void main(String[] args) throws Exception {
  Path source = Paths.get(args[0]), temp = Files.createTempDirectory("chainsaw-economy-");
  Path root = Files.createDirectory(temp.resolve("Mods")), zip = temp.resolve("mod.zip");
  RecoveryCheck.Prefs prefs = new RecoveryCheck.Prefs();
  PassiveCheck.install(source, root, prefs); prefs.state.put("pikachu", true);
  Map<String, String> before = PassiveCheck.hashes(root.resolve("pikachu"));
  Object[][] chainsaw = { {"effect", "chainsaw"}, {"lightningColor", JSONObject.NULL}, {"chargeSeconds", 0}, {"dischargeOnAim", false} };
  List<Consumer<JSONObject>> invalid = Arrays.asList(
   weapon("effect", "chainsaw", "lightningColor", "#3DC9FF"),
   weapon("swingColor", "#C8141E"),
   weapon("bloodmarkStacks", 1),
   weapon("effect", "fireball", "soundClip", JSONObject.NULL, "lightningColor", JSONObject.NULL, "bloodmarkDuration", 4),
   weapon("effect", "chainsaw", "lightningColor", JSONObject.NULL, "swingColor", "red"),
   weapon("effect", "chainsaw", "lightningColor", JSONObject.NULL, "bloodmarkStacks", 11),
   weapon("effect", "chainsaw", "lightningColor", JSONObject.NULL, "bloodmarkStacks", 1.5),
   weapon("effect", "chainsaw", "lightningColor", JSONObject.NULL, "bloodmarkStacks", "1"),
   weapon("effect", "chainsaw", "lightningColor", JSONObject.NULL, "bloodmarkDuration", .1),
   weapon("effect", "saw"),
   passive(null, false),
   passive("cheap", false),
   passive(economy(.95, true), false),
   passive(economy(-.1, true), false),
   passive(economy("0.2", true), false),
   passive(economy(.2, "yes"), false),
   passive(new JSONObject(), false));
  for (Consumer<JSONObject> edit : invalid) {
   rewrite(source, zip, edit); boolean rejected = false;
   try { PassiveCheck.install(zip, root, prefs); } catch (IOException expected) { rejected = true; }
   if (!rejected || !before.equals(PassiveCheck.hashes(root.resolve("pikachu"))) || !prefs.getBoolean("pikachu", false))
    throw new AssertionError("invalid update accepted or existing state changed: case " + invalid.indexOf(edit));
  }
  List<Consumer<JSONObject>> valid = Arrays.asList(
   weapon("effect", "chainsaw", "lightningColor", JSONObject.NULL, "swingColor", "#C8141E", "bloodmarkStacks", 1, "bloodmarkDuration", 4),
   weapon("effect", "chainsaw", "lightningColor", JSONObject.NULL),
   passive(economy(.2, true), false),
   passive(economy(0, false), true),
   passive(economy(.9, null), false));
  for (Consumer<JSONObject> edit : valid) { rewrite(source, zip, edit); PassiveCheck.install(zip, root, prefs); }
  System.out.println("PASS: " + invalid.size() + " invalid chainsaw and economy updates rejected without changes; " + valid.size() + " valid ones import");
 }
}
