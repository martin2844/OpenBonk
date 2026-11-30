#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using Actors.Enemies;
using Assets.Scripts._Data.MapsAndStages;
using Assets.Scripts._Data.ShopItems;
using Assets.Scripts.Saves___Serialization.Progression;
using Assets.Scripts.Saves___Serialization.Progression.Stats;
using Assets.Scripts.Saves___Serialization.SaveFiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

// Uses temporary saves only; never opens or changes an ordinary profile.
public static class OpenBonkModSaveSplitCheck
{
    private static readonly ECharacter Pikachu = (ECharacter)OpenBonkContentIds.Character("pikachu", "pikachu");
    private static readonly ECharacter Raichu = (ECharacter)OpenBonkContentIds.Character("pikachu", "raichu");
    private static readonly EMap ModMap = (EMap)OpenBonkContentIds.Map("openbonk.example.forest", "example-forest");
    private static readonly EEnemy ModEnemy = (EEnemy)OpenBonkContentIds.Enemy("distrito-nimbo", "boss");
    private static readonly ESpeedrunTime ModTime = (ESpeedrunTime)0x40000123;
    private const string ModMapId = "openbonk.example.forest:example-forest";
    private const long ModBase = 0x40000000L;

    private static void Require(bool ok, string message) { if (!ok) throw new Exception("OpenBonkModSaveSplitCheck: " + message); }

    public static void Run()
    {
        var objects = new List<Object>();
        try
        {
            CheckSplitAndMerge(objects);
            CheckMergeRules();
            CheckProfileImportKeepsModFile();
            CheckSaveManager(objects);
            Debug.Log("OpenBonkModSaveSplitCheck passed: shared files carry no mod data, live saves are restored, the mod file merges back, " +
                "failed writes keep the old files, unreadable mod files are kept aside and combined saves split on load");
        }
        finally
        {
            foreach (var item in objects) if (item != null) Object.DestroyImmediate(item);
        }
    }

    // A profile with built-in and mod entries, shaped like the game's own saves.
    private static void Fixture(List<Object> objects, out ProgressionSaveFile progression, out StatsSaveFile stats)
    {
        progression = new ProgressionSaveFile();
        foreach (EShopItem item in Enum.GetValues(typeof(EShopItem))) progression.shopItems[item] = 0; // as Init does, without its listener
        progression.silver = 321;
        progression.GetCharacterProgression(ECharacter.Fox).xp = 42;
        var character = progression.GetCharacterProgression(Pikachu);
        character.xp = 234;
        character.numRuns = 3;
        progression.achievements.Add("a_clank");
        progression.claimedAchievements.Add("a_clank");
        progression.claimedAchievements.Add("a_unlockAllClaim"); // claimed while Unlock Everything reported every quest done
        var meta = progression.menuMeta;
        meta.GetMapProgress(EMap.Forest).OnRunFinished(ECharacter.Fox, true, 0);
        meta.GetMapProgress(EMap.Forest).OnRunFinished(Pikachu, true, 0);
        meta.GetMapProgress(EMap.Desert).OnRunFinished(Raichu, true, 2); // a tier only a mod character won
        var map = ScriptableObject.CreateInstance<OpenBonkExternalMapData>();
        objects.Add(map);
        map.eMap = ModMap;
        map.externalId = ModMapId;
        meta.RememberRun(map, 1);
        meta.GetMapProgress(ModMap).OnRunFinished(Pikachu, true, 1);
        meta.GetMapProgress(ModMap).SetKills(77);
        stats = new StatsSaveFile();
        stats.Init();
        stats.stats["runs"].value = 9f;
        stats.stats["foxKills"] = new MyStat("foxKills", 5f);
        string characterKills = (int)Pikachu + "Kills";
        stats.stats[characterKills] = new MyStat(characterKills, 11f);
        stats.stats["mod:pikachu:batteryKills"] = new MyStat("mod:pikachu:batteryKills", 2f);
        stats.enemyLogs[EEnemy.Skeleton] = new EnemyLog { kills = 4 };
        stats.enemyLogs[ModEnemy] = new EnemyLog { kills = 6, currentChallengeTier = 1 };
        stats.times[ESpeedrunTime.Crypt] = 29.5f;
        stats.times[ModTime] = 12.25f;
    }

