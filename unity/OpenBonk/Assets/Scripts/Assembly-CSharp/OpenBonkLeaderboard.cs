#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Assets.Scripts.Managers;
using Assets.Scripts.Saves___Serialization.Progression.Stats;
using UnityEngine;
using UnityEngine.Networking;

// Best-effort run submission for the public OpenBonk leaderboard. The server
// is intentionally unauthenticated; this only reports the local name and the
// kill count at the end of a run.
internal sealed class OpenBonkLeaderboard : MonoBehaviour
{
    private const string BaseUrl = "https://openbonk-leaderboard.vercel.app";
    private const string NameKey = "openbonk.player_name";
    private const int MaxNameLength = 24;
    private const int QueueLifetimeSeconds = 48 * 60 * 60;
    private const int MaxRetryDelaySeconds = 60 * 60;
    private const string QueuePreferences = "openbonk_leaderboard";
    private const string QueueKey = "pending_scores";

    private bool runActive;
    private bool submitted;
    private float runStartedAt;
    private readonly ScoreQueue queue = new ScoreQueue();
    private readonly System.Random retryRandom = new System.Random();
    private bool queueLoaded;
    private bool queueDirty;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        var root = new GameObject("OpenBonk leaderboard");
        DontDestroyOnLoad(root);
        root.AddComponent<OpenBonkLeaderboard>();
    }

    private void Awake()
    {
        PlayerName();
        GameManager.A_RunStarted += OnRunStarted;
        GameManager.A_GameOver += OnGameOver;
        StartCoroutine(SendQueuedScores());
    }

    private void OnDestroy()
    {
        GameManager.A_RunStarted -= OnRunStarted;
        GameManager.A_GameOver -= OnGameOver;
    }

    private void OnRunStarted()
    {
        runActive = true;
        submitted = false;
        runStartedAt = Time.realtimeSinceStartup;
    }

    private void OnGameOver()
    {
        if (!runActive || submitted) return;
        runActive = false;
        submitted = true;
        int score = RunStats.GetStat(EMyStat.kills);
        if (score <= 0) return;
        int duration = Mathf.Max(1, Mathf.RoundToInt(Time.realtimeSinceStartup - runStartedAt));
        string map = MapId();
        string character = CharacterId();
        bool mods = ModsEnabled();
        string name = PlayerName();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        foreach (string board in new[] { "kills", "kills_weekly" })
        {
            queue.items.Add(new PendingScore
            {
                payload = new ScoreRequest
                {
                    submissionId = Guid.NewGuid().ToString("N"),
                    board = board,
                    name = name,
                    score = score,
                    duration = duration,
                    version = Application.version,
                    map = map,
                    character = character,
                    mods = mods
                },
                expiresAt = now + QueueLifetimeSeconds,
                nextAttemptAt = now
            });
        }
        queueDirty = true;
        SaveQueue();
    }

    // Vanilla content is sent by enum name; mod content by its stable
    // "package:id", since mod enum values are hashes.
    private static string CharacterId()
    {
        var id = CharacterMenu.selectedCharacter;
        try
        {
            if (DataManager.Instance != null && DataManager.Instance.TryGetCharacterData(id, out var data) &&
                data is OpenBonkExternalCharacterData external && !string.IsNullOrEmpty(external.externalId))
                return external.externalId;
        }
        catch (Exception e)
        {
            Debug.LogWarning("OpenBonk leaderboard character: " + e.GetType().Name);
        }
        return Enum.IsDefined(typeof(ECharacter), id) ? id.ToString() : "";
    }

    private static string MapId()
    {
        var map = MapController.currentMap;
        if (map == null) return "";
        if (map is OpenBonkExternalMapData external && !string.IsNullOrEmpty(external.externalId)) return external.externalId;
        return map.eMap.ToString();
    }

    private static bool ModsEnabled()
    {
        try
        {
            string root = Path.Combine(Application.persistentDataPath, "Mods");
            if (Directory.Exists(root))
            {
                using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                using var prefs = activity.Call<AndroidJavaObject>("getSharedPreferences", "megabonk_mod_state", 0);
                foreach (string folder in Directory.GetDirectories(root))
                    if (prefs.Call<bool>("getBoolean", Path.GetFileName(folder), false)) return true;
            }
            return AndroidLuaMods.ListMods().Exists(mod => mod.enabled);
        }
        catch (Exception e)
        {
            Debug.LogWarning("OpenBonk leaderboard mods: " + e.GetType().Name);
            return false;
        }
    }

    private static AndroidJavaObject ScorePreferences()
    {
        using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
        return activity.Call<AndroidJavaObject>("getSharedPreferences", QueuePreferences, 0);
    }

    private bool LoadQueue()
    {
        if (queueLoaded) return true;
        try
        {
            using var prefs = ScorePreferences();
            string stored = prefs.Call<string>("getString", QueueKey, "");
            if (!string.IsNullOrEmpty(stored))
            {
                try
                {
                    var previous = JsonUtility.FromJson<ScoreQueue>(stored);
                    if (previous?.items != null) queue.items.AddRange(previous.items);
                }
                catch (ArgumentException)
                {
                    queueDirty = true;
                    Debug.LogWarning("OpenBonk leaderboard queue data could not be read");
                }
            }
            queueLoaded = true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("OpenBonk leaderboard queue load: " + e.GetType().Name);
        }
        return queueLoaded;
    }

    private void SaveQueue()
    {
        if (!queueDirty || !LoadQueue()) return;
        try
        {
            using var prefs = ScorePreferences();
            using var editor = prefs.Call<AndroidJavaObject>("edit");
            using var update = editor.Call<AndroidJavaObject>("putString", QueueKey, JsonUtility.ToJson(queue));
            // Persist before the request can be sent or Android can kill the game process.
            queueDirty = !editor.Call<bool>("commit");
            if (queueDirty) Debug.LogWarning("OpenBonk leaderboard queue could not be saved");
        }
        catch (Exception e)
        {
            Debug.LogWarning("OpenBonk leaderboard queue save: " + e.GetType().Name);
        }
    }

    private IEnumerator SendQueuedScores()
    {
        var idle = new WaitForSecondsRealtime(1f);
        while (true)
        {
            if (!LoadQueue())
            {
                yield return idle;
                continue;
            }

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            int expired = queue.items.RemoveAll(item => item == null || item.payload == null || item.expiresAt <= now);
            queueDirty |= expired != 0;
            SaveQueue();
            if (queueDirty)
            {
                yield return idle;
                continue;
            }
            PendingScore due = null;
            foreach (var item in queue.items)
                if (item.nextAttemptAt <= now && (due == null || item.nextAttemptAt < due.nextAttemptAt))
                    due = item;

            if (due == null) yield return idle;
            else yield return Send(due);
        }
    }

    private IEnumerator Send(PendingScore pending)
    {
        using var request = new UnityWebRequest(BaseUrl + "/api/v1/scores", "POST");
        request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(pending.payload)));
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        request.timeout = 10;
        yield return request.SendWebRequest();

        long status = request.responseCode;
        bool accepted = request.result == UnityWebRequest.Result.Success && Acknowledged(request.downloadHandler.text);
        if (accepted)
        {
            queue.items.Remove(pending);
        }
        else if (status >= 400 && status < 500 && status != 408 && status != 425 && status != 429)
        {
            queue.items.Remove(pending);
            Debug.LogWarning("OpenBonk leaderboard rejected " + pending.payload.board + " score (HTTP " + status + ")");
        }
        else
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            int delay = Math.Min(MaxRetryDelaySeconds, 5 << Math.Min(pending.failures, 10));
            delay = retryRandom.Next(delay * 4 / 5, delay + 1);
            if (int.TryParse(request.GetResponseHeader("Retry-After"), out int retryAfter))
                delay = Math.Max(delay, retryAfter);
            pending.nextAttemptAt = Math.Min(pending.expiresAt, now + delay);
            pending.failures = Math.Min(pending.failures + 1, 10);
        }
        queueDirty = true;
        SaveQueue();
    }

    private static bool Acknowledged(string response)
    {
        try { return JsonUtility.FromJson<ScoreAcknowledgment>(response)?.ok == true; }
        catch (ArgumentException) { return false; }
    }

    private static string PlayerName()
    {
        try
        {
            using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
            using var intent = activity.Call<AndroidJavaObject>("getIntent");
            string fromLauncher = intent.Call<string>("getStringExtra", "openbonk_player_name");
            if (!string.IsNullOrWhiteSpace(fromLauncher))
                PlayerPrefs.SetString(NameKey, fromLauncher.Trim());
        }
        catch (Exception e)
        {
            Debug.LogWarning("OpenBonk leaderboard name: " + e.GetType().Name);
        }
        string stored = PlayerPrefs.GetString(NameKey, "Player").Trim();
        if (string.IsNullOrEmpty(stored)) stored = "Player";
        return stored.Length > MaxNameLength ? stored.Substring(0, MaxNameLength) : stored;
    }

    [Serializable]
    private sealed class ScoreRequest
    {
        public string submissionId;
        public string board;
        public string name;
        public int score;
        public int duration;
        public string version;
        public string map;
        public string character;
        public bool mods;
    }

    [Serializable]
    private sealed class ScoreAcknowledgment
    {
        public bool ok;
    }

    [Serializable]
    private sealed class PendingScore
    {
        public ScoreRequest payload;
        public long expiresAt;
        public long nextAttemptAt;
        public int failures;
    }

    [Serializable]
    private sealed class ScoreQueue
    {
        public List<PendingScore> items = new List<PendingScore>();
    }
}
#endif
