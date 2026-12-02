using System;
using System.Reflection;
using UnityEngine;

public static class AndroidPerformanceSettingsCheck
{
    public static void Run()
    {
        var type = typeof(AndroidNativeInput).Assembly.GetType("AndroidPerformanceSettings", true);
        var scaled = type.GetMethod("ScaledSize", BindingFlags.Static | BindingFlags.NonPublic);
        var applies = type.GetMethod("UsesLauncherResolution", BindingFlags.Static | BindingFlags.NonPublic);
        var performance = type.GetMethod("PerformanceSize", BindingFlags.Static | BindingFlags.NonPublic);
        Vector2Int Size(int w, int h, int scale, int aspect = 0) => (Vector2Int)scaled.Invoke(null, new object[] { w, h, scale, aspect });
        Vector2Int Effective(Vector2Int size, bool low) => (Vector2Int)performance.Invoke(null, new object[] { size, low });
        void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
        Check(!(bool)applies.Invoke(null, new object[] { 0 }) && !(bool)applies.Invoke(null, new object[] { 25 }), "game default and invalid choices must not override");
        Check((bool)applies.Invoke(null, new object[] { 100 }) && (bool)applies.Invoke(null, new object[] { 50 }), "explicit native and reduced choices must override");
        Check(Size(1080, 1920, 100) == new Vector2Int(1920, 1080), "native portrait normalization");
        Check(Size(1920, 1080, 75) == new Vector2Int(1440, 810), "75 percent");
        Check(Size(1920, 1080, 50) == new Vector2Int(960, 540), "50 percent");
        Check(Size(2401, 1081, 50) == new Vector2Int(1200, 540), "even dimensions");
        Check(Size(2400, 1080, -720) == new Vector2Int(1600, 720), "720p preserves native aspect ratio");
        Check(Size(1080, 1920, -540) == new Vector2Int(960, 540), "540p normalizes orientation");
        Check(Size(1920, 1080, -239) == Vector2Int.zero && Size(1920, 1080, -2161) == Vector2Int.zero, "custom bounds");
        Check(Size(0, 1080, 50) == Vector2Int.zero && Size(1920, 1080, 25) == Vector2Int.zero, "invalid dimensions or scale");
        Check(Size(2400, 1080, -720, 16) == new Vector2Int(1280, 720), "launcher aspect override");
        var normalSize = new Vector2Int(1650, 720);
        Check(Effective(normalSize, true) == new Vector2Int(1100, 480), "performance mode preserves device aspect ratio");
        Check(Effective(normalSize, false) == normalSize, "normal mode restores the selected size");
        var smallerSize = new Vector2Int(640, 360);
        Check(Effective(smallerSize, true) == smallerSize, "performance mode never upscales a custom resolution");
        Debug.Log("AndroidPerformanceSettingsCheck PASS");
    }
}
