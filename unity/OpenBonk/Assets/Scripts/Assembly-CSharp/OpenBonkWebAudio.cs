#if UNITY_WEBGL && !UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

// WebGL has no AudioMixer DSP backend. Keep each source's authored/dynamic
// gain, then apply category gains once, without accumulating multipliers.
[DefaultExecutionOrder(32000)]
public sealed class OpenBonkWebAudio : MonoBehaviour
{
    sealed class SourceState
    {
        public AudioSource source;
        public float baseline, applied;
        public string group;
    }
    readonly Dictionary<AudioSource, SourceState> sources = new Dictionary<AudioSource, SourceState>();
    readonly List<AudioSource> dead = new List<AudioSource>();
    float nextScan, nextSave;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        var obj = new GameObject("OpenBonk Web Audio");
        DontDestroyOnLoad(obj); obj.AddComponent<OpenBonkWebAudio>();
    }
    void LateUpdate()
    {
        var audio = SaveManager.Instance?.config?.cfAudioSettings;
        if (audio == null) return;
        AudioListener.volume = Mathf.Clamp01(audio.master_volume);
        if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + .25f;
            foreach (var source in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
                if (!sources.ContainsKey(source)) sources.Add(source, new SourceState {
                    source = source, baseline = source.volume, applied = source.volume,
                    group = source.outputAudioMixerGroup == null ? "" : source.outputAudioMixerGroup.name
                });
        }
        dead.Clear();
        foreach (var pair in sources)
        {
            var state = pair.Value; var source = state.source;
            if (source == null) { dead.Add(pair.Key); continue; }
            if (!Mathf.Approximately(source.volume, state.applied)) state.baseline = source.volume;
            float gain;
            switch (state.group) {
                case "Music": gain = audio.music; break;
                case "UI": gain = audio.ui; break;
                case "GameAmbience": gain = audio.ambience; break;
                default: gain = audio.game_sfx; break;
            }
            state.applied = Mathf.Clamp01(state.baseline * Mathf.Clamp01(gain));
            source.volume = state.applied;
        }
        foreach (var source in dead) sources.Remove(source);
        if (Time.unscaledTime >= nextSave) { nextSave = Time.unscaledTime + .5f; OpenBonkWebSettings.Flush(); }
    }
    void OnApplicationFocus(bool focused) { if (!focused) OpenBonkWebSettings.Flush(); }
    void OnApplicationPause(bool paused) { if (paused) OpenBonkWebSettings.Flush(); }
}
#endif