    private static void CheckSplitAndMerge(List<Object> objects)
    {
        Fixture(objects, out var progression, out var stats);
        Require(OpenBonkModSaveSplit.HasModEntries(progression, stats), "the fixture's mod entries are found");
        string liveProgression = JsonConvert.SerializeObject(progression, Formatting.Indented);
        string liveStats = JsonConvert.SerializeObject(stats, Formatting.Indented);
        var characters = progression.characterProgression;
        var claims = progression.claimedAchievements;
        var maps = progression.menuMeta.mapsProgress;
        var forestTiers = maps[EMap.Forest].tierCompletionsWithCharacters;
        var forestWinners = forestTiers[0];
        var values = stats.stats;
        var logs = stats.enemyLogs;
        var times = stats.times;
        var mod = OpenBonkModSaveSplit.Capture(progression, stats);
        Require(JsonConvert.SerializeObject(progression, Formatting.Indented) == liveProgression, "capturing leaves the live save unchanged");
        string vanillaProgression, vanillaStats;
        using (OpenBonkModSaveSplit.StripProgression(progression))
        {
            Require(!OpenBonkModSaveSplit.HasModEntries(progression, null), "stripped progression has no mod entries");
            vanillaProgression = JsonConvert.SerializeObject(progression, Formatting.Indented);
        }
        using (OpenBonkModSaveSplit.StripStats(stats))
        {
            Require(!OpenBonkModSaveSplit.HasModEntries(null, stats), "stripped stats have no mod entries");
            vanillaStats = JsonConvert.SerializeObject(stats, Formatting.Indented);
        }
        Require(JsonConvert.SerializeObject(progression, Formatting.Indented) == liveProgression &&
            JsonConvert.SerializeObject(stats, Formatting.Indented) == liveStats, "the live saves are restored exactly");
        Require(ReferenceEquals(progression.characterProgression, characters) && ReferenceEquals(progression.claimedAchievements, claims) &&
            ReferenceEquals(progression.menuMeta.mapsProgress, maps) && ReferenceEquals(maps[EMap.Forest].tierCompletionsWithCharacters, forestTiers) &&
            ReferenceEquals(forestTiers[0], forestWinners) && forestWinners.Contains(Pikachu) && ReferenceEquals(stats.stats, values) &&
            ReferenceEquals(stats.enemyLogs, logs) && ReferenceEquals(stats.times, times), "the live containers are put back");

        var p = JObject.Parse(vanillaProgression);
        var s = JObject.Parse(vanillaStats);
        RequireVanilla(p, s, "split");
        var forest = (JArray)p["menuMeta"]["mapsProgress"]["Forest"]["tierCompletionsWithCharacters"]["0"];
        var desert = (JArray)p["menuMeta"]["mapsProgress"]["Desert"]["tierCompletionsWithCharacters"]["2"];
        Require((int)p["silver"] == 321 && (int)p["characterProgression"]["Fox"]["xp"] == 42 && forest.Count == 1 &&
            (int)forest[0] == (int)ECharacter.Fox && desert.Count == 0 && p["claimedAchievements"].Values<string>().SequenceEqual(new[] { "a_clank" }),
            "built-in progression and tier keys are kept");
        Require((float)s["stats"]["foxKills"]["value"] == 5f && s["enemyLogs"]["Skeleton"] != null && s["times"]["Crypt"] != null,
            "built-in stats are kept");

        string modJson = OpenBonkModSaveSplit.Serialize(mod);
        var file = JObject.Parse(modJson);
        Require((int)file["format"] == 1 && (int)file["progression"]["characterProgression"][((int)Pikachu).ToString()]["xp"] == 234 &&
            file["progression"]["mapsProgress"][((int)ModMap).ToString()] != null &&
            (int)file["progression"]["vanillaMapCompletions"]["Desert"]["2"][0] == (int)Raichu &&
            (string)file["progression"]["lastSelectedModMap"] == ModMapId &&
            file["progression"]["claimedAchievements"].Values<string>().SequenceEqual(new[] { "a_unlockAllClaim" }) &&
            file["stats"]["stats"]["mod:pikachu:batteryKills"] != null && file["stats"]["enemyLogs"][((int)ModEnemy).ToString()] != null &&
            file["stats"]["times"][((int)ModTime).ToString()] != null, "mod file layout");

        var mergedProgression = JsonConvert.DeserializeObject<ProgressionSaveFile>(vanillaProgression);
        var mergedStats = JsonConvert.DeserializeObject<StatsSaveFile>(vanillaStats);
        OpenBonkModSaveSplit.Merge(mergedProgression, mergedStats, OpenBonkModSaveSplit.Deserialize(modJson), true);
        Require(Canonical(JsonConvert.SerializeObject(mergedProgression)) == Canonical(liveProgression), "merged progression matches the original");
        Require(Canonical(JsonConvert.SerializeObject(mergedStats)) == Canonical(liveStats), "merged stats match the original");
    }

