#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Collections;
using Assets.Scripts.Managers;
using Assets.Scripts.Utility;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

// Explicit isolated-device QA only. Never activates in a published package.
internal sealed class AndroidMapScannerProbe : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Application.identifier != "com.openbonk.mapscannertest") return;
        using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
        using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
        {
            if (!intent.Call<bool>("getBooleanExtra", "openbonk_scanner_probe", false)) return;
        }
        var root = new GameObject("Map scanner device checks"); DontDestroyOnLoad(root); root.AddComponent<AndroidMapScannerProbe>();
    }
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception("MapScannerProbe FAIL: " + message);
        Debug.Log("MapScannerProbe PASS: " + message);
    }
    private static IEnumerator Wait(Func<bool> ready, string label, float seconds = 90)
    {
        float end = Time.realtimeSinceStartup + seconds;
        while (!ready() && Time.realtimeSinceStartup < end) yield return null;
        Check(ready(), label);
    }
    private static Button UiButton(OpenBonkMapScannerUi ui,string label)
    {
        foreach(var button in ui.GetComponentsInChildren<Button>())
            if(button.GetComponentInChildren<TextMeshProUGUI>()?.text==label)return button;
        throw new Exception("Missing scanner button: "+label);
    }
    private IEnumerator Start()
    {
        yield return Wait(() => FindObjectOfType<MainMenu>()?.mapSelectionUi?.runConfig != null, "main menu ready");
        Check(OpenBonkMapScanner.Enabled, "installed mod is enabled through launcher");
        var menu = FindObjectOfType<MainMenu>(); menu.mapSelectionUi.StartMap();
        var run = OpenBonkMapScannerRuntime.Instance;
        yield return Wait(() => run.Ready, "first map ready");
        var original = run.Settings;
        try
        {
            Check(run.Supported, "supported starting stage");
            // Validate snapshot counts against live, active interactables.
            var actual = new int[6];
            foreach (var item in FindObjectsOfType<BaseInteractable>())
                if (item.ShowInDebug()) for (int i = 0; i < actual.Length; i++)
                    if (item.GetDebugName() == OpenBonkMapScanner.Keys[i]) actual[i]++;
            var counts = run.Counts;
            for (int i = 0; i < actual.Length; i++) Check(actual[i] == counts[i], "spawn count " + OpenBonkMapScanner.Keys[i] + "=" + counts[i]);
            var config = MapController.runConfig;
            run.Settings = new OpenBonkMapScanner.Settings();run.Settings.targets[0].minimum[0]=0;
            UiManager.Instance.pause.Pause();
            var scannerUi=FindObjectOfType<OpenBonkMapScannerUi>();scannerUi.Show();
            yield return new WaitForSecondsRealtime(.3f);
            var plus=UiButton(scannerUi,"+");var beforeButtons=scannerUi.GetComponentsInChildren<Button>();
            EventSystem.current.SetSelectedGameObject(plus.gameObject);
            plus.onClick.Invoke();yield return null;
            var afterButtons=scannerUi.GetComponentsInChildren<Button>();
            Check(run.Settings.targets[0].minimum[0]==1,"stepper updates value");
            Check(beforeButtons.Length==afterButtons.Length,"stepper keeps button count");
            for(int i=0;i<beforeButtons.Length;i++)Check(beforeButtons[i]==afterButtons[i],"stepper preserves button "+i);
            Check(EventSystem.current.currentSelectedGameObject==plus.gameObject,"stepper preserves focus");
            run.Settings.targets[0].minimum[1]=9;run.Settings.targets[0].minimum[2]=9;
            UiButton(scannerUi,"Search maps").onClick.Invoke();yield return null;
            Check(GameObject.Find("Scanner feedback")!=null&&!run.Searching,"invalid search opens feedback dialog");
            bool explanation=false;
            foreach(var label in scannerUi.GetComponentsInChildren<TextMeshProUGUI>())if(label.text.Contains("18 shrine slots"))explanation=true;
            Check(explanation,"dialog explains impossible shrine combination");
            UiButton(scannerUi,"Got it").onClick.Invoke();yield return null;
            Check(GameObject.Find("Scanner feedback")==null,"feedback dismisses");
            run.Settings = new OpenBonkMapScanner.Settings(); run.Settings.targets[0].minimum[0] = 100; run.Settings.attemptLimit = 6;
            Check(run.Limits != null && run.Limits.maximum[0] == 2 && run.Limits.shrineSlots == 14, "map limits read from generation data");
            Check(!run.StartSearch(), "impossible microwave target rejected");
            run.Settings.targets[0].minimum[0] = 0;
            run.Settings.targets[0].minimum[1] = 9;
            Check(run.CanSearch(out _), "nine moais allowed");
            run.Settings.targets[0].minimum[2] = 9;
            Check(!run.StartSearch(), "impossible shared shrine budget rejected");
            run.Settings.targets[0].minimum[2] = 0;
            run.Settings.targets[0].minimum[1] = 14; // Feasible, vanishingly rare fixture.
            float benchmarkStart = Time.realtimeSinceStartup;
            Check(run.StartSearch(), "impossible search starts");
            yield return Wait(() => !run.Searching, "attempt limit stops", 150);
            Check(run.Attempts == 6 && run.Restarts == 5 && MyTime.paused, "six evaluations, five restarts, paused");
            Debug.Log($"MapScannerProbe BENCHMARK: five generated maps in {Time.realtimeSinceStartup - benchmarkStart:0.000}s");
            var regenerated = new int[6];
            foreach (var item in FindObjectsOfType<BaseInteractable>())
                if (item.ShowInDebug()) for (int i = 0; i < regenerated.Length; i++)
                    if (item.GetDebugName() == OpenBonkMapScanner.Keys[i]) regenerated[i]++;
            var regeneratedCounts = run.Counts;
            for (int i = 0; i < regenerated.Length; i++) Check(regenerated[i] == regeneratedCounts[i], "fast spawn count " + OpenBonkMapScanner.Keys[i] + "=" + regeneratedCounts[i]);
            Check(MapController.runConfig == config, "run configuration preserved");
            run.Settings.targets[0].minimum[1] = 0;
            Check(run.StartSearch(), "match current map starts");
            yield return Wait(() => !run.Searching, "current map match");
            Check(run.State == OpenBonkMapScannerRuntime.Phase.Matched && run.Restarts == 0 && MyTime.paused, "match stops before restarting");
            float timer = MyTime.runTimer; yield return new WaitForSecondsRealtime(2);
            Check(MyTime.paused && MyTime.runTimer == timer, "matched run stays paused");
            FindObjectOfType<OpenBonkMapScannerUi>().Show();
            yield return new WaitForSecondsRealtime(1);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.persistentDataPath, "scanner-match.png"));
            Check(run.StartSearch(true), "skip current map starts");
            yield return Wait(() => !run.Searching, "skip current map matches", 90);
            Check(run.Restarts == 1 && run.Attempts == 1 && MyTime.paused, "skip performs exactly one restart");
            Check(run.StartSearch(true), "cancellation fixture starts");
            yield return Wait(() => run.State == OpenBonkMapScannerRuntime.Phase.Waiting, "restart in flight");
            run.Stop("Probe cancellation");
            yield return Wait(() => run.Ready && MyTime.paused, "cancelled load finishes paused", 90);
            yield return new WaitForSecondsRealtime(2);
            Check(!run.Searching && run.Restarts == 1 && run.Attempts == 0, "cancellation cannot queue another restart");
            run.Play(); yield return null;
            Check(!MyTime.paused && !run.Searching, "play resumes without automation");
            Debug.Log("MapScannerProbe ALL PASS");
        }
        finally { run.Settings = original; run.Save(); }
    }
}
#endif
