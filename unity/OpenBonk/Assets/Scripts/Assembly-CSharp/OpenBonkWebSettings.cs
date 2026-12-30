#if UNITY_WEBGL
using System;
using Newtonsoft.Json;
using UnityEngine;
using Assets.Scripts.Settings___Saves.SaveFiles;

public static class OpenBonkWebSettings
{
    const string Prefix = "OpenBonk.Web.Settings.v1.";
    public static bool Dirty;
    public static void Restore(CFSettings category)
    {
        string key = Prefix + category.GetType().Name;
        if (!PlayerPrefs.HasKey(key))
        {
#if !UNITY_EDITOR
            if (OpenBonkWebTouch.Enabled && category is CFVideoSettings video)
            {
                video.web_graphics_quality = 0; video.grass_quality = 0;
                video.shadow_quality = 0; video.anti_aliasing = 0;
                video.soft_particles = 0; video.bloom = 0; video.ambient_occlusion = 0;
                video.motion_blur = 0; video.fps_limit = 30;
            }
#endif
            return;
        }
        try { JsonConvert.PopulateObject(PlayerPrefs.GetString(key), category, new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.None }); }
        catch (Exception) { Debug.LogWarning("Web settings could not be read; keeping game defaults."); }
    }
    public static void Store(CFSettings category)
    {
        PlayerPrefs.SetString(Prefix + category.GetType().Name, JsonConvert.SerializeObject(category));
        Dirty = true;
    }
    public static void Forget(CFSettings category) { PlayerPrefs.DeleteKey(Prefix + category.GetType().Name); Dirty = true; }
    public static void Flush() { if (Dirty) { PlayerPrefs.Save(); Dirty = false; } }

    public static void Quality(int level)
    {
        var current = CurrentSettings.Instance;
        var video = SaveManager.Instance?.config?.cfVideoSettings;
        if (current == null || video == null) return;
        level = Mathf.Clamp(level, 0, 2);
        current.BetterUpdateCfSettings("grass_quality", level, video);
        current.BetterUpdateCfSettings("shadow_quality", level, video);
        current.BetterUpdateCfSettings("shadow_resolution", level, video);
        current.BetterUpdateCfSettings("anti_aliasing", level == 0 ? 0 : 1, video);
        current.BetterUpdateCfSettings("soft_particles", level == 0 ? 0 : 1, video);
        current.BetterUpdateCfSettings("bloom", level, video);
        current.BetterUpdateCfSettings("ambient_occlusion", level == 2 ? 1 : 0, video);
        current.BetterUpdateCfSettings("motion_blur", 0, video);
        if (Settings.Instance != null) Settings.Instance.RefreshSettings();
    }
}
#endif
