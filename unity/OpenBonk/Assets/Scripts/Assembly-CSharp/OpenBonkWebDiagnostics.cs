#if UNITY_WEBGL && DEVELOPMENT_BUILD
using UnityEngine;

// Local-only diagnostic display. Does not write or transmit game/profile data.
public sealed class OpenBonkWebDiagnostics : MonoBehaviour
{
    string firstError;
    Vector2 scroll;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        var go = new GameObject("Local Web Diagnostics");
        DontDestroyOnLoad(go);
        go.AddComponent<OpenBonkWebDiagnostics>();
    }
    void OnEnable() { Application.logMessageReceived += Capture; }
    void OnDisable() { Application.logMessageReceived -= Capture; }
    void Capture(string message, string stack, LogType type)
    {
        if (firstError != null || (type != LogType.Exception && type != LogType.Error)) return;
        firstError = message + "\n" + stack;
        if (firstError.Length > 10000) firstError = firstError.Substring(0, 10000);
    }
    void OnGUI()
    {
        if (firstError == null) return;
        GUILayout.BeginArea(new Rect(12, 12, Mathf.Max(200, Screen.width - 24), Mathf.Min(420, Screen.height - 24)), GUI.skin.box);
        GUILayout.Label("OpenBonk: primer error local (diagnostico)");
        scroll = GUILayout.BeginScrollView(scroll);
        GUILayout.TextArea(firstError);
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }
}
#endif
