using System;
using System.Collections.Generic;
using System.IO;
using Assets.Scripts.Managers;
using Assets.Scripts.Game.Other;
using Assets.Scripts.Utility;
using Assets.Scripts._Data.MapsAndStages;
using UnityEngine;
using UnityEngine.SceneManagement;

// Owns one search across scene reloads. A scanner-initiated restart is the only
// new-run event allowed to retain the session. No worker threads touch Unity.
public sealed class OpenBonkMapScannerRuntime : MonoBehaviour
{
    public static OpenBonkMapScannerRuntime Instance { get; private set; }
    public OpenBonkMapScanner.Settings Settings = new OpenBonkMapScanner.Settings();
    public enum Phase { Idle, Waiting, Evaluating, Restarting, Suspended, Matched, Error }
    public Phase State { get; private set; }
    public bool Searching => State == Phase.Waiting || State == Phase.Evaluating || State == Phase.Restarting;
    // Only the scanner's supported, active search may bypass presentation delays.
    public static bool FastSearch => OpenBonkMapScanner.Enabled && Instance != null && Instance.Searching && Instance.Supported;
    public string Message = "Ready";
    public OpenBonkMapScanner.Result Last;
    public readonly List<string> History = new List<string>();
    public int Attempts, Restarts, Matches;
    public float Best, Elapsed;
    public int Revision;
    public OpenBonkMapScanner.Limits Limits { get; private set; }
    public bool CanSearch(out string error) => Limits != null ? Limits.Allows(Settings,out error) : Settings.CanSearch(out error);
    public string SearchBlockReason()
    {
        if(!OpenBonkMapScanner.Enabled)return "Enable Map Scanner in the launcher before starting a search.";
        if(!Supported)return "Searching requires the first stage of Forest or Desert.";
        if(!Ready)return "The map is still loading or the run has ended. Wait for the starting map before searching.";
        if(!CanSearch(out string error))return error;
        return null;
    }
    private int generation, captured = -1, completeFrame = -1;
    private float deadline, stableSince;
    private int restartFrame;
    private string signature;
    private int[] snapshot;
    private bool ownRestart, holdAfterLoading, ownedPause;
    private RunConfig searchConfig;
    private string[] controllers;
    private string SettingsPath => Path.Combine(Application.persistentDataPath, "map-scanner-settings.json");
    public bool Supported => MapController.currentMap != null && !(MapController.currentMap is OpenBonkExternalMapData) &&
        (MapController.currentMap.eMap == EMap.Forest || MapController.currentMap.eMap == EMap.Desert) && MapController.IsFirstStage() && !MapController.IsFinalBossStage();
    public bool Ready => captured == generation && snapshot != null && GameManager.Instance != null && GameManager.Instance.IsPlaying() && !GameManager.Instance.isGameOver && !GameManager.Instance.cutscene && !MapGenerationController.isGenerating;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        if (Instance != null) return;
        var root = new GameObject("OpenBonk map scanner"); DontDestroyOnLoad(root);
        root.AddComponent<OpenBonkMapScannerRuntime>(); root.AddComponent<OpenBonkMapScannerUi>();
    }
    private void Awake()
    {
        Instance = this;
        try { if (File.Exists(SettingsPath) && new FileInfo(SettingsPath).Length <= 32768) {
            var settings = JsonUtility.FromJson<OpenBonkMapScanner.Settings>(File.ReadAllText(SettingsPath));
            if (settings != null && settings.Valid(out _)) Settings = settings;
        } } catch (Exception e) { Debug.LogWarning("Map Scanner settings: " + e.Message); }
        MapGenerationController.A_PreGeneration += BeforeGeneration;
        MapGenerationController.A_GenerationComplete += GenerationComplete;
        MapController.A_NewRunStarted += NewRun;
        SceneManager.sceneLoaded += SceneLoaded;
        controllers = Input.GetJoystickNames();
    }
    public bool Save()
    {
        if (!Settings.Valid(out string error)) { Message = error; Revision++; return false; }
        try { File.WriteAllText(SettingsPath + ".tmp", JsonUtility.ToJson(Settings, true));
            if (File.Exists(SettingsPath)) File.Replace(SettingsPath + ".tmp", SettingsPath, null);
            else File.Move(SettingsPath + ".tmp", SettingsPath);
            return true;
        } catch (Exception e) { Message = "Cannot save settings: " + e.Message; Revision++; return false; }
    }
    private void BeforeGeneration() { generation++; captured = -1; completeFrame = -1; snapshot = null; signature = null; Limits = null; }
    private void GenerationComplete() { completeFrame = Time.frameCount; stableSince = Time.unscaledTime; }
    private void NewRun()
    {
        if (ownRestart) return;
        State = Phase.Idle; Message = "Ready"; holdAfterLoading = false; ownedPause = false; Last = null; Revision++;
    }
    private void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Searching && (MapController.runConfig != searchConfig || scene.name == "MainMenu")) Stop("Search cancelled");
        if (scene.name == "MainMenu") { holdAfterLoading = false; ownedPause = false; }
    }
    public bool StartSearch(bool skipCurrent = false)
    {
        string blocked=SearchBlockReason();
        if(blocked!=null){Message=blocked;Revision++;return false;}
        if(!Save())return false;
        Attempts = Restarts = Matches = 0; Best = float.MinValue; Elapsed = 0; History.Clear();
        searchConfig = MapController.runConfig; holdAfterLoading = false; controllers = Input.GetJoystickNames();
        deadline = Time.unscaledTime + 60;
        State = skipCurrent ? Phase.Restarting : Phase.Evaluating;
        restartFrame = Time.frameCount + 1; Message = "Searching"; Revision++;
        return true;
    }
    public void Stop(string reason = "Stopped")
    {
        bool wasSearching = Searching;
        State = Phase.Suspended; Message = reason; Revision++;
        if (wasSearching) { holdAfterLoading = true; Hold(); }
    }
    public void Play()
    {
        State = Phase.Idle; holdAfterLoading = false; Message = "Ready";
        var pause = UiManager.Instance != null ? UiManager.Instance.pause : null;
        if (pause != null && pause.IsPaused()) pause.Resume();
        if (ownedPause) MyTime.Unpause();
        ownedPause = false; Revision++;
    }
    private void Hold()
    {
        if (!Ready) return;
        var pause = UiManager.Instance != null ? UiManager.Instance.pause : null;
        if (pause != null && !pause.IsPaused()) pause.Pause();
        if (!MyTime.paused) { MyTime.Pause(); ownedPause = true; }
        holdAfterLoading = false;
    }
    private void Update()
    {
        if (!OpenBonkMapScanner.Enabled) { if (Searching) Stop("Mod disabled"); return; }
        if (completeFrame >= 0 && captured != generation && Time.frameCount > completeFrame + 2 && !MapGenerationController.isGenerating)
        {
            var counts = new int[6];
            for (int i = 0; i < counts.Length; i++) if (InteractablesStatus.interactablesByName.TryGetValue(OpenBonkMapScanner.Keys[i], out var value)) counts[i] = Math.Max(0, value.numTotal);
            string current = string.Join(",", counts);
            if (current != signature) { signature = current; stableSince = Time.unscaledTime; }
            // No dictionary means registration is not ready, rather than a zero-map.
            if (InteractablesStatus.interactablesByName.Count > 0 && (FastSearch || Time.unscaledTime - stableSince >= .15f)) { snapshot = counts; captured = generation; Limits = Supported ? OpenBonkMapScannerLimits.Read() : null; Revision++; }
        }
        if (holdAfterLoading) Hold();
        if (!Searching) return;
        if (GameManager.Instance != null && GameManager.Instance.isGameOver) { Stop("Run ended"); return; }
        Elapsed += Time.unscaledDeltaTime;
        var nowControllers = Input.GetJoystickNames();
        int oldCount = Array.FindAll(controllers, x => !string.IsNullOrEmpty(x)).Length;
        int newCount = Array.FindAll(nowControllers, x => !string.IsNullOrEmpty(x)).Length;
        controllers = nowControllers;
        if (newCount < oldCount) { Stop("Controller disconnected"); return; }
        if (Time.unscaledTime > deadline) { Stop("Map loading timed out"); State = Phase.Error; return; }
        if (MapController.runConfig != searchConfig || (Ready && !Supported)) { Stop("Run changed"); return; }
        if (!Ready) return;
        if (State == Phase.Waiting) State = Phase.Evaluating;
        if (State == Phase.Evaluating)
        {
            Hold();
            try { Last = OpenBonkMapScanner.Evaluate(Settings, snapshot); }
            catch (Exception e) { Stop(e.Message); State = Phase.Error; return; }
            Attempts++; Best = Mathf.Max(Best, Last.score);
            History.Insert(0, $"#{Attempts}  {Last.score:0.##}  {Last.reason}"); if (History.Count > 20) History.RemoveAt(20);
            Debug.Log($"Map Scanner evaluated #{Attempts}: {string.Join(",", snapshot)} score={Last.score} match={Last.matched}");
            if (Last.matched) { Matches++; State = Phase.Matched; Message = "Matching map found"; Revision++; return; }
            if (Attempts >= Settings.attemptLimit) { Stop("Attempt limit reached"); return; }
            State = Phase.Restarting; restartFrame = Time.frameCount + 1; Message = Last.reason; Revision++;
        }
        if (State == Phase.Restarting && Time.frameCount >= restartFrame)
        {
            State = Phase.Waiting; captured = -1; completeFrame = -1; snapshot = null;
            Restarts++; deadline = Time.unscaledTime + 60; ownRestart = true;
            try {
                var pause = UiManager.Instance != null ? UiManager.Instance.pause : null;
                if (pause != null && pause.IsPaused()) pause.Resume();
                if (ownedPause) MyTime.Unpause(); ownedPause = false;
                MapController.RestartRun();
            } catch (Exception e) { Stop("Restart failed: " + e.Message); State = Phase.Error; }
            finally { ownRestart = false; }
            Revision++;
        }
    }
    public int[] Counts => snapshot == null ? null : (int[])snapshot.Clone();
    private void OnApplicationPause(bool paused) { if (paused && Searching) Stop("App backgrounded"); }
    private void OnApplicationFocus(bool focused) { if (!focused && Searching) Stop("App lost focus"); }
    private void OnDestroy()
    {
        MapGenerationController.A_PreGeneration -= BeforeGeneration;
        MapGenerationController.A_GenerationComplete -= GenerationComplete;
        MapController.A_NewRunStarted -= NewRun; SceneManager.sceneLoaded -= SceneLoaded;
        if (Instance == this) Instance = null;
    }
}
