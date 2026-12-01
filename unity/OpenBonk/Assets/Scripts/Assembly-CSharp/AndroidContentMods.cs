#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Assets.Scripts._Data.MapsAndStages;
using Assets.Scripts.Game.Combat;
using Assets.Scripts.Inventory__Items__Pickups.Stats;
using Assets.Scripts.Inventory__Items__Pickups.AbilitiesPassive;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Menu.Shop;
using Newtonsoft.Json;
using UnityEngine;

// API 3 supports a character/weapon pair, weapon, item, or experimental Forest-based map per package.
// Only launcher-installed, explicitly enabled packages are considered.
internal static class AndroidContentMods
{
    [Serializable, UnityEngine.Scripting.Preserve] private sealed class Manifest { public int api; public string kind, id; public FileSpec[] files; public CharacterSpec character; public WeaponSpec weapon; public PassiveSpec passive; public ItemSpec item; public MapSpec map; }
    [Serializable, UnityEngine.Scripting.Preserve] private sealed class FileSpec { public string path, sha256; public long size; }
    [Serializable, UnityEngine.Scripting.Preserve] private sealed class CharacterSpec { public string id, name, description, bundle, model, walk, idle, run, jump, surf, surfboard, portrait; public float scale; public HatSpec hat; public OpenBonkCharacterBaseConfig.StatSpec[] baseStats; public OpenBonkCharacterBaseConfig.ColliderSpec collider; }
    [Serializable, UnityEngine.Scripting.Preserve] private sealed class HatSpec { public string bone; public float offsetX, offsetY, offsetZ, scale; }
    [Serializable, UnityEngine.Scripting.Preserve] private sealed class WeaponSpec { public string id, name, description, effect, icon, lightningColor, soundClip, swingColor; public float damage, cooldown, range, chainRange, chainProc, chargeSeconds, dischargeRadius, dischargeDamage, bloodmarkDuration; public int bounces, bloodmarkStacks; public bool dischargeOnAim; }
    [Serializable, UnityEngine.Scripting.Preserve] private sealed class PassiveSpec { public string name, description; public PerLevelSpec[] perLevel; public EconomySpec economy; }
    [Serializable, UnityEngine.Scripting.Preserve] private sealed class EconomySpec { public float priceIncreaseReduction; public bool ignoreCreditCardPrices; }
    [Serializable, UnityEngine.Scripting.Preserve] private sealed class PerLevelSpec { public string stat; public float amount; }
    [Serializable, UnityEngine.Scripting.Preserve] private sealed class ItemSpec { public string id, name, description, icon, rarity; public bool inPool; public int maxAmount, maxAmountPerRun; public ItemBonusSpec[] bonuses; public string[] hooks; }
    [Serializable, UnityEngine.Scripting.Preserve] private sealed class ItemBonusSpec { public string stat, mode; public float amount; }
    [Serializable, UnityEngine.Scripting.Preserve] private sealed class MapSpec
    {
        public string id, name, description, icon, groundTexture, wallTexture, bundle, @base;
        public string[] hooks;
        public MapObjectSpec[] objects;
        public StageEnvironmentSpec[] stageEnvironments;
        public OpenBonkMapEncounterBuild.EnemySpec[] enemies;
        public OpenBonkMapEncounterBuild.StageSpec[] encounters;
        public int tileGridSize;
        public float volatility, slopeStrength, flatMapBias, stageDuration, noiseScale, heightMultiplier, mapScale;
        public float[] stageDurations;
    }
    [Serializable, UnityEngine.Scripting.Preserve] private sealed class MapObjectSpec { public string prefab; public int amount; public int[] stages; public float scaleMin, scaleMax, checkRadius, maxSlopeAngle, upOffset; }
    [Serializable, UnityEngine.Scripting.Preserve] private sealed class StageEnvironmentSpec
    {
        public int stage;
        public string groundTexture, wallTexture;
        public string architectureMaterial, skyMaterial;
        public bool replaceDecorations;
        public string potVisual, silverPotVisual, arenaLandmark, potBreakFx, moaiVisual, balanceVisual;
        public OpenBonkRoofLayout.Profile rooftops;
        public OpenBonkStreetLayout.Spec streetscape;
    }
    private static readonly List<AssetBundle> Bundles = new List<AssetBundle>();
    private static readonly List<OpenBonkProceduralMapBuild> Maps = new List<OpenBonkProceduralMapBuild>();
    private static readonly List<OpenBonkMeshMapBuild> MeshMaps = new List<OpenBonkMeshMapBuild>();
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    private sealed class DismissDialog : AndroidJavaProxy
    {
        internal DismissDialog() : base("android.content.DialogInterface$OnClickListener") { }
        public void onClick(AndroidJavaObject dialog, int which) { dialog.Call("dismiss"); }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install() { DataManager.A_DataLoaded -= Load; DataManager.A_DataLoaded += Load; }
    private static void Load()
    {
        DataManager.A_DataLoaded -= Load;
        string root = Path.Combine(Application.persistentDataPath, "Mods");
        if (!Directory.Exists(root)) return;
        string[] folders = Directory.GetDirectories(root); Array.Sort(folders, StringComparer.Ordinal);
        using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
        using var prefs = activity.Call<AndroidJavaObject>("getSharedPreferences", "megabonk_mod_state", 0);
        var failed = new List<string>();
        for (int i = 0; i < folders.Length; i++)
        {
            string id = Path.GetFileName(folders[i]);
            if (!prefs.Call<bool>("getBoolean", id, false)) continue;
            try { LoadPackage(folders[i], id); }
            catch (Exception e) { Debug.LogWarning($"Content mod skipped: {id}: {e.Message}"); failed.Add(id); }
        }
        if (failed.Count != 0) ShowLoadFailure(activity, failed);
    }
    private static void ShowLoadFailure(AndroidJavaObject activity, List<string> failed)
    {
        string names = string.Join(", ", failed);
        try
        {
            using var locale = new AndroidJavaClass("java.util.Locale");
            using var currentLocale = locale.CallStatic<AndroidJavaObject>("getDefault");
            bool spanish = currentLocale.Call<string>("getLanguage") == "es";
            string title = spanish ? "No se pudieron cargar algunos mods" : "Some mods could not be loaded";
            string message = spanish
                ? $"Mods: {names}\n\nVolvé al launcher para desactivarlos o restaurar una versión anterior en Gestionar mods."
                : $"Mods: {names}\n\nReturn to the launcher to disable them or restore a previous version in Manage mods.";
            activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
            {
                try
                {
                    using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var currentActivity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                    using var builder = new AndroidJavaObject("android.app.AlertDialog$Builder", currentActivity);
                    builder.Call<AndroidJavaObject>("setTitle", title).Call<AndroidJavaObject>("setMessage", message).Call<AndroidJavaObject>("setPositiveButton", "OK", new DismissDialog()).Call<AndroidJavaObject>("show");
                }
                catch (Exception e) { Debug.LogWarning($"Could not show mod loading error: {e.Message}"); }
            }));
        }
        catch (Exception e) { Debug.LogWarning($"Could not schedule mod loading error: {e.Message}"); }
    }
    private static void ValidateStreetscapeJson(Newtonsoft.Json.Linq.JObject manifest)
    {
        // Preserve the launcher's strict numeric/type contract even for folders
        // restored outside its ZIP importer. Json.NET otherwise coerces strings.
        if (manifest["map"] is not Newtonsoft.Json.Linq.JObject map ||
            map["stageEnvironments"] is not Newtonsoft.Json.Linq.JArray environments) return;
        foreach (var entry in environments)
        {
            if (entry is not Newtonsoft.Json.Linq.JObject environment || environment.Property("streetscape") == null) continue;
            if ((int?)manifest["api"] != 4 || environment["replaceDecorations"]?.Type != Newtonsoft.Json.Linq.JTokenType.Boolean ||
                (bool)environment["replaceDecorations"] != true ||
                environment["streetscape"] is not Newtonsoft.Json.Linq.JObject street ||
                !StreetNumber(street["tileWidth"], 20, 40, true) || !StreetNumber(street["stepHeight"], 2, 12, true) ||
                (double)street["stepHeight"] > (double)street["tileWidth"] * .4 ||
                !StreetNumber(street["coverage"], 0, 1, false) ||
                street["frontages"] is not Newtonsoft.Json.Linq.JArray frontages || frontages.Count < 1 || frontages.Count > 8 ||
                environment.Property("rooftops") != null)
                throw new InvalidDataException("invalid streetscape profile");
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var name in frontages)
                if (name.Type != Newtonsoft.Json.Linq.JTokenType.String || string.IsNullOrWhiteSpace((string)name) ||
                    ((string)name).Length > 120 || ((string)name).IndexOf('\0') >= 0 || !names.Add((string)name))
                    throw new InvalidDataException("invalid street frontage");
        }
    }
    private static void ValidateMapScheduleJson(Newtonsoft.Json.Linq.JObject manifest)
    {
        if (manifest["map"] is not Newtonsoft.Json.Linq.JObject map || map.Property("stageDurations") == null) return;
        if ((string)map["base"] != "Forest" || map["stageDurations"] is not Newtonsoft.Json.Linq.JArray durations || durations.Count != 3)
            throw new InvalidDataException("invalid per-stage durations");
        foreach (var duration in durations)
            if (!StreetNumber(duration, 60, 1800, false)) throw new InvalidDataException("invalid per-stage duration");
    }
    private static bool StreetNumber(Newtonsoft.Json.Linq.JToken value, double min, double max, bool integer)
    {
        if (value == null || (value.Type != Newtonsoft.Json.Linq.JTokenType.Integer && value.Type != Newtonsoft.Json.Linq.JTokenType.Float)) return false;
        double number = (double)value;
        return !double.IsNaN(number) && !double.IsInfinity(number) && number >= min && number <= max && (!integer || number == Math.Floor(number));
    }
    private static void LoadPackage(string folder, string id)
    {
        string manifestPath = Path.Combine(folder, "manifest.json");
        if (!File.Exists(manifestPath) || new FileInfo(manifestPath).Length > 65536) return;
        // JsonUtility creates empty instances for omitted nested classes; API 3
        // uses absence to distinguish item-only and character packages.
        var json = Newtonsoft.Json.Linq.JObject.Parse(Utf8.GetString(File.ReadAllBytes(manifestPath)));
        ValidateStreetscapeJson(json);
        ValidateMapScheduleJson(json);
        var manifest = json.ToObject<Manifest>();
        // Other API versions are handled by AndroidLuaMods.
        if (manifest == null || (manifest.api != 3 && manifest.api != 4) || manifest.kind != "content") return;
        if (manifest.api == 4 && manifest.map == null) throw new InvalidDataException("API 4 requires a map package");
        if (manifest.id != id || manifest.files == null || manifest.files.Length < 2 || manifest.files.Length > 64) throw new InvalidDataException("invalid manifest");
        if (manifest.map != null)
        {
            if (manifest.item != null || manifest.character != null || manifest.weapon != null || manifest.passive != null) throw new InvalidDataException("mixed content definitions are not supported");
            LoadMap(folder, id, manifest); return;
        }
        if (manifest.item != null)
        {
            if (manifest.character != null || manifest.weapon != null || manifest.passive != null) throw new InvalidDataException("mixed content definitions are not supported");
            LoadItem(folder, id, manifest); return;
        }
        if (manifest.character == null && manifest.weapon != null && manifest.passive == null)
        {
            LoadWeapon(folder, id, manifest); return;
        }
        if (manifest.character == null || manifest.weapon == null || manifest.files.Length < 3) throw new InvalidDataException("invalid character manifest");
        var c = manifest.character; var w = manifest.weapon;
        if ((!string.IsNullOrEmpty(w.icon) && !Text(w.icon, 120)) || (!string.IsNullOrEmpty(w.soundClip) && (!Text(w.soundClip, 120) || (w.effect != "lightning" && w.effect != "chainsaw")))) throw new InvalidDataException("invalid weapon appearance");
        OpenBonkContentIds.Character(id, c.id); OpenBonkContentIds.Weapon(id, w.id);
        if (!Text(c.name, 80) || !Text(c.description, 500) || !Text(w.name, 80) || !Text(w.description, 500) || !Text(c.model, 120) || !Text(c.walk, 120) || !KnownEffect(w.effect) ||
            !Finite(c.scale, .01f, 10f) || !Finite(w.damage, 0f, 10000f) || !Finite(w.cooldown, .05f, 100f) || !Finite(w.range, .1f, 100f) || !Finite(w.chainRange, 0f, 100f) || !Finite(w.chainProc, 0f, 1f) || w.bounces < 0 || w.bounces > 16)
            throw new InvalidDataException("invalid content definition");
        if ((!string.IsNullOrEmpty(c.idle) && !Text(c.idle, 120)) || (!string.IsNullOrEmpty(c.run) && !Text(c.run, 120)) || (!string.IsNullOrEmpty(c.jump) && !Text(c.jump, 120)) || (!string.IsNullOrEmpty(c.surf) && !Text(c.surf, 120)) || (!string.IsNullOrEmpty(c.surfboard) && !Text(c.surfboard, 120))) throw new InvalidDataException("invalid movement definition");
        if (c.hat != null && (!Text(c.hat.bone, 120) || !Finite(c.hat.offsetX, -20f, 20f) || !Finite(c.hat.offsetY, -20f, 20f) || !Finite(c.hat.offsetZ, -20f, 20f) || !Finite(c.hat.scale, .01f, 10f))) throw new InvalidDataException("invalid hat anchor");
        var characterBase = OpenBonkCharacterBaseConfig.Validate(c.baseStats, c.collider);
        EStat[] passiveStats = null; float[] passiveValues = null;
        if (manifest.passive != null)
        {
            var p = manifest.passive;
            // Per-level bonuses are optional when the passive sets price rules.
            if (!Text(p.name, 80) || !Text(p.description, 500) || (p.perLevel == null && p.economy == null) || (p.perLevel != null && (p.perLevel.Length == 0 || p.perLevel.Length > 16)) ||
                (p.economy != null && !Finite(p.economy.priceIncreaseReduction, 0f, .9f))) throw new InvalidDataException("invalid passive definition");
            int bonusCount = p.perLevel == null ? 0 : p.perLevel.Length;
            passiveStats = new EStat[bonusCount]; passiveValues = new float[bonusCount];
            var seen = new HashSet<EStat>();
            for (int i = 0; i < bonusCount; i++)
            {
                var bonus = p.perLevel[i];
                if (bonus == null || !Enum.TryParse(bonus.stat, false, out EStat stat) || !Enum.IsDefined(typeof(EStat), stat) || !seen.Add(stat) || !Finite(bonus.amount, -1f, 1f)) throw new InvalidDataException("invalid per-level bonus");
                passiveStats[i] = stat; passiveValues[i] = bonus.amount;
            }
        }
        var files = new Dictionary<string, FileSpec>(StringComparer.Ordinal);
        foreach (var f in manifest.files)
        {
            if (f == null || !SafePath(f.path) || f.size <= 0 || f.size > 64L * 1024 * 1024 || f.sha256 == null || f.sha256.Length != 64 || files.ContainsKey(f.path)) throw new InvalidDataException("invalid file declaration");
            files.Add(f.path, f);
        }
        string scriptPath = CheckedFile(folder, files, "main.lua", 65536);
        string bundlePath = CheckedFile(folder, files, c.bundle, 64L * 1024 * 1024);
        string portraitPath = CheckedFile(folder, files, c.portrait, 4L * 1024 * 1024);
        string source = Utf8.GetString(File.ReadAllBytes(scriptPath));
        if (source.IndexOf('\0') >= 0) throw new InvalidDataException("invalid Lua source");
        AssetBundle bundle = null; Texture2D portrait = null, weaponIcon = null;
        try
        {
            bundle = AssetBundle.LoadFromFile(bundlePath);
            if (bundle == null) throw new InvalidDataException("cannot load model bundle");
            var model = bundle.LoadAsset<GameObject>(c.model);
            if (model == null || model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length == 0) throw new InvalidDataException("model missing");
            if (c.hat != null)
            {
                bool found = false;
                foreach (var part in model.GetComponentsInChildren<Transform>(true)) if (part.name == c.hat.bone) { found = true; break; }
                if (!found) throw new InvalidDataException("hat bone missing");
            }
            AnimationClip idle = null, walk = null, run = null, jump = null, surf = null;
            foreach (var clip in bundle.LoadAllAssets<AnimationClip>()) { if (clip.name == c.idle) idle = clip; if (clip.name == c.walk) walk = clip; if (clip.name == c.run) run = clip; if (clip.name == c.jump) jump = clip; if (clip.name == c.surf) surf = clip; }
            if (walk == null || (!string.IsNullOrEmpty(c.idle) && idle == null) || (!string.IsNullOrEmpty(c.run) && run == null) || (!string.IsNullOrEmpty(c.jump) && jump == null) || (!string.IsNullOrEmpty(c.surf) && surf == null)) throw new InvalidDataException("movement clip missing");
            if (!string.IsNullOrEmpty(c.surfboard)) { bool found = false; foreach (var part in model.GetComponentsInChildren<Transform>(true)) if (part.name == c.surfboard) { found = true; break; } if (!found) throw new InvalidDataException("surfboard missing"); }
            portrait = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!portrait.LoadImage(File.ReadAllBytes(portraitPath)) || portrait.width > 2048 || portrait.height > 2048) throw new InvalidDataException("invalid portrait");
            var data = DataManager.Instance;
            var baseCharacter = data.GetCharacterData(ECharacter.Fox);
            var baseWeapon = data.GetWeapon(TemplateWeapon(w.effect));
            if (!string.IsNullOrEmpty(w.icon))
            {
                string iconPath = CheckedFile(folder, files, w.icon, 4L * 1024 * 1024);
                weaponIcon = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!weaponIcon.LoadImage(File.ReadAllBytes(iconPath)) || weaponIcon.width > 2048 || weaponIcon.height > 2048) throw new InvalidDataException("invalid weapon icon");
                weaponIcon.filterMode = FilterMode.Point;
            }
            var weapon = CreateWeapon(id, w, source, weaponIcon != null ? weaponIcon : baseWeapon.icon);
            if (!string.IsNullOrEmpty(w.soundClip))
            {
                var sound = bundle.LoadAsset<AudioClip>(w.soundClip);
                if (sound == null) throw new InvalidDataException("weapon sound missing");
                if (w.effect == "chainsaw") weapon.swingSound = sound; else weapon.lightningSound = sound;
            }
            var character = ScriptableObject.CreateInstance<OpenBonkExternalCharacterData>();
            var skin = UnityEngine.Object.Instantiate(data.GetSkin(ECharacter.Fox, 0));
            skin.unlockRequirement = null; skin.skinType = Assets.Scripts._Data.ESkinType.Default; skin.icon = portrait;
            character.isEnabled = true; character.externalId = id + ":" + c.id; character.displayName = c.name; character.description = c.description;
            character.sortingPriority = -100; character.icon = portrait; character.weapon = weapon; character.prefab = model; character.idleAnimation = idle; character.walkAnimation = walk; character.runAnimation = run; character.jumpAnimation = jump; character.surfAnimation = surf; character.surfboard = c.surfboard; character.modelScale = c.scale;
            if (c.hat != null) { character.hasHatOverride = true; character.hatBone = c.hat.bone; character.hatOffset = new Vector3(c.hat.offsetX, c.hat.offsetY, c.hat.offsetZ); character.hatScale = c.hat.scale; }
            if (manifest.passive != null)
            {
                var passive = ScriptableObject.CreateInstance<OpenBonkLevelPassiveData>();
                passive.displayName = manifest.passive.name; passive.description = manifest.passive.description; passive.icon = portrait;
                passive.ePassive = (EPassive)OpenBonkContentIds.Weapon(id, w.id); passive.stats = passiveStats; passive.perLevel = passiveValues;
                if (manifest.passive.economy != null) { passive.priceIncreaseReduction = manifest.passive.economy.priceIncreaseReduction; passive.ignoreCreditCardPrices = manifest.passive.economy.ignoreCreditCardPrices; }
                character.passive = passive;
            }
            OpenBonkCharacterBaseConfig.Apply(character, baseCharacter, characterBase);
            character.StatCategoryRatios = baseCharacter.StatCategoryRatios == null ? new List<StatCategoryRatio>() : new List<StatCategoryRatio>(baseCharacter.StatCategoryRatios);
            data.RegisterExternalCharacter(id, c.id, w.id, character, weapon, skin);
            Bundles.Add(bundle); bundle = null; portrait = null; weaponIcon = null;
            Debug.Log($"Content mod loaded: {id} character={c.id} weapon={w.id}");
        }
        finally { if (bundle != null) bundle.Unload(true); if (portrait != null) UnityEngine.Object.Destroy(portrait); if (weaponIcon != null) UnityEngine.Object.Destroy(weaponIcon); }
    }
    private static void LoadMap(string folder, string id, Manifest manifest)
    {
        var spec = manifest.map;
        OpenBonkContentIds.Map(id, spec.id);
        if (spec.@base != "Forest" && spec.@base != "Desert") throw new InvalidDataException("unsupported map template");
        if (spec.stageEnvironments != null && (spec.@base != "Forest" || spec.stageEnvironments.Length < 1 || spec.stageEnvironments.Length > 3))
            throw new InvalidDataException("invalid stage environments");
        if ((spec.enemies == null) != (spec.encounters == null))
            throw new InvalidDataException("map enemies and encounters must be declared together");
        bool spawnHook = false, healthHook = false, speedHook = false, damageHook = false;
        bool enemyHealthHook = false, enemySpeedHook = false, enemyDamageHook = false;
        if (spec.hooks != null) foreach (string hook in spec.hooks)
        {
            if (hook == "stage_spawn_multiplier" && !spawnHook) spawnHook = true;
            else if (hook == "stage_enemy_health_multiplier" && !healthHook) healthHook = true;
            else if (hook == "stage_enemy_speed_multiplier" && !speedHook) speedHook = true;
            else if (hook == "stage_enemy_damage_multiplier" && !damageHook) damageHook = true;
            else if (hook == "enemy_health_multiplier" && !enemyHealthHook) enemyHealthHook = true;
            else if (hook == "enemy_speed_multiplier" && !enemySpeedHook) enemySpeedHook = true;
            else if (hook == "enemy_damage_multiplier" && !enemyDamageHook) enemyDamageHook = true;
            else throw new InvalidDataException("unsupported map hooks");
        }
        bool needsBundle = spec.enemies != null || spec.objects != null || (spec.stageEnvironments != null &&
            Array.Exists(spec.stageEnvironments, stage => stage != null &&
                (!string.IsNullOrEmpty(stage.potVisual) || !string.IsNullOrEmpty(stage.silverPotVisual) ||
                 !string.IsNullOrEmpty(stage.architectureMaterial) || !string.IsNullOrEmpty(stage.skyMaterial) ||
                 !string.IsNullOrEmpty(stage.moaiVisual) || !string.IsNullOrEmpty(stage.balanceVisual) || !string.IsNullOrEmpty(stage.arenaLandmark) || !string.IsNullOrEmpty(stage.potBreakFx) || stage.streetscape != null)));
        if ((spec.objects != null && (spec.objects.Length == 0 || spec.objects.Length > 8)) ||
            (needsBundle ? !Text(spec.bundle, 120) : !string.IsNullOrEmpty(spec.bundle)))
            throw new InvalidDataException("invalid map bundle");
        var files = new Dictionary<string, FileSpec>(StringComparer.Ordinal);
        foreach (var f in manifest.files)
        {
            if (f == null || !SafePath(f.path) || f.size <= 0 || f.size > 64L * 1024 * 1024 || f.sha256 == null || f.sha256.Length != 64 || files.ContainsKey(f.path)) throw new InvalidDataException("invalid file declaration");
            files.Add(f.path, f);
        }
        string source = Utf8.GetString(File.ReadAllBytes(CheckedFile(folder, files, "main.lua", 65536)));
        if (source.IndexOf('\0') >= 0) throw new InvalidDataException("invalid Lua source");
        string iconPath = CheckedFile(folder, files, spec.icon, 4L * 1024 * 1024);
        string bundlePath = needsBundle ? CheckedFile(folder, files, spec.bundle, 64L * 1024 * 1024) : null;
        var textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        Texture2D icon = null; AssetBundle bundle = null; OpenBonkProceduralMapBuild build = null; OpenBonkMeshMapBuild meshBuild = null;
        OpenBonkMapEncounterBuild encounters = null;
        try
        {
            if (needsBundle)
            {
                bundle = AssetBundle.LoadFromFile(bundlePath);
                if (bundle == null) throw new InvalidDataException("cannot load map bundle");
            }
            icon = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!icon.LoadImage(File.ReadAllBytes(iconPath)) || icon.width > 2048 || icon.height > 2048) throw new InvalidDataException("invalid map icon");
            var ground = LoadMapTexture(folder, files, textures, spec.groundTexture);
            var wall = LoadMapTexture(folder, files, textures, spec.wallTexture);
            OpenBonkExternalMapData map;
            if (spec.@base == "Desert")
            {
                var recipe = new OpenBonkMeshMapRecipe { name = spec.name, description = spec.description, noiseScale = spec.noiseScale, heightMultiplier = spec.heightMultiplier, mapScale = spec.mapScale, stageDuration = spec.stageDuration };
                meshBuild = OpenBonkMeshMapBuild.Create(DataManager.Instance.GetMap(EMap.Desert), recipe, icon, ground, wall); map = meshBuild.Map;
            }
            else
            {
                var recipe = new OpenBonkProceduralMapRecipe { name = spec.name, description = spec.description, tileGridSize = spec.tileGridSize, volatility = spec.volatility, slopeStrength = spec.slopeStrength, flatMapBias = spec.flatMapBias, stageDuration = spec.stageDuration, stageDurations = spec.stageDurations };
                if (spec.stageEnvironments != null)
                {
                    recipe.stageEnvironments = new OpenBonkProceduralMapRecipe.StageEnvironment[spec.stageEnvironments.Length];
                    for (int index = 0; index < recipe.stageEnvironments.Length; index++)
                    {
                        var stage = spec.stageEnvironments[index] ?? throw new InvalidDataException("invalid stage environment");
                        recipe.stageEnvironments[index] = new OpenBonkProceduralMapRecipe.StageEnvironment
                        {
                            stage = stage.stage,
                            replaceDecorations = stage.replaceDecorations,
                            groundTexture = LoadMapTexture(folder, files, textures, stage.groundTexture),
                            wallTexture = LoadMapTexture(folder, files, textures, stage.wallTexture),
                            moaiVisual = LoadPotVisual(bundle, stage.moaiVisual),
                            balanceVisual = LoadPotVisual(bundle, stage.balanceVisual),
                            potVisual = LoadPotVisual(bundle, stage.potVisual),
                            silverPotVisual = LoadPotVisual(bundle, stage.silverPotVisual),
                            arenaLandmark = LoadArenaLandmark(bundle, stage.arenaLandmark),
                            potBreakFx = LoadPotBreakFx(bundle, stage.potBreakFx),
                            rooftops = stage.rooftops,
                            streetscape = LoadStreetscape(bundle, stage.streetscape),
                            architectureMaterial = LoadMapMaterial(bundle, stage.architectureMaterial),
                            skyMaterial = LoadMapMaterial(bundle, stage.skyMaterial),
                        };
                    }
                }
                build = OpenBonkProceduralMapBuild.Create(DataManager.Instance.GetMap(EMap.Forest), recipe, icon, ground, wall); map = build.Map;
            }
            map.luaSource = source; map.luaStageSpawnMultiplier = spawnHook; map.luaStageEnemyHealthMultiplier = healthHook; map.luaStageEnemySpeedMultiplier = speedHook; map.luaStageEnemyDamageMultiplier = damageHook;
            map.luaEnemyHealthMultiplier = enemyHealthHook; map.luaEnemySpeedMultiplier = enemySpeedHook; map.luaEnemyDamageMultiplier = enemyDamageHook;
            if (spec.objects != null)
            {
                var placements = new OpenBonkMapObjects.Placement[spec.objects.Length];
                for (int i = 0; i < placements.Length; i++)
                {
                    var obj = spec.objects[i];
                    if (obj == null || !Text(obj.prefab, 120)) throw new InvalidDataException("invalid map object");
                    placements[i] = new OpenBonkMapObjects.Placement { prefab = bundle.LoadAsset<GameObject>(obj.prefab), amount = obj.amount, stages = obj.stages, scaleMin = obj.scaleMin, scaleMax = obj.scaleMax, checkRadius = obj.checkRadius, maxSlopeAngle = obj.maxSlopeAngle, upOffset = obj.upOffset };
                }
                OpenBonkMapObjects.AddToStages(map, placements);
            }
            if (spec.enemies != null)
                encounters = OpenBonkMapEncounterBuild.Create(id, map, bundle, spec.enemies, spec.encounters,
                    path => LoadMapTexture(folder, files, textures, path));
            DataManager.Instance.RegisterExternalMap(id, spec.id, map, encounters);
            encounters = null;
            if (build != null) { Maps.Add(build); build = null; }
            if (meshBuild != null) { MeshMaps.Add(meshBuild); meshBuild = null; }
            if (bundle != null) { Bundles.Add(bundle); bundle = null; }
            icon = null;
            textures.Clear();
            Debug.Log($"Content mod loaded: {id} map={spec.id}");
        }
        finally
        {
            build?.Dispose();
            meshBuild?.Dispose();
            encounters?.Dispose();
            if (bundle != null) bundle.Unload(true);
            if (icon != null) UnityEngine.Object.Destroy(icon);
            foreach (var texture in textures.Values) UnityEngine.Object.Destroy(texture);
        }
    }

    private static Material LoadMapMaterial(AssetBundle bundle, string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (!Text(name, 120)) throw new InvalidDataException("invalid architecture material name");
        var material = bundle?.LoadAsset<Material>(name);
        if (material == null || material.shader == null)
            throw new InvalidDataException($"missing architecture material {name}");
        return material;
    }

    private static OpenBonkStreetLayout.Profile LoadStreetscape(AssetBundle bundle, OpenBonkStreetLayout.Spec spec)
    {
        if (spec == null) return null;
        if (!spec.IsValid() || bundle == null) throw new InvalidDataException("Invalid streetscape profile");
        var prefabs = new GameObject[spec.frontages.Length];
        for (int i = 0; i < prefabs.Length; i++) prefabs[i] = bundle.LoadAsset<GameObject>(spec.frontages[i]);
        return new OpenBonkStreetLayout.Profile((int)spec.tileWidth, (int)spec.stepHeight, spec.coverage, prefabs);
    }

    private static GameObject LoadPotVisual(AssetBundle bundle, string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (!Text(name, 120)) throw new InvalidDataException("invalid pot visual name");
        var visual = bundle.LoadAsset<GameObject>(name);
        if (visual == null || !visual.activeSelf || visual.transform.childCount != 0 ||
            visual.GetComponents<Component>().Length != 3 || visual.GetComponent<MeshFilter>()?.sharedMesh == null ||
            visual.GetComponent<MeshRenderer>()?.sharedMaterial == null)
            throw new InvalidDataException("pot visuals must be single-mesh prefabs");
        return visual;
    }

    private static GameObject LoadArenaLandmark(AssetBundle bundle, string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (!Text(name, 120)) throw new InvalidDataException("Invalid arena landmark name");
        var landmark = bundle.LoadAsset<GameObject>(name);
        if (landmark == null || !landmark.activeSelf || landmark.transform.childCount != 0 ||
            landmark.GetComponents<Component>().Length != 4 || landmark.GetComponent<MeshRenderer>()?.sharedMaterial == null ||
            landmark.GetComponent<BoxCollider>() == null ||
            landmark.GetComponent<MeshFilter>()?.sharedMesh is not Mesh mesh || mesh.bounds.extents.magnitude > 12f)
            throw new InvalidDataException("Arena landmarks must be small single-mesh prefabs with a box collider");
        return landmark;
    }

    private static GameObject LoadPotBreakFx(AssetBundle bundle, string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (!Text(name, 120)) throw new InvalidDataException("Invalid pot effect name");
        var effect = bundle.LoadAsset<GameObject>(name);
        if (effect == null || !effect.activeSelf || effect.transform.childCount != 0 ||
            effect.GetComponents<Component>().Length != 3 || effect.GetComponent<ParticleSystem>() == null)
            throw new InvalidDataException("Pot effects must be single particle systems");
        return effect;
    }

    private static Texture2D LoadMapTexture(string folder, Dictionary<string, FileSpec> files,
        Dictionary<string, Texture2D> loaded, string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (loaded.TryGetValue(path, out var cached)) return cached;
        string source = CheckedFile(folder, files, path, 4L * 1024 * 1024);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
        loaded.Add(path, texture);
        if (!texture.LoadImage(File.ReadAllBytes(source)) || texture.width > 2048 || texture.height > 2048)
            throw new InvalidDataException("invalid map texture");
        texture.wrapMode = TextureWrapMode.Repeat;
        texture.filterMode = FilterMode.Point;
        return texture;
    }
    private static void LoadWeapon(string folder, string id, Manifest manifest)
    {
        var w = manifest.weapon;
        if (!string.IsNullOrEmpty(w.soundClip)) throw new InvalidDataException("standalone weapon sound bundle unsupported");
        OpenBonkContentIds.Weapon(id, w.id);
        if (!Text(w.name, 80) || !Text(w.description, 500) || !KnownEffect(w.effect) ||
            !Finite(w.damage, 0f, 10000f) || !Finite(w.cooldown, .05f, 100f) || !Finite(w.range, .1f, 100f) ||
            !Finite(w.chainRange, 0f, 100f) || !Finite(w.chainProc, 0f, 1f) || w.bounces < 0 || w.bounces > 16 ||
            !Finite(w.chargeSeconds, 0f, 60f) || !Finite(w.dischargeRadius, 0f, 60f) || !Finite(w.dischargeDamage, 0f, 20f) ||
            (w.dischargeOnAim && (w.effect != "lightning" || w.chargeSeconds <= 0f || w.dischargeRadius < 1f)))
            throw new InvalidDataException("invalid weapon definition");
        var files = new Dictionary<string, FileSpec>(StringComparer.Ordinal);
        foreach (var f in manifest.files)
        {
            if (f == null || !SafePath(f.path) || f.size <= 0 || f.size > 64L * 1024 * 1024 || f.sha256 == null || f.sha256.Length != 64 || files.ContainsKey(f.path)) throw new InvalidDataException("invalid file declaration");
            files.Add(f.path, f);
        }
        string source = Utf8.GetString(File.ReadAllBytes(CheckedFile(folder, files, "main.lua", 65536)));
        if (source.IndexOf('\0') >= 0) throw new InvalidDataException("invalid Lua source");
        string iconPath = CheckedFile(folder, files, w.icon, 4L * 1024 * 1024);
        Texture2D icon = null; OpenBonkLuaWeaponData weapon = null;
        try
        {
            icon = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!icon.LoadImage(File.ReadAllBytes(iconPath)) || icon.width > 2048 || icon.height > 2048) throw new InvalidDataException("invalid weapon icon");
            weapon = CreateWeapon(id, w, source, icon);
            DataManager.Instance.RegisterExternalWeapon(id, w.id, weapon);
            icon = null; weapon = null;
            Debug.Log($"Content mod loaded: {id} weapon={w.id}");
        }
        finally { if (weapon != null) { if (weapon.upgradeData != null) UnityEngine.Object.Destroy(weapon.upgradeData); UnityEngine.Object.Destroy(weapon); } if (icon != null) UnityEngine.Object.Destroy(icon); }
    }
    private static OpenBonkLuaWeaponData CreateWeapon(string id, WeaponSpec w, string source, Texture icon)
    {
        bool projectile = w.effect == "fireball" || w.effect == "arrow", chainsaw = w.effect == "chainsaw";
        // Every effect except lightning reuses its original weapon's attack prefab.
        bool template = projectile || chainsaw;
        if ((w.dischargeOnAim && w.effect != "lightning") ||
            (!chainsaw && (w.bloodmarkStacks != 0 || w.bloodmarkDuration != 0f || !string.IsNullOrEmpty(w.swingColor))) ||
            (chainsaw && (w.bloodmarkStacks < 0 || w.bloodmarkStacks > 10 || (w.bloodmarkDuration != 0f && !Finite(w.bloodmarkDuration, .5f, 20f)))))
            throw new InvalidDataException("invalid weapon effect settings");
        var baseWeapon = DataManager.Instance.GetWeapon(TemplateWeapon(w.effect));
        var weapon = ScriptableObject.CreateInstance<OpenBonkLuaWeaponData>();
        weapon.isEnabled = true; weapon.externalId = id + ":" + w.id; weapon.displayName = w.name; weapon.description = w.description;
        weapon.effect = w.effect; weapon.icon = icon; weapon.upgradeData = OpenBonkLuaWeaponData.CreateUpgrades(baseWeapon.upgradeData, projectile); weapon.damage = w.damage; weapon.projectiles = 1;
        weapon.projectileBounces = w.bounces; weapon.attackDuration = 1f; weapon.projectileSpeed = 1f; weapon.endCooldown = w.cooldown;
        weapon.element = EElement.Lightning; weapon.procCoefficient = 1f; weapon.spawnProjectileRange = w.range; weapon.chainRange = w.chainRange; weapon.chainProcCoefficient = w.chainProc; weapon.luaSource = source;
        weapon.chargeSeconds = w.chargeSeconds; weapon.dischargeRadius = w.dischargeRadius; weapon.dischargeDamage = w.dischargeDamage > 0f ? w.dischargeDamage : 1f; weapon.dischargeOnAim = w.dischargeOnAim;
        if (w.dischargeOnAim) weapon.hasCrosshair = true;
        if (chainsaw)
        {
            weapon.bloodmarkStacks = w.bloodmarkStacks;
            if (w.bloodmarkDuration > 0f) weapon.bloodmarkDuration = w.bloodmarkDuration;
            if (!string.IsNullOrEmpty(w.swingColor))
            {
                if (w.swingColor.Length != 7 || w.swingColor[0] != '#' || !ColorUtility.TryParseHtmlString(w.swingColor, out Color swing)) throw new InvalidDataException("invalid swing color");
                weapon.hasSwingColor = true; weapon.swingColor = swing;
            }
        }
        if (!string.IsNullOrEmpty(w.lightningColor))
        {
            if (template || w.lightningColor.Length != 7 || w.lightningColor[0] != '#' || !ColorUtility.TryParseHtmlString(w.lightningColor, out Color color)) throw new InvalidDataException("invalid lightning color");
            weapon.hasLightningColor = true; weapon.lightningColor = color;
        }
        if (template)
        {
            if (baseWeapon.attack == null) throw new InvalidDataException("projectile template unavailable");
            weapon.attack = baseWeapon.attack; weapon.element = baseWeapon.element; weapon.knockback = baseWeapon.knockback;
            weapon.attackDuration = baseWeapon.attackDuration; weapon.maxDuration = baseWeapon.maxDuration; weapon.maxSizeMultiplier = baseWeapon.maxSizeMultiplier;
            weapon.effectDuration = baseWeapon.effectDuration; weapon.projectileSpeed = baseWeapon.projectileSpeed;
            weapon.burstTime = baseWeapon.burstTime; weapon.minBurstInterval = baseWeapon.minBurstInterval;
            weapon.canBounce = baseWeapon.canBounce; weapon.amplificationMode = baseWeapon.amplificationMode;
            weapon.procCoefficient = baseWeapon.procCoefficient; weapon.useVision = baseWeapon.useVision;
            weapon.canMultiHit = baseWeapon.canMultiHit; weapon.onlySpawnWhenCloseEnemies = baseWeapon.onlySpawnWhenCloseEnemies;
            weapon.spawnOffset = baseWeapon.spawnOffset;
        }
        return weapon;
    }
    private static bool KnownEffect(string effect) => effect == "lightning" || effect == "fireball" || effect == "arrow" || effect == "chainsaw";
    private static EWeapon TemplateWeapon(string effect) => effect == "fireball" ? EWeapon.FireStaff : effect == "arrow" ? EWeapon.Bow : effect == "chainsaw" ? EWeapon.Sword : EWeapon.LightningStaff;
    private static void LoadItem(string folder, string id, Manifest manifest)
    {
        var item = manifest.item;
        OpenBonkContentIds.Item(id, item.id);
        if (!Text(item.name, 80) || !Text(item.description, 500) || !Enum.TryParse(item.rarity, false, out EItemRarity rarity) ||
            !Enum.IsDefined(typeof(EItemRarity), rarity) || rarity.ToString() != item.rarity || item.maxAmount < 0 || item.maxAmountPerRun < 0 ||
            item.maxAmount > 100000 || item.maxAmountPerRun > 100000 || (item.bonuses != null && item.bonuses.Length > 16))
            throw new InvalidDataException("invalid item definition");
        bool stackHook = false, attackHook = false, hitHook = false, levelHook = false, killHook = false, damageHook = false, beforeDamageHook = false, tickHook = false;
        if (item.hooks != null)
        {
            if (item.hooks.Length > 8) throw new InvalidDataException("too many item hooks");
            foreach (string hook in item.hooks)
            {
                if (hook == "stack_changed" && !stackHook) stackHook = true;
                else if (hook == "pre_attack" && !attackHook) attackHook = true;
                else if (hook == "on_hit" && !hitHook) hitHook = true;
                else if (hook == "level_up" && !levelHook) levelHook = true;
                else if (hook == "enemy_killed" && !killHook) killHook = true;
                else if (hook == "player_damaged" && !damageHook) damageHook = true;
                else if (hook == "before_player_damage" && !beforeDamageHook) beforeDamageHook = true;
                else if (hook == "tick" && !tickHook) tickHook = true;
                else throw new InvalidDataException("invalid or duplicate item hook");
            }
        }
        var declaredBonuses = item.bonuses ?? Array.Empty<ItemBonusSpec>();
        if (declaredBonuses.Length == 0 && !attackHook && !hitHook && !beforeDamageHook && !tickHook && !killHook) throw new InvalidDataException("item needs bonuses or an active hook");
        var bonuses = new OpenBonkItemBonus[declaredBonuses.Length]; var seen = new HashSet<EStat>();
        for (int i = 0; i < bonuses.Length; i++)
        {
            var bonus = declaredBonuses[i];
            if (bonus == null || !Enum.TryParse(bonus.stat, false, out EStat stat) || !Enum.IsDefined(typeof(EStat), stat) || stat.ToString() != bonus.stat || !seen.Add(stat) ||
                !Enum.TryParse(bonus.mode, false, out EStatModifyType mode) || (mode != EStatModifyType.Flat && mode != EStatModifyType.Addition) || mode.ToString() != bonus.mode || !Finite(bonus.amount, -10f, 10f))
                throw new InvalidDataException("invalid item bonus");
            bonuses[i] = new OpenBonkItemBonus { stat = stat, modifyType = mode, perStack = bonus.amount };
        }
        var files = new Dictionary<string, FileSpec>(StringComparer.Ordinal);
        foreach (var f in manifest.files)
        {
            if (f == null || !SafePath(f.path) || f.size <= 0 || f.size > 64L * 1024 * 1024 || f.sha256 == null || f.sha256.Length != 64 || files.ContainsKey(f.path)) throw new InvalidDataException("invalid file declaration");
            files.Add(f.path, f);
        }
        string script = Utf8.GetString(File.ReadAllBytes(CheckedFile(folder, files, "main.lua", 65536)));
        if (script.IndexOf('\0') >= 0) throw new InvalidDataException("invalid Lua source");
        string iconPath = CheckedFile(folder, files, item.icon, 4L * 1024 * 1024);
        Texture2D icon = null; OpenBonkItemData data = null;
        try
        {
            icon = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!icon.LoadImage(File.ReadAllBytes(iconPath)) || icon.width > 2048 || icon.height > 2048) throw new InvalidDataException("invalid item icon");
            data = ScriptableObject.CreateInstance<OpenBonkItemData>();
            data.isEnabled = true; data.externalId = id + ":" + item.id; data.displayName = item.name; data.description = item.description;
            data.icon = icon; data.rarity = rarity; data.inItemPool = item.inPool; data.maxAmount = item.maxAmount; data.maxAmountPerRun = item.maxAmountPerRun; data.bonuses = bonuses;
            data.luaSource = script; data.luaStackChanged = stackHook; data.luaPreAttack = attackHook; data.luaOnHit = hitHook; data.luaLevelUp = levelHook; data.luaEnemyKilled = killHook; data.luaPlayerDamaged = damageHook; data.luaBeforePlayerDamage = beforeDamageHook; data.luaTick = tickHook;
            DataManager.Instance.RegisterExternalItem(id, item.id, data);
            Debug.Log($"Content mod loaded: {id} item={item.id}");
            icon = null; data = null;
        }
        finally { if (data != null) UnityEngine.Object.Destroy(data); if (icon != null) UnityEngine.Object.Destroy(icon); }
    }
    private static string CheckedFile(string root, Dictionary<string, FileSpec> files, string path, long limit)
    {
        if (path == null || !files.TryGetValue(path, out var spec) || spec.size > limit) throw new InvalidDataException("missing declared file");
        string file = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(file) || new FileInfo(file).Length != spec.size) throw new InvalidDataException("content size mismatch");
        using var stream = File.OpenRead(file); using var sha = SHA256.Create();
        string hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        if (!string.Equals(hash, spec.sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("content hash mismatch");
        return file;
    }
    private static bool SafePath(string path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > 240 || path.IndexOf('\\') >= 0) return false;
        string[] parts = path.Split('/'); if (parts.Length > 8) return false;
        foreach (string part in parts) { if (part.Length == 0 || part.Length > 64 || part == "." || part == "..") return false; foreach (char ch in part) if (!(ch >= 'a' && ch <= 'z') && !(ch >= 'A' && ch <= 'Z') && !(ch >= '0' && ch <= '9') && ch != '.' && ch != '_' && ch != '-') return false; }
        return true;
    }
    private static bool Finite(float f, float min, float max) => !float.IsNaN(f) && !float.IsInfinity(f) && f >= min && f <= max;
    private static bool Text(string text, int max) => !string.IsNullOrWhiteSpace(text) && text.Length <= max && text.IndexOf('\0') < 0;
}
#endif
