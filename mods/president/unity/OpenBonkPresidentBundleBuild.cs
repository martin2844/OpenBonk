#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Builds the President character's Android model bundle in the throwaway
// project created by mods/president/build_bundle.py, then reloads the bundle
// and checks what the OpenBonk content loader needs. Lines starting with
// OPENBONK_PRESIDENT report what Unity actually imported.
public static class OpenBonkPresidentBundleBuild
{
    private const string Folder = "Assets/OpenBonkModAuthoring/President";
    private const string Model = Folder + "/president.fbx";
    private const string Sound = Folder + "/chainsaw.wav";
    private const string BundleName = "president-model";
    private static readonly string[] Clips =
    {
        "Armature|OpenBonk idle", "Armature|OpenBonk walk", "Armature|OpenBonk run",
        "Armature|OpenBonk jump", "Armature|OpenBonk surf",
    };

    public static void Build()
    {
        // Match the game's linear color space before reimporting FBX materials.
        PlayerSettings.colorSpace = ColorSpace.Linear;
        AssetDatabase.ImportAsset(Model, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        AssetDatabase.ImportAsset(Sound, ImportAssetOptions.ForceSynchronousImport);
        var importer = AssetImporter.GetAtPath(Model) as ModelImporter;
        if (importer == null) throw new InvalidDataException("President model importer is missing");
        if (importer.animationType != ModelImporterAnimationType.Generic)
        {
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.SaveAndReimport();
        }
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
        if (model == null) throw new InvalidDataException("President model did not import");
        var clips = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
        Check(model, clips, "Imported");
        if (AssetDatabase.LoadAssetAtPath<AudioClip>(Sound) == null) throw new InvalidDataException("Chainsaw audio did not import");
        Report(model, clips);

        string configured = Environment.GetEnvironmentVariable("OPENBONK_PRESIDENT_BUNDLE_OUTPUT");
        string root = Path.GetFullPath(string.IsNullOrEmpty(configured) ? Path.Combine(Application.dataPath, "../android-bundle") : configured);
        Directory.CreateDirectory(root);
        var build = new AssetBundleBuild { assetBundleName = BundleName, assetNames = new[] { Model, Sound } };
        var manifest = BuildPipeline.BuildAssetBundles(root, new[] { build },
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode, BuildTarget.Android);
        string path = Path.Combine(root, BundleName);
        if (manifest == null || !File.Exists(path)) throw new InvalidDataException("Android bundle build failed");

        var bundle = AssetBundle.LoadFromFile(path);
        if (bundle == null) throw new InvalidDataException("Built President bundle cannot be loaded");
        try
        {
            Log("bundle_assets", string.Join(", ", bundle.GetAllAssetNames()));
            var prefab = bundle.LoadAsset<GameObject>("president");
            if (prefab == null) throw new InvalidDataException("Built bundle has no president prefab");
            Check(prefab, bundle.LoadAllAssets<AnimationClip>(), "Bundled");
            var audio = bundle.LoadAsset<AudioClip>("chainsaw");
            if (audio == null) throw new InvalidDataException("Built bundle has no chainsaw AudioClip");
            Log("bundle_audio", string.Format(CultureInfo.InvariantCulture, "{0} {1:0.000} s {2} Hz {3} channel(s)",
                audio.name, audio.length, audio.frequency, audio.channels));
            foreach (var clip in bundle.LoadAllAssets<AnimationClip>().OrderBy(c => c.name))
                Log("bundle_clip", string.Format(CultureInfo.InvariantCulture, "{0} {1:0.000} s at {2} fps", clip.name, clip.length, clip.frameRate));
            Log("bundle_bytes", new FileInfo(path).Length.ToString(CultureInfo.InvariantCulture));
        }
        finally { bundle.Unload(true); }
        Debug.Log("OpenBonk President bundle created: " + path);
    }

    private static void Check(GameObject model, IEnumerable<AnimationClip> clips, string label)
    {
        if (model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length == 0)
            throw new InvalidDataException(label + " president model has no SkinnedMeshRenderer");
        var names = new HashSet<string>(model.GetComponentsInChildren<Transform>(true).Select(t => t.name));
        foreach (var required in new[] { "OpenBonkSurfboard", "Head", "Hips" })
            if (!names.Contains(required)) throw new InvalidDataException(label + " president model has no " + required + " transform");
        foreach (var forbidden in new[] { "torso", "root" })
            if (names.Any(n => string.Equals(n, forbidden, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException(label + " president model must not contain a transform named " + forbidden);
        var missing = new HashSet<string>(Clips);
        foreach (var clip in clips) missing.Remove(clip.name);
        if (missing.Count != 0) throw new InvalidDataException(label + " president clips are missing: " + string.Join(", ", missing));
    }

    // Measures the imported model as the game will see it at scale 1.
    private static void Report(GameObject model, AnimationClip[] clips)
    {
        var skinned = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        int triangles = 0;
        foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true)) triangles += filter.sharedMesh.triangles.Length / 3;
        foreach (var renderer in skinned) triangles += renderer.sharedMesh.triangles.Length / 3;
        Log("triangles", triangles.ToString(CultureInfo.InvariantCulture) + " (" + string.Join(", ",
            skinned.Select(r => r.name + " " + r.sharedMesh.triangles.Length / 3).Concat(
            model.GetComponentsInChildren<MeshFilter>(true).Select(f => f.name + " " + f.sharedMesh.triangles.Length / 3))) + ")");
        Log("bones", string.Join(", ", skinned.SelectMany(r => r.bones).Select(b => b.name).Distinct()));
        foreach (var material in model.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Distinct())
        {
            Color32 c = material.HasProperty("_Color") ? (Color32)material.color : new Color32();
            Log("material", string.Format(CultureInfo.InvariantCulture, "{0} ({1}) rgb {2} {3} {4} metallic {5:0.00} smoothness {6:0.00}",
                material.name, material.shader.name, c.r, c.g, c.b,
                material.HasProperty("_Metallic") ? material.GetFloat("_Metallic") : 0f,
                material.HasProperty("_Glossiness") ? material.GetFloat("_Glossiness") : 0f));
        }
        foreach (var clip in clips.OrderBy(c => c.name))
            Log("clip", string.Format(CultureInfo.InvariantCulture, "{0} {1:0.000} s at {2} fps", clip.name, clip.length, clip.frameRate));

        var instance = UnityEngine.Object.Instantiate(model);
        try
        {
            var idle = clips.First(c => c.name == "Armature|OpenBonk idle");
            idle.SampleAnimation(instance, 0f);
            var head = instance.GetComponentsInChildren<Transform>(true).First(t => t.name == "Head");
            float minY = float.MaxValue, maxY = float.MinValue, headTop = float.MinValue;
            var min = Vector3.one * float.MaxValue;
            var max = Vector3.one * float.MinValue;
            foreach (var renderer in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = renderer.sharedMesh;
                var bones = renderer.bones;
                var skin = new Matrix4x4[bones.Length];
                for (int i = 0; i < bones.Length; i++) skin[i] = bones[i].localToWorldMatrix * mesh.bindposes[i];
                var vertices = mesh.vertices;
                var weights = mesh.boneWeights;
                for (int v = 0; v < vertices.Length; v++)
                {
                    var w = weights[v];
                    Vector3 p = skin[w.boneIndex0].MultiplyPoint3x4(vertices[v]) * w.weight0
                        + skin[w.boneIndex1].MultiplyPoint3x4(vertices[v]) * w.weight1
                        + skin[w.boneIndex2].MultiplyPoint3x4(vertices[v]) * w.weight2
                        + skin[w.boneIndex3].MultiplyPoint3x4(vertices[v]) * w.weight3;
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                    if (bones[w.boneIndex0] == head && w.weight0 > 0.5f) headTop = Mathf.Max(headTop, p.y);
                }
            }
            minY = min.y;
            maxY = max.y;
            Log("idle_bounds", string.Format(CultureInfo.InvariantCulture, "min {0} max {1} height {2:0.000}", min.ToString("F3"), max.ToString("F3"), maxY - minY));
            Log("head", string.Format(CultureInfo.InvariantCulture, "Head bone y {0:0.000}, hair top y {1:0.000} ({2:0.000} above the bone)",
                head.position.y, headTop, headTop - head.position.y));
        }
        finally { UnityEngine.Object.DestroyImmediate(instance); }
    }

    private static void Log(string key, string value) => Debug.Log("OPENBONK_PRESIDENT " + key + ": " + value);
}
#endif
