using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Actors.Enemies;
using Assets.Scripts._Data.MapsAndStages;
using Assets.Scripts.Saves___Serialization.Progression;
using Assets.Scripts.Saves___Serialization.Progression.Stats;
using Assets.Scripts.Saves___Serialization.SaveFiles;
using Newtonsoft.Json;
using UnityEngine;

// Keeps OpenBonk-only progress out of progression.json and stats.json, which
// the original PC game reads through Steam Cloud. The running game keeps mod
// entries in its save objects as before; only the files are split, and the
// mod part goes to FileName in the same account folder. The launcher's upload
// check mirrors these rules. A mod ID is an enum value >= ModIdMinimum
// (the OpenBonkContentIds range). Mod data is:
//   progression: characterProgression and menuMeta.mapsProgress keys that are
//     mod IDs; mod IDs inside the tierCompletionsWithCharacters sets of the
//     other maps (their tier keys stay); menuMeta.lastSelectedModMap; and
//     claimedAchievements entries missing from achievements.
//   stats: stats keys that start with a digit or contain ':'; enemyLogs and
//     times keys that are mod IDs.
public static class OpenBonkModSaveSplit
{
    public const string FileName = "openbonk-mod-progress.json";
    public const int ModIdMinimum = 0x40000000;
    public const int FileFormat = 1;
    private const long FileLimit = 8L * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    // Unreadable mod files that could not be moved aside must never replace a good backup.
    private static readonly HashSet<string> unreadablePrimaries = new HashSet<string>(StringComparer.Ordinal);

    [Serializable, UnityEngine.Scripting.Preserve]
    public sealed class ModProgress
    {
        public int format = FileFormat;
        public ProgressionPart progression = new ProgressionPart();
        public StatsPart stats = new StatsPart();
        [UnityEngine.Scripting.Preserve] public ModProgress() { }
        public bool IsEmpty() => (progression == null || progression.IsEmpty()) && (stats == null || stats.IsEmpty());
    }

    [Serializable, UnityEngine.Scripting.Preserve]
    public sealed class ProgressionPart
    {
        public Dictionary<ECharacter, CharacterProgression> characterProgression = new Dictionary<ECharacter, CharacterProgression>();
        public Dictionary<EMap, MapProgress> mapsProgress = new Dictionary<EMap, MapProgress>();
        // Mod character IDs per tier of maps that are not mod maps.
        public Dictionary<EMap, Dictionary<int, HashSet<ECharacter>>> vanillaMapCompletions = new Dictionary<EMap, Dictionary<int, HashSet<ECharacter>>>();
        public string lastSelectedModMap;
        public HashSet<string> claimedAchievements = new HashSet<string>();
        [UnityEngine.Scripting.Preserve] public ProgressionPart() { }
        public bool IsEmpty() => Empty(characterProgression) && Empty(mapsProgress) && Empty(vanillaMapCompletions) &&
            lastSelectedModMap == null && (claimedAchievements == null || claimedAchievements.Count == 0);
    }

    [Serializable, UnityEngine.Scripting.Preserve]
    public sealed class StatsPart
    {
        public Dictionary<string, MyStat> stats = new Dictionary<string, MyStat>();
        public Dictionary<EEnemy, EnemyLog> enemyLogs = new Dictionary<EEnemy, EnemyLog>();
        public Dictionary<ESpeedrunTime, float> times = new Dictionary<ESpeedrunTime, float>();
        [UnityEngine.Scripting.Preserve] public StatsPart() { }
        public bool IsEmpty() => Empty(stats) && Empty(enemyLogs) && Empty(times);
    }

    public static bool IsModId(int value) => value >= ModIdMinimum;
    public static bool IsModStatKey(string key) => !string.IsNullOrEmpty(key) && (char.IsDigit(key[0]) || key.IndexOf(':') >= 0);
    private static bool IsModCharacter(ECharacter value) => IsModId((int)value);
    private static bool IsModMap(EMap value) => IsModId((int)value);
    private static bool IsModEnemy(EEnemy value) => IsModId((int)value);
    private static bool IsModTime(ESpeedrunTime value) => IsModId((int)value);

