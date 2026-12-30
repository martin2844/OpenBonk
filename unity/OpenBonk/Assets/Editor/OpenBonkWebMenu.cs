using System;
using System.IO;
using UnityEditor;

public static class OpenBonkWebMenu
{
    [MenuItem("OpenBonk/Build local experimental WebGL")]
    public static void BuildLocal()
    {
        BuildLocalProfile(false);
    }

    [MenuItem("OpenBonk/Build local WebGL Release")]
    public static void BuildRelease()
    {
        BuildLocalProfile(true);
    }

    private static void BuildLocalProfile(bool release)
    {
        var project = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, ".."));
        var output = Path.Combine(Directory.GetParent(project).FullName,
            "openbonk-web-build-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        var previous = Environment.GetEnvironmentVariable("OPENBONK_WEB_OUTPUT");
        try
        {
            Environment.SetEnvironmentVariable("OPENBONK_WEB_OUTPUT", output);
            OpenBonkWebBuild.BuildProfile(release);
        }
        finally { Environment.SetEnvironmentVariable("OPENBONK_WEB_OUTPUT", previous); }
    }
}