    private static void CheckMergeRules()
    {
        var progression = new ProgressionSaveFile();
        progression.GetCharacterProgression(ECharacter.Fox).xp = 10;
        progression.GetCharacterProgression(Pikachu).xp = 20;
        var stats = new StatsSaveFile();
        var mod = new OpenBonkModSaveSplit.ModProgress();
        mod.progression.characterProgression[ECharacter.Fox] = new CharacterProgression { xp = 999 };
        mod.progression.characterProgression[Pikachu] = new CharacterProgression { xp = 500 };
        mod.progression.characterProgression[Raichu] = new CharacterProgression { xp = 7 };
        mod.progression.mapsProgress[EMap.Desert] = new MapProgress();
        mod.progression.vanillaMapCompletions[EMap.Forest] = new Dictionary<int, HashSet<ECharacter>>
        {
            [0] = new HashSet<ECharacter> { ECharacter.Calcium, Pikachu }
        };
        mod.stats.stats["foxKills"] = new MyStat("foxKills", 999f);
        mod.stats.stats["7Kills"] = new MyStat(null, 3f);
        OpenBonkModSaveSplit.Merge(progression, stats, mod, false);
        var forest = progression.menuMeta.GetMapProgress(EMap.Forest).GetTierCompletionCharacters(0);
        Require(progression.characterProgression[ECharacter.Fox].xp == 10 && progression.characterProgression[Pikachu].xp == 20 &&
            progression.characterProgression[Raichu].xp == 7, "a backup only adds missing mod entries");
        Require(forest.Contains(Pikachu) && !forest.Contains(ECharacter.Calcium) && !progression.menuMeta.mapsProgress.ContainsKey(EMap.Desert) &&
            !stats.stats.ContainsKey("foxKills") && stats.stats["7Kills"].name == "7Kills", "built-in entries in a mod file are ignored");
        OpenBonkModSaveSplit.Merge(progression, stats, mod, true);
        Require(progression.characterProgression[Pikachu].xp == 500 && progression.characterProgression[ECharacter.Fox].xp == 10,
            "the mod file replaces mod entries left in the shared files");
    }