    public static bool HasModEntries(ProgressionSaveFile progression, StatsSaveFile stats)
    {
        if (progression != null)
        {
            if (AnyKey(progression.characterProgression, IsModCharacter) || HasOrphanClaims(progression)) return true;
            var meta = progression.menuMeta;
            if (meta != null)
            {
                if (meta.LastSelectedModMap != null) return true;
                if (meta.mapsProgress != null)
                    foreach (var entry in meta.mapsProgress)
                        if (IsModMap(entry.Key) || (entry.Value != null && HasModWinners(entry.Value.tierCompletionsWithCharacters))) return true;
            }
        }
        return stats != null && (AnyKey(stats.stats, IsModStatKey) || AnyKey(stats.enemyLogs, IsModEnemy) || AnyKey(stats.times, IsModTime));
    }

    // Copies the mod entries of both live save objects; the objects are not changed.
    public static ModProgress Capture(ProgressionSaveFile progression, StatsSaveFile stats)
    {
        var mod = new ModProgress();
        if (progression != null)
        {
            var part = mod.progression;
            CopyMod(progression.characterProgression, IsModCharacter, part.characterProgression);
            if (progression.claimedAchievements != null)
                foreach (string name in progression.claimedAchievements)
                    if (IsOrphanClaim(progression, name)) part.claimedAchievements.Add(name);
            var meta = progression.menuMeta;
            if (meta != null)
            {
                part.lastSelectedModMap = meta.LastSelectedModMap;
                if (meta.mapsProgress != null)
                    foreach (var entry in meta.mapsProgress)
                    {
                        if (entry.Value == null) continue;
                        if (IsModMap(entry.Key)) { part.mapsProgress[entry.Key] = entry.Value; continue; }
                        var tiers = entry.Value.tierCompletionsWithCharacters;
                        if (tiers == null) continue;
                        foreach (var tier in tiers)
                        {
                            if (tier.Value == null) continue;
                            HashSet<ECharacter> winners = null;
                            foreach (var character in tier.Value)
                                if (IsModCharacter(character)) (winners ??= new HashSet<ECharacter>()).Add(character);
                            if (winners == null) continue;
                            if (!part.vanillaMapCompletions.TryGetValue(entry.Key, out var mapTiers))
                                part.vanillaMapCompletions.Add(entry.Key, mapTiers = new Dictionary<int, HashSet<ECharacter>>());
                            mapTiers[tier.Key] = winners;
                        }
                    }
            }
        }
        if (stats != null)
        {
            CopyMod(stats.stats, IsModStatKey, mod.stats.stats);
            CopyMod(stats.enemyLogs, IsModEnemy, mod.stats.enemyLogs);
            CopyMod(stats.times, IsModTime, mod.stats.times);
        }
        return mod;
    }

