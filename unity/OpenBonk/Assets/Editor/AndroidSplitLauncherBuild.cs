#if UNITY_EDITOR
using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEngine;

internal sealed class AndroidSplitLauncherBuild : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 1000;

    // Steam sign-in (JavaSteam). Keep in sync with PROJECT_EDITS in tools/refresh-preserved-runtime.py,
    // which applies the same setup to the preserved Gradle project used for releases.
    private const string SteamDependencies =
        "    // OpenBonk Steam sign-in: JavaSteam plus the runtime pieces it needs on Android.\n" +
        "    implementation 'in.dragonbra:javasteam:1.8.0'\n" +
        "    implementation 'org.jetbrains.kotlinx:kotlinx-coroutines-core:1.10.2'\n" +
        "    implementation 'com.google.protobuf:protobuf-java:4.31.1'\n" +
        "    implementation 'com.squareup.okhttp3:okhttp:5.3.2'\n" +
        "    implementation('com.madgag.spongycastle:prov:1.58.0.0') {\n" +
        "        exclude group: 'junit'\n" +
        "        exclude group: 'org.hamcrest'\n" +
        "    }\n" +
        "    implementation 'com.madgag.spongycastle:core:1.58.0.0'\n" +
        "    implementation 'org.tukaani:xz:1.11'\n" +
        "    implementation 'com.github.luben:zstd-jni:1.5.7-6@aar'\n" +
        "    implementation 'com.google.zxing:core:3.5.3'\n";
    private const string R8Buildscript =
        "// OpenBonk: D8 in AGP 7.3.1 cannot dex JavaSteam and its dependencies (javac 21 MethodParameters).\n" +
        "buildscript {\n    repositories {\n        google()\n        mavenCentral()\n    }\n" +
        "    dependencies {\n        classpath \"com.android.tools:r8:8.2.47\"\n    }\n}\n\n";

    private static void AddSteamSignInBuildSetup(string libraryPath)
    {
        string library = Path.Combine(libraryPath, "build.gradle");
        string text = File.ReadAllText(library);
        const string anchor = "    implementation project('ModPicker.androidlib')\n";
        if (!text.Contains("in.dragonbra:javasteam"))
        {
            int at = text.IndexOf(anchor, System.StringComparison.Ordinal);
            if (at < 0 || text.IndexOf(anchor, at + 1, System.StringComparison.Ordinal) >= 0)
                throw new InvalidDataException("unityLibrary build.gradle has no single ModPicker dependency line");
            File.WriteAllText(library, text.Insert(at + anchor.Length, SteamDependencies));
        }
        string root = Path.GetFullPath(Path.Combine(libraryPath, "../build.gradle"));
        string rootText = File.ReadAllText(root);
        if (!rootText.Contains("com.android.tools:r8:"))
        {
            int at = rootText.IndexOf("plugins {\n", System.StringComparison.Ordinal);
            if (at < 0) throw new InvalidDataException("root build.gradle has no plugins block");
            File.WriteAllText(root, rootText.Insert(at, R8Buildscript));
        }
    }
    public void OnPostGenerateGradleAndroidProject(string path)
    {
        if (!NativeAndroidBuild.SplitLauncherProbeEnabled) return;
        if (System.Environment.GetEnvironmentVariable("OPENBONK_ANDROID_TARGET_SDK") == "35")
        {
            string aapt2 = System.Environment.GetEnvironmentVariable("OPENBONK_AAPT2_OVERRIDE");
            if (string.IsNullOrEmpty(aapt2) || !File.Exists(aapt2) || aapt2.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                throw new InvalidDataException("Android 35 aapt2 override is missing or invalid");
            string properties = Path.GetFullPath(Path.Combine(path, "../gradle.properties"));
            string text = File.ReadAllText(properties);
            const string key = "android.aapt2FromMavenOverride=";
            if (text.Contains(key)) throw new InvalidDataException("Gradle aapt2 override already exists");
            string escaped = aapt2.Replace("\\", "\\\\").Replace(" ", "\\ ").Replace(":", "\\:");
            File.AppendAllText(properties, "\n" + key + escaped + "\n");
            Debug.Log("OpenBonk: configured Android 35 resource tool");
        }
        AddSteamSignInBuildSetup(path);
        string manifestPath = Path.Combine(path, "src/main/AndroidManifest.xml");
        var doc = new XmlDocument(); doc.Load(manifestPath);
        const string android = "http://schemas.android.com/apk/res/android";
        var application = doc.SelectSingleNode("/manifest/application") as XmlElement;
        if (application == null) throw new InvalidDataException("Unity application manifest missing");
        // Branding belongs to the final launcher manifest. Incremental Unity
        // builds can otherwise retain old values in the library manifest.
        application.RemoveAttribute("label", android);
        application.RemoveAttribute("icon", android);
        string launcherManifest = Path.GetFullPath(Path.Combine(path, "../launcher/src/main/AndroidManifest.xml"));
        var launcherDoc = new XmlDocument(); launcherDoc.Load(launcherManifest);
        var launcherApplication = launcherDoc.SelectSingleNode("/manifest/application") as XmlElement;
        if (launcherApplication == null) throw new InvalidDataException("Android launcher application missing");
        Set(launcherApplication, "icon", "@drawable/openbonk_icon", android);
        // Online catalog and user-confirmed package updates.
        // ACCESS_NETWORK_STATE: the Steam Cloud upload job waits for a network connection.
        foreach (string name in new[] { "android.permission.INTERNET", "android.permission.REQUEST_INSTALL_PACKAGES", "android.permission.ACCESS_NETWORK_STATE" })
        {
            var permission = launcherDoc.CreateElement("uses-permission");
            Set(permission, "name", name, android);
            launcherDoc.DocumentElement.InsertBefore(permission, launcherApplication);
        }
        var provider = doc.CreateElement("provider");
        Set(provider, "name", "com.megabonk.launcher.LauncherUpdateProvider", android);
        Set(provider, "authorities", "${applicationId}.openbonk.updates", android);
        Set(provider, "exported", "false", android);
        Set(provider, "grantUriPermissions", "true", android);
        application.AppendChild(provider);
        // Uploads Steam Cloud progress after the game closes (the launcher exits while the game runs).
        var steamSync = doc.CreateElement("service");
        Set(steamSync, "name", "com.megabonk.launcher.LauncherSteamSyncJob", android);
        Set(steamSync, "permission", "android.permission.BIND_JOB_SERVICE", android);
        Set(steamSync, "exported", "false", android);
        application.AppendChild(steamSync);
        launcherDoc.Save(launcherManifest);
        XmlElement unityActivity = null;
        foreach (XmlNode node in application.SelectNodes("activity"))
            if (node is XmlElement element && element.GetAttribute("name", android) == "com.unity3d.player.UnityPlayerGameActivity") unityActivity = element;
        if (unityActivity == null) throw new InvalidDataException("Unity GameActivity missing");
        Set(unityActivity, "name", "com.megabonk.launcher.OpenBonkGameActivity", android);
        // Only the launcher in this app should start Unity. Exporting this
        // activity lets other apps bypass data checks and supply intent extras.
        Set(unityActivity, "exported", "false", android);
        // Unity starts in its own fresh process on every Play. Starting it in the
        // launcher process after the launcher copied and hashed the game data
        // crashed Unity's GC during startup on some devices (issues #35, #52).
        // SplitDataLauncher.GAME_PROCESS must match.
        Set(unityActivity, "process", ":game", android);
        // SAF imports and app-owned runtime files are prepared by the launcher.
        // Unity's automatic storage dialog can pause GameActivity while its
        // accessibility initialization waits on the UI thread, deadlocking startup.
        // Keep declared permissions intact for existing Android installations.
        XmlElement skipPermissions = null;
        foreach (XmlNode node in unityActivity.SelectNodes("meta-data"))
            if (node is XmlElement element && element.GetAttribute("name", android) == "unityplayer.SkipPermissionsDialog")
                skipPermissions = element;
        if (skipPermissions == null)
        {
            skipPermissions = doc.CreateElement("meta-data");
            Set(skipPermissions, "name", "unityplayer.SkipPermissionsDialog", android);
            unityActivity.AppendChild(skipPermissions);
        }
        Set(skipPermissions, "value", "true", android);
        var filters = unityActivity.SelectNodes("intent-filter");
        for (int i = filters.Count - 1; i >= 0; i--)
            if (filters[i].InnerXml.Contains("android.intent.action.MAIN")) unityActivity.RemoveChild(filters[i]);
        var activity = doc.CreateElement("activity");
        Set(activity, "name", "com.megabonk.launcher.SplitDataLauncher", android);
        Set(activity, "exported", "true", android);
        Set(activity, "screenOrientation", "userLandscape", android);
        Set(activity, "theme", "@android:style/Theme.Material.NoActionBar", android);
        var filter = doc.CreateElement("intent-filter");
        var action = doc.CreateElement("action"); Set(action, "name", "android.intent.action.MAIN", android);
        var category = doc.CreateElement("category"); Set(category, "name", "android.intent.category.LAUNCHER", android);
        filter.AppendChild(action); filter.AppendChild(category); activity.AppendChild(filter); application.AppendChild(activity);
        doc.Save(manifestPath);
        Debug.Log("Split-data probe: installed separate Android launcher activity");
    }
    private static void Set(XmlElement element, string name, string value, string ns) => element.SetAttribute(name, ns, value);
}
#endif