    private static void CheckProfileImportKeepsModFile()
    {
        string root = Path.Combine(Path.GetTempPath(), "openbonk-mod-split-import-" + Guid.NewGuid().ToString("N"));
        try
        {
            string account = Path.Combine(root, "0");
            Directory.CreateDirectory(account);
            File.WriteAllText(Path.Combine(account, "progression.json"), "old progression");
            File.WriteAllText(Path.Combine(account, "stats.json"), "old stats");
            string modFile = Path.Combine(account, OpenBonkModSaveSplit.FileName);
            File.WriteAllText(modFile, "{\"format\":1}");
            string progression = SimpleEncryptor.Encrypt(JsonConvert.SerializeObject(new ProgressionSaveFile { silver = 5 }));
            string stats = SimpleEncryptor.Encrypt(JsonConvert.SerializeObject(new StatsSaveFile()));
            using (var zip = Zip("progression.json", progression, "stats.json", stats)) AndroidProfileArchive.Import(zip, root, "0");
            Require(File.Exists(modFile) && File.ReadAllText(modFile) == "{\"format\":1}", "a profile ZIP import keeps the mod file");

            // An export that carries mod progress replaces this phone's, and drops the old profile's backup.
            File.WriteAllText(modFile + ".bak", "{\"format\":1}");
            string exported = "{\"format\":1,\"progression\":{\"lastSelectedModMap\":\"pkg:map\"}}";
            using (var zip = Zip("progression.json", progression, "stats.json", stats, OpenBonkModSaveSplit.FileName, exported))
                AndroidProfileArchive.Import(zip, root, "0");
            Require(File.ReadAllText(modFile) == exported, "a profile ZIP with mod progress restores it");
            Require(!File.Exists(modFile + ".bak"), "an imported mod file does not keep the old profile's backup");

            // A damaged mod file rejects the whole ZIP and leaves the current profile alone.
            bool rejected = false;
            try
            {
                using (var zip = Zip("progression.json", progression, "stats.json", stats, OpenBonkModSaveSplit.FileName, "{not json"))
                    AndroidProfileArchive.Import(zip, root, "0");
            }
            catch (InvalidDataException) { rejected = true; }
            Require(rejected && File.ReadAllText(modFile) == exported, "a damaged mod file in a profile ZIP is rejected");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static void CheckSaveManager(List<Object> objects)
    {
        const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
        var pathField = typeof(SaveManager).GetField("defaultSavesPath", PrivateStatic);
        var idField = typeof(SaveManager).GetField("steamIdSave", PrivateStatic);
        var testField = typeof(SaveManager).GetField("TEST_SAVES", PrivateStatic);
        var modMapProperty = typeof(MenuMeta).GetProperty("LastSelectedModMap", BindingFlags.Instance | BindingFlags.NonPublic);
        string oldPath = (string)pathField.GetValue(null);
        ulong oldId = (ulong)idField.GetValue(null);
        bool oldTest = (bool)testField.GetValue(null), oldLoaded = SaveManager.loaded;
        string name = "openbonk-mod-split-check-" + Guid.NewGuid().ToString("N");
        string dir = Path.Combine(Application.persistentDataPath, name);
        const string pref = "saves_last_steamid";
        bool hadPref = PlayerPrefs.HasKey(pref);
        string oldPref = PlayerPrefs.GetString(pref, "");
        var root = new GameObject("mod save split check");
        root.SetActive(false);
        var save = root.AddComponent<SaveManager>();
        try
        {
            pathField.SetValue(null, name);
            testField.SetValue(null, false);
            idField.SetValue(null, 69UL);
            SaveManager.loaded = false;
            PlayerPrefs.DeleteKey(pref);
            string account = Path.Combine(dir, "CloudDir", "0");
            string progressPath = Path.Combine(account, "progression.json"), statsPath = Path.Combine(account, "stats.json");
            string modPath = Path.Combine(account, OpenBonkModSaveSplit.FileName);
            string reason, failPath;

            Require(save.Load(0, false, out reason, out failPath), "new profile: " + reason);
            save.SaveProgression();
            save.SaveStats();
            Require(File.Exists(progressPath) && File.Exists(statsPath) && !File.Exists(modPath), "a profile without mod entries gets no mod file");

            // A save from before the split keeps mod entries in the shared files; loading splits it.
            Fixture(objects, out var combinedProgression, out var combinedStats);
            string expectedProgression = Canonical(JsonConvert.SerializeObject(combinedProgression));
            string expectedStats = Canonical(JsonConvert.SerializeObject(combinedStats));
            File.WriteAllText(progressPath, SimpleEncryptor.Encrypt(JsonConvert.SerializeObject(combinedProgression, Formatting.Indented)));
            File.WriteAllText(statsPath, SimpleEncryptor.Encrypt(JsonConvert.SerializeObject(combinedStats, Formatting.Indented)));
            SaveManager.loaded = false;
            Require(save.Load(0, false, out reason, out failPath), "combined save: " + reason);
            Require(File.Exists(modPath), "loading a combined save writes the mod file");
            RequireVanillaFiles(progressPath, statsPath, "migrated");
            RequireState(save, expectedProgression, expectedStats, "migration keeps every entry in the running game");
            byte[] migratedMod = File.ReadAllBytes(modPath);
            byte[] sharedProgression = File.ReadAllBytes(progressPath), sharedStats = File.ReadAllBytes(statsPath);

            // A split save merges back on load and is not rewritten.
            SaveManager.loaded = false;
            Require(save.Load(0, false, out reason, out failPath), "split save: " + reason);
            RequireState(save, expectedProgression, expectedStats, "the split files merge back on load");
            Require((string)modMapProperty.GetValue(save.progression.menuMeta) == ModMapId, "the last mod map is restored");
            Require(File.ReadAllBytes(progressPath).SequenceEqual(sharedProgression) && File.ReadAllBytes(statsPath).SequenceEqual(sharedStats) &&
                File.ReadAllBytes(modPath).SequenceEqual(migratedMod), "a split save is not rewritten on load");

            // Ordinary saves keep the running game's mod entries and the files split.
            save.progression.GetCharacterProgression(Pikachu).xp = 300;
            save.SaveProgression();
            save.SaveStats();
            Require(save.progression.characterProgression.ContainsKey(Pikachu) && save.stats.stats.ContainsKey((int)Pikachu + "Kills") &&
                save.progression.menuMeta.GetMapProgress(EMap.Forest).GetTierCompletionCharacters(0).Contains(Pikachu), "saving keeps mod entries in memory");
            RequireVanillaFiles(progressPath, statsPath, "saved");
            Require(ReadMod(modPath).progression.characterProgression[Pikachu].xp == 300 && File.Exists(modPath + ".bak"),
                "the mod file follows the live save and keeps a backup");

            // When the mod file cannot be written, both previous files stay.
            Directory.CreateDirectory(modPath + ".tmp");
            save.progression.GetCharacterProgression(Pikachu).xp = 301;
            save.progression.silver = 777;
            byte[] beforeFailure = File.ReadAllBytes(progressPath);
            int notifications = 0;
            Action onSaved = () => notifications++;
            SaveManager.A_ProgressionSaved += onSaved;
            try
            {
                save.SaveProgression();
                Require(notifications == 0 && File.ReadAllBytes(progressPath).SequenceEqual(beforeFailure) &&
                    ReadMod(modPath).progression.characterProgression[Pikachu].xp == 300, "a failed mod file write keeps both previous files");
                Directory.Delete(modPath + ".tmp");
                save.SaveProgression();
                Require(notifications == 1 && ReadMod(modPath).progression.characterProgression[Pikachu].xp == 301, "the retry writes both files");
            }
            finally
            {
                SaveManager.A_ProgressionSaved -= onSaved;
            }

            // A PC save replacing the shared files gets the mod entries back.
            var pc = JsonConvert.DeserializeObject<ProgressionSaveFile>(SimpleEncryptor.Decrypt(File.ReadAllText(progressPath)));
            pc.silver = 999;
            pc.menuMeta.GetMapProgress(EMap.Forest).OnRunFinished(ECharacter.Calcium, true, 0);
            var pcFormat = new JsonSerializerSettings { Converters = { new StringEnumConverter() } }; // enum names, as the PC game writes them
            File.WriteAllText(progressPath, SimpleEncryptor.Encrypt(JsonConvert.SerializeObject(pc, Formatting.Indented, pcFormat)));
            byte[] pcFile = File.ReadAllBytes(progressPath);
            SaveManager.loaded = false;
            Require(save.Load(0, false, out reason, out failPath), "PC save: " + reason);
            var winners = save.progression.menuMeta.GetMapProgress(EMap.Forest).GetTierCompletionCharacters(0);
            Require(save.progression.silver == 999 && save.progression.characterProgression[Pikachu].xp == 301 && winners.Contains(ECharacter.Fox) &&
                winners.Contains(ECharacter.Calcium) && winners.Contains(Pikachu) && save.progression.menuMeta.mapsProgress.ContainsKey(ModMap) &&
                (string)modMapProperty.GetValue(save.progression.menuMeta) == ModMapId, "a PC save keeps its values and gains the mod entries");
            Require(File.ReadAllBytes(progressPath).SequenceEqual(pcFile), "a PC save is not rewritten on load");

            // An unreadable mod file never stops loading; its bytes stay beside it.
            File.Delete(modPath + ".bak");
            File.WriteAllText(modPath, "{not json");
            SaveManager.loaded = false;
            Require(save.Load(0, false, out reason, out failPath), "corrupt mod file: " + reason);
            var kept = Directory.GetFiles(account, OpenBonkModSaveSplit.FileName + ".corrupt-*");
            Require(save.progression.silver == 999 && !save.progression.characterProgression.ContainsKey(Pikachu),
                "the shared files load without the unreadable mod file");
            Require(kept.Length == 1 && File.ReadAllText(kept[0]) == "{not json" && !File.Exists(modPath), "the unreadable mod file is kept aside");

            // With a readable backup the mod entries come back, and the next save keeps that backup.
            File.WriteAllBytes(modPath + ".bak", migratedMod);
            File.WriteAllText(modPath, "{\"format\": 1, \"progression\": 5}");
            SaveManager.loaded = false;
            Require(save.Load(0, false, out reason, out failPath), "mod file backup: " + reason);
            Require(save.progression.silver == 999 && save.progression.characterProgression.ContainsKey(Pikachu) &&
                save.progression.characterProgression[Pikachu].xp == 234, "a readable backup restores the mod entries");
            Require(Directory.GetFiles(account, OpenBonkModSaveSplit.FileName + ".corrupt-*").Length == 2, "the second unreadable file is kept too");
            save.SaveProgression();
            Require(File.Exists(modPath) && File.ReadAllBytes(modPath + ".bak").SequenceEqual(migratedMod), "a new mod file leaves the good backup alone");
        }
        finally
        {
            save.progression?.OnDestroy();
            Object.DestroyImmediate(root);
            typeof(SaveManager).GetProperty("Instance").GetSetMethod(true).Invoke(null, new object[] { null });
            pathField.SetValue(null, oldPath);
            idField.SetValue(null, oldId);
            testField.SetValue(null, oldTest);
            SaveManager.loaded = oldLoaded;
            if (hadPref) PlayerPrefs.SetString(pref, oldPref); else PlayerPrefs.DeleteKey(pref);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private static OpenBonkModSaveSplit.ModProgress ReadMod(string path) => OpenBonkModSaveSplit.Deserialize(File.ReadAllText(path));

    private static void RequireState(SaveManager save, string progression, string stats, string message)
    {
        Require(Canonical(JsonConvert.SerializeObject(save.progression)) == progression &&
            Canonical(JsonConvert.SerializeObject(save.stats)) == stats, message);
    }

    private static void RequireVanillaFiles(string progressionPath, string statsPath, string stage)
    {
        RequireVanilla(JObject.Parse(SimpleEncryptor.Decrypt(File.ReadAllText(progressionPath))),
            JObject.Parse(SimpleEncryptor.Decrypt(File.ReadAllText(statsPath))), stage);
    }

    // The launcher's upload rules, applied to the decrypted shared files.
    private static void RequireVanilla(JObject progression, JObject stats, string stage)
    {
        var found = new List<string>();
        foreach (string key in Keys(progression["characterProgression"])) if (ModNumber(key)) found.Add("characterProgression/" + key);
        if (progression["menuMeta"] is JObject meta)
        {
            if (meta["lastSelectedModMap"] != null && meta["lastSelectedModMap"].Type != JTokenType.Null) found.Add("menuMeta/lastSelectedModMap");
            foreach (string map in Keys(meta["mapsProgress"]))
            {
                if (ModNumber(map)) { found.Add("mapsProgress/" + map); continue; }
                var tiers = meta["mapsProgress"][map]?["tierCompletionsWithCharacters"];
                foreach (string tier in Keys(tiers))
                    if (tiers[tier] is JArray winners && winners.Any(ModValue)) found.Add("mapsProgress/" + map + "/" + tier);
            }
        }
        var achieved = new HashSet<string>(Strings(progression["achievements"]));
        foreach (string claim in Strings(progression["claimedAchievements"])) if (!achieved.Contains(claim)) found.Add("claimedAchievements/" + claim);
        foreach (string key in Keys(stats["stats"])) if (key.Length > 0 && (char.IsDigit(key[0]) || key.IndexOf(':') >= 0)) found.Add("stats/" + key);
        foreach (string dictionary in new[] { "enemyLogs", "times" })
            foreach (string key in Keys(stats[dictionary])) if (ModNumber(key)) found.Add(dictionary + "/" + key);
        Require(found.Count == 0, stage + " shared files still hold mod data: " + string.Join(", ", found));
    }

    private static List<string> Keys(JToken token) =>
        token is JObject value ? value.Properties().Select(property => property.Name).ToList() : new List<string>();

    private static IEnumerable<string> Strings(JToken token) =>
        token is JArray array ? array.Select(item => (string)item).ToList() : new List<string>();

    private static bool ModNumber(string text) => long.TryParse(text.Trim(), out long value) && value >= ModBase;

    private static bool ModValue(JToken token) =>
        token.Type == JTokenType.Integer ? (long)token >= ModBase : token.Type == JTokenType.String && ModNumber((string)token);

    // Compares saves regardless of key and set order.
    private static string Canonical(string json) => Normalize(JToken.Parse(json)).ToString(Formatting.None);

    private static JToken Normalize(JToken token)
    {
        if (token is JObject value)
        {
            var sortedObject = new JObject();
            var properties = value.Properties().ToList();
            properties.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            foreach (var property in properties) sortedObject.Add(property.Name, Normalize(property.Value));
            return sortedObject;
        }
        if (token is JArray array)
        {
            var sortedArray = new JArray();
            var children = array.Select(Normalize).ToList();
            children.Sort((a, b) => string.CompareOrdinal(a.ToString(Formatting.None), b.ToString(Formatting.None)));
            foreach (var child in children) sortedArray.Add(child);
            return sortedArray;
        }
        return token.DeepClone();
    }

    private static MemoryStream Zip(params string[] pairs)
    {
        var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
            for (int i = 0; i < pairs.Length; i += 2)
                using (var writer = new StreamWriter(zip.CreateEntry(pairs[i]).Open(), new UTF8Encoding(false))) writer.Write(pairs[i + 1]);
        output.Position = 0;
        return output;
    }
}
#endif