    // Swaps every container that holds mod entries for a vanilla-only copy until the
    // returned scope is disposed; the original containers are then put back unchanged.
    public static IDisposable StripProgression(ProgressionSaveFile progression)
    {
        var scope = new SwapScope();
        if (progression == null) return scope;
        try
        {
            var characters = progression.characterProgression;
            if (AnyKey(characters, IsModCharacter))
            {
                progression.characterProgression = Filter(characters, IsModCharacter, false);
                scope.Add(() => progression.characterProgression = characters);
            }
            var claimed = progression.claimedAchievements;
            if (claimed != null && HasOrphanClaims(progression))
            {
                var kept = new HashSet<string>(claimed.Comparer);
                foreach (string name in claimed) if (!IsOrphanClaim(progression, name)) kept.Add(name);
                progression.claimedAchievements = kept;
                scope.Add(() => progression.claimedAchievements = claimed);
            }
            var meta = progression.menuMeta;
            if (meta != null)
            {
                string modMap = meta.LastSelectedModMap;
                if (modMap != null)
                {
                    meta.LastSelectedModMap = null;
                    scope.Add(() => meta.LastSelectedModMap = modMap);
                }
                var maps = meta.mapsProgress;
                if (maps != null)
                {
                    if (AnyKey(maps, IsModMap))
                    {
                        meta.mapsProgress = Filter(maps, IsModMap, false);
                        scope.Add(() => meta.mapsProgress = maps);
                    }
                    foreach (var entry in maps)
                    {
                        var progress = entry.Value;
                        if (IsModMap(entry.Key) || progress == null) continue;
                        var tiers = progress.tierCompletionsWithCharacters;
                        if (!HasModWinners(tiers)) continue;
                        progress.tierCompletionsWithCharacters = WithoutModWinners(tiers);
                        scope.Add(() => progress.tierCompletionsWithCharacters = tiers);
                    }
                }
            }
            return scope;
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    public static IDisposable StripStats(StatsSaveFile stats)
    {
        var scope = new SwapScope();
        if (stats == null) return scope;
        try
        {
            var values = stats.stats;
            if (AnyKey(values, IsModStatKey))
            {
                stats.stats = Filter(values, IsModStatKey, false);
                scope.Add(() => stats.stats = values);
            }
            var logs = stats.enemyLogs;
            if (AnyKey(logs, IsModEnemy))
            {
                stats.enemyLogs = Filter(logs, IsModEnemy, false);
                scope.Add(() => stats.enemyLogs = logs);
            }
            var times = stats.times;
            if (AnyKey(times, IsModTime))
            {
                stats.times = Filter(times, IsModTime, false);
                scope.Add(() => stats.times = times);
            }
            return scope;
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    // Adds mod entries back into loaded save objects. With newer = true (the mod file
    // itself) they replace the same keys left in the shared files; a backup only fills
    // in missing entries. Entries the rules do not classify as mod data are ignored.
    public static void Merge(ProgressionSaveFile progression, StatsSaveFile stats, ModProgress mod, bool newer)
    {
        if (mod == null) return;
        var part = mod.progression;
        if (progression != null && part != null)
        {
            if (part.characterProgression != null)
                foreach (var entry in part.characterProgression)
                    if (IsModCharacter(entry.Key) && entry.Value != null)
                        Put(progression.characterProgression ??= new Dictionary<ECharacter, CharacterProgression>(), entry.Key, entry.Value, newer);
            if (part.claimedAchievements != null)
                foreach (string name in part.claimedAchievements)
                    if (name != null) (progression.claimedAchievements ??= new HashSet<string>()).Add(name);
            var meta = progression.menuMeta ??= new MenuMeta();
            if (newer || meta.LastSelectedModMap == null) meta.LastSelectedModMap = part.lastSelectedModMap;
            if (part.mapsProgress != null)
                foreach (var entry in part.mapsProgress)
                    if (IsModMap(entry.Key) && entry.Value != null)
                        Put(meta.mapsProgress ??= new Dictionary<EMap, MapProgress>(), entry.Key, entry.Value, newer);
            if (part.vanillaMapCompletions != null)
                foreach (var map in part.vanillaMapCompletions)
                {
                    if (IsModMap(map.Key) || map.Value == null) continue;
                    foreach (var tier in map.Value)
                    {
                        if (tier.Value == null) continue;
                        foreach (var character in tier.Value)
                        {
                            if (!IsModCharacter(character)) continue;
                            var progress = meta.GetMapProgress(map.Key);
                            var tiers = progress.tierCompletionsWithCharacters ??= new Dictionary<int, HashSet<ECharacter>>();
                            if (!tiers.TryGetValue(tier.Key, out var winners) || winners == null) tiers[tier.Key] = winners = new HashSet<ECharacter>();
                            winners.Add(character);
                        }
                    }
                }
        }
        var statsPart = mod.stats;
        if (stats != null && statsPart != null)
        {
            if (statsPart.stats != null)
                foreach (var entry in statsPart.stats)
                    if (IsModStatKey(entry.Key) && entry.Value != null)
                    {
                        if (string.IsNullOrEmpty(entry.Value.name)) entry.Value.name = entry.Key;
                        Put(stats.stats ??= new Dictionary<string, MyStat>(), entry.Key, entry.Value, newer);
                    }
            if (statsPart.enemyLogs != null)
                foreach (var entry in statsPart.enemyLogs)
                    if (IsModEnemy(entry.Key) && entry.Value != null)
                        Put(stats.enemyLogs ??= new Dictionary<EEnemy, EnemyLog>(), entry.Key, entry.Value, newer);
            if (statsPart.times != null)
                foreach (var entry in statsPart.times)
                    if (IsModTime(entry.Key))
                        Put(stats.times ??= new Dictionary<ESpeedrunTime, float>(), entry.Key, entry.Value, newer);
        }
    }

    public static string Serialize(ModProgress mod) => JsonConvert.SerializeObject(mod, Formatting.Indented);

    public static ModProgress Deserialize(string json) =>
        JsonConvert.DeserializeObject<ModProgress>(json) ?? throw new InvalidDataException("Mod progress file is empty or null");

    // Writes the mod part of both live save objects before a shared file is saved.
    // Returns false only when mod entries exist and could not be written; the caller
    // then keeps its previous shared file so no entry can be lost.
    public static bool SaveModProgress(string path, ProgressionSaveFile progression, StatsSaveFile stats)
    {
        bool hasEntries = true;
        try
        {
            var mod = Capture(progression, stats);
            if (progression == null || stats == null) KeepMissingPart(path, mod, progression == null, stats == null);
            hasEntries = !mod.IsEmpty();
            // Profiles that never used mods get no file; an existing one is kept current.
            if (!hasEntries && !File.Exists(path) && !File.Exists(path + ".bak")) return true;
            byte[] bytes = Utf8.GetBytes(Serialize(mod));
            if (SameContent(path, bytes)) return true;
            string temp = path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(path))
            {
                if (!unreadablePrimaries.Contains(path)) TryRotateBackup(path);
                File.Replace(temp, path, null);
            }
            else File.Move(temp, path);
            unreadablePrimaries.Remove(path);
            return true;
        }
        catch (Exception e)
        {
            if (!hasEntries)
            {
                Debug.LogWarning($"Could not update {Path.GetFileName(path)}: {e.Message}");
                return true;
            }
            Debug.LogError($"Failed to save {path}: {e}");
            return false;
        }
    }

    // Merges the mod file into freshly loaded save objects. Returns true when the
    // loaded shared files still held mod entries (a save from before the split), so
    // the caller should save once. A missing or unreadable mod file never fails the
    // load: unreadable files are moved aside under a ".corrupt-" name and the backup
    // is tried. Never throws.
    public static bool MergeAfterLoad(string path, ProgressionSaveFile progression, StatsSaveFile stats)
    {
        bool combined = false;
        try { combined = HasModEntries(progression, stats); }
        catch (Exception e) { Debug.LogWarning("Could not check saves for mod entries: " + e.Message); }
        try
        {
            var mod = Read(path, out bool fromBackup);
            if (mod != null) Merge(progression, stats, mod, !fromBackup);
        }
        catch (Exception e) { Debug.LogWarning($"Could not merge {FileName}: {e.Message}"); }
        return combined;
    }

    private static ModProgress Read(string path, out bool fromBackup)
    {
        fromBackup = false;
        if (TryRead(path, out var mod, out bool present)) return mod;
        if (present) SetAside(path, true);
        string backup = path + ".bak";
        if (TryRead(backup, out mod, out bool backupPresent))
        {
            Debug.LogWarning($"OpenBonk mod progress was restored from {Path.GetFileName(backup)}");
            fromBackup = true;
            return mod;
        }
        if (backupPresent) SetAside(backup, false);
        return null;
    }

    private static bool TryRead(string path, out ModProgress mod, out bool present)
    {
        mod = null;
        present = File.Exists(path);
        if (!present) return false;
        try
        {
            if (new FileInfo(path).Length > FileLimit) throw new InvalidDataException("file is too large");
            mod = Deserialize(Utf8.GetString(File.ReadAllBytes(path)));
            if (mod.format > FileFormat) Debug.LogWarning($"{Path.GetFileName(path)} comes from a newer OpenBonk; fields it added are ignored");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"OpenBonk mod progress {Path.GetFileName(path)} could not be read: {e.Message}");
            mod = null;
            return false;
        }
    }

    // Keeps the unreadable bytes next to the file under a new name.
    private static void SetAside(string path, bool primary)
    {
        string kept = path + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture) +
            "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        try
        {
            File.Move(path, kept);
            Debug.LogWarning($"Kept the unreadable file as {Path.GetFileName(kept)}");
            return;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Could not move {Path.GetFileName(path)} aside: {e.Message}");
        }
        if (primary) unreadablePrimaries.Add(path);
        try { File.Copy(path, kept); }
        catch (Exception e)
        {
            Debug.LogWarning($"Could not keep a copy of {Path.GetFileName(path)}: {e.Message}");
        }
    }

    // A save without one of the two objects in memory keeps that side's entries from the current file.
    private static void KeepMissingPart(string path, ModProgress mod, bool progression, bool stats)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > FileLimit) return;
            var current = Deserialize(Utf8.GetString(File.ReadAllBytes(path)));
            if (progression && current.progression != null) mod.progression = current.progression;
            if (stats && current.stats != null) mod.stats = current.stats;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Could not read {Path.GetFileName(path)} to keep its entries: {e.Message}");
        }
    }

    private static bool SameContent(string path, byte[] bytes)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length != bytes.Length) return false;
            byte[] current = File.ReadAllBytes(path);
            if (current.Length != bytes.Length) return false;
            for (int i = 0; i < bytes.Length; i++) if (current[i] != bytes[i]) return false;
            return true;
        }
        catch (Exception) { return false; }
    }

    private static void TryRotateBackup(string path)
    {
        string backup = path + ".bak";
        string temp = backup + ".tmp";
        try
        {
            using (var source = File.OpenRead(path))
            using (var copy = new FileStream(temp, FileMode.Create, FileAccess.Write))
            {
                source.CopyTo(copy);
                copy.Flush(true);
            }
            if (File.Exists(backup)) File.Replace(temp, backup, null);
            else File.Move(temp, backup);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            // The previous backup is still available if rotation failed.
            Debug.LogWarning($"Could not rotate backup for {Path.GetFileName(path)}: {e.GetType().Name}");
        }
    }

    private static bool IsOrphanClaim(ProgressionSaveFile progression, string name) =>
        progression.achievements == null || !progression.achievements.Contains(name);

    private static bool HasOrphanClaims(ProgressionSaveFile progression)
    {
        if (progression.claimedAchievements == null) return false;
        foreach (string name in progression.claimedAchievements) if (IsOrphanClaim(progression, name)) return true;
        return false;
    }

    private static bool HasModWinners(Dictionary<int, HashSet<ECharacter>> tiers)
    {
        if (tiers == null) return false;
        foreach (var winners in tiers.Values) if (winners != null && AnyItem(winners, IsModCharacter)) return true;
        return false;
    }

    private static Dictionary<int, HashSet<ECharacter>> WithoutModWinners(Dictionary<int, HashSet<ECharacter>> tiers)
    {
        var result = new Dictionary<int, HashSet<ECharacter>>(tiers.Comparer);
        foreach (var tier in tiers)
        {
            var winners = tier.Value;
            if (winners != null && AnyItem(winners, IsModCharacter))
            {
                var kept = new HashSet<ECharacter>(winners.Comparer);
                foreach (var character in winners) if (!IsModCharacter(character)) kept.Add(character);
                winners = kept;
            }
            result.Add(tier.Key, winners);
        }
        return result;
    }

    private static bool Empty<TKey, TValue>(Dictionary<TKey, TValue> source) => source == null || source.Count == 0;

    private static bool AnyKey<TKey, TValue>(Dictionary<TKey, TValue> source, Func<TKey, bool> isMod)
    {
        if (source == null) return false;
        foreach (var key in source.Keys) if (isMod(key)) return true;
        return false;
    }

    private static bool AnyItem<T>(HashSet<T> source, Func<T, bool> isMod)
    {
        foreach (var item in source) if (isMod(item)) return true;
        return false;
    }

    private static Dictionary<TKey, TValue> Filter<TKey, TValue>(Dictionary<TKey, TValue> source, Func<TKey, bool> isMod, bool mod)
    {
        var result = new Dictionary<TKey, TValue>(source.Comparer);
        foreach (var entry in source) if (isMod(entry.Key) == mod) result.Add(entry.Key, entry.Value);
        return result;
    }

    private static void CopyMod<TKey, TValue>(Dictionary<TKey, TValue> source, Func<TKey, bool> isMod, Dictionary<TKey, TValue> target)
    {
        if (source == null) return;
        foreach (var entry in source) if (isMod(entry.Key)) target[entry.Key] = entry.Value;
    }

    private static void Put<TKey, TValue>(Dictionary<TKey, TValue> target, TKey key, TValue value, bool replace)
    {
        if (replace || !target.ContainsKey(key)) target[key] = value;
    }

    private sealed class SwapScope : IDisposable
    {
        private List<Action> restore;
        public void Add(Action action) => (restore ??= new List<Action>()).Add(action);
        public void Dispose()
        {
            if (restore == null) return;
            for (int i = restore.Count - 1; i >= 0; i--) restore[i]();
            restore = null;
        }
    }
}
