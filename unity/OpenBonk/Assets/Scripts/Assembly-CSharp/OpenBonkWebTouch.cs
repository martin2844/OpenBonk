#if UNITY_WEBGL && !UNITY_EDITOR
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Assets.Scripts.Actors.Player;
using Assets.Scripts.Utility;
using UnityEngine;

// Browser touch adapter: shares the existing action queue with Android, but
// never loads Java/launcher dependencies. One owner per finger and control.
[DefaultExecutionOrder(-31000)]
public sealed class OpenBonkWebTouch : MonoBehaviour
{
    [DllImport("__Internal")] static extern int OpenBonkHasTouchScreen();
    public static bool Enabled { get; private set; }
    public static Vector2 CameraDelta { get; private set; }
    static readonly string[] Actions = { "Jump", "Slide", "Interact", "Aim", "MapOverlay", "Pause" };
    static readonly string[] Labels = { "Saltar", "Deslizar", "Usar", "Apuntar", "Mapa", "Pausa" };
    readonly Dictionary<int, int> owners = new Dictionary<int, int>();
    readonly HashSet<int> seen = new HashSet<int>();
    readonly List<int> ended = new List<int>();
    readonly Rect[] buttons = new Rect[6];
    Vector2 stickCenter;
    float radius;
    bool visible, focused = true, paused, ownsSimulation, oldSimulation;
    int width, height;
    GUIStyle style;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        Enabled = OpenBonkHasTouchScreen() != 0;
        if (!Enabled) return;
        var root = new GameObject("OpenBonk Web Touch");
        DontDestroyOnLoad(root); root.AddComponent<OpenBonkWebTouch>();
    }
    bool CanPlay()
    {
        return focused && !paused && Screen.width > Screen.height && !MyTime.paused &&
            !OpenBonkWebBindings.Suppressed && !WindowManager.HasOpenWindow() && !PlayerInput.IsConsoleOpen() &&
            GameManager.Instance != null && GameManager.Instance.IsPlaying() && !GameManager.Instance.cutscene &&
            MyPlayer.Instance != null && MyPlayer.Instance.hasStarted && !MyPlayer.Instance.IsDead();
    }
    void Update()
    {
        CameraDelta = Vector2.zero;
        if (width != Screen.width || height != Screen.height)
        {
            Clear(); Layout();
        }
        bool show = CanPlay();
        if (visible != show)
        {
            Clear(); visible = show;
            if (show) { oldSimulation = Input.simulateMouseWithTouches; Input.simulateMouseWithTouches = false; ownsSimulation = true; }
            else RestoreSimulation();
        }
        if (!visible) { AndroidTouchInput.Sample(); return; }
        seen.Clear();
        for (int i = 0; i < Input.touchCount; i++)
        {
            var touch = Input.GetTouch(i); int id = touch.fingerId; seen.Add(id);
            Vector2 point = new Vector2(touch.position.x, Screen.height - touch.position.y);
            if (touch.phase == TouchPhase.Began)
            {
                int control = -1;
                for (int b = 0; b < buttons.Length; b++) if (buttons[b].Contains(point)) { control = b; break; }
                if (control == -1) control = point.x < Screen.width * .45f ? -2 : -3;
                if (!owners.ContainsValue(control))
                {
                    owners[id] = control;
                    if (control == -2) stickCenter = point;
                    if (control >= 0 && control < 5) AndroidTouchInput.SetButton(Actions[control], true);
                    if (control == 5)
                    {
                        var pauseUi = FindObjectOfType<PauseUi>(true);
                        if (pauseUi != null) pauseUi.Pause();
                        Clear(); visible = false; RestoreSimulation(); break;
                    }
                }
            }
            if (!owners.TryGetValue(id, out int owner)) continue;
            if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled) { Release(id); continue; }
            if (owner == -2)
            {
                Vector2 move = Vector2.ClampMagnitude((point - stickCenter) / radius, 1);
                AndroidTouchInput.Move = new Vector2(move.x, -move.y);
            }
            else if (owner == -3 && touch.phase == TouchPhase.Moved)
                CameraDelta += touch.deltaPosition * (180f / Mathf.Max(1, Screen.height));
        }
        ended.Clear();
        foreach (var entry in owners) if (!seen.Contains(entry.Key)) ended.Add(entry.Key);
        foreach (int id in ended) Release(id);
        AndroidTouchInput.Sample();
    }
    void Release(int id)
    {
        if (!owners.TryGetValue(id, out int owner)) return;
        if (owner == -2) AndroidTouchInput.Move = Vector2.zero;
        if (owner >= 0 && owner < 5) AndroidTouchInput.SetButton(Actions[owner], false);
        owners.Remove(id);
    }
    void Clear() { owners.Clear(); AndroidTouchInput.ReleaseAll(); CameraDelta = Vector2.zero; }
    void RestoreSimulation() { if (ownsSimulation) Input.simulateMouseWithTouches = oldSimulation; ownsSimulation = false; }
    void Layout()
    {
        width = Screen.width; height = Screen.height;
        // The browser template also pads the canvas by CSS safe-area insets.
        Rect safe = Screen.safeArea;
        float left = safe.xMin + height * .035f, right = safe.xMax - height * .035f;
        float top = height - safe.yMax + height * .035f, bottom = height - safe.yMin - height * .035f;
        radius = height * .15f;
        stickCenter = new Vector2(left + radius, bottom - radius);
        float size = height * .15f, gap = height * .035f;
        buttons[0] = new Rect(right - size, bottom - size, size, size);
        buttons[1] = new Rect(right - size * 2 - gap, bottom - size, size, size);
        buttons[2] = new Rect(right - size, bottom - size * 2 - gap, size, size);
        buttons[3] = new Rect(right - size * 2 - gap, bottom - size * 2 - gap, size, size);
        buttons[4] = new Rect(right - size * 2 - gap, top, size, size * .7f);
        buttons[5] = new Rect(left, top, size, size * .7f);
    }
    void OnGUI()
    {
        if (style == null) style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
        style.fontSize = Mathf.Max(14, Mathf.RoundToInt(Screen.height * .035f));
        if (Screen.width <= Screen.height)
        {
            GUI.Box(new Rect(10, 10, Screen.width - 20, 65), "Gira el telefono para jugar en horizontal", style); return;
        }
        if (!visible) return;
        var previous = GUI.color;
        GUI.color = new Color(1, 1, 1, .72f);
        GUI.Box(new Rect(stickCenter.x - radius, stickCenter.y - radius, radius * 2, radius * 2), "Mover", style);
        Vector2 knob = stickCenter + new Vector2(AndroidTouchInput.Move.x, -AndroidTouchInput.Move.y) * radius * .7f;
        GUI.Box(new Rect(knob.x - radius * .25f, knob.y - radius * .25f, radius * .5f, radius * .5f), "");
        for (int i = 0; i < buttons.Length; i++) GUI.Box(buttons[i], Labels[i], style);
        GUI.color = previous;
    }
    void Suspend() { Clear(); visible = false; RestoreSimulation(); }
    void OnApplicationFocus(bool value) { focused = value; if (!value) Suspend(); }
    void OnApplicationPause(bool value) { paused = value; if (value) Suspend(); }
    void OnDisable() { Suspend(); }
}
#endif
