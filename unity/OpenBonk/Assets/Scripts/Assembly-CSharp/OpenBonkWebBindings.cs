#if UNITY_WEBGL
using System;
using System.Collections.Generic;
using UnityEngine;

// Independent of Rewired's reconstructed mapping UI. Only explicit overrides
// are saved; no account, game data or progression is stored here.
public static class OpenBonkWebBindings
{
    public static bool Listening;
    public static float SuppressUntil;
    public static bool Suppressed => Listening || Time.unscaledTime < SuppressUntil;
    public static readonly Dictionary<string, KeyCode> Defaults = new Dictionary<string, KeyCode> {
        {"keyboard_move_forward", KeyCode.W}, {"keyboard_move_backward", KeyCode.S},
        {"keyboard_move_left", KeyCode.A}, {"keyboard_move_right", KeyCode.D},
        {"keyboard_jump", KeyCode.Space}, {"keyboard_interact", KeyCode.E},
        {"keyboard_slide", KeyCode.LeftControl}, {"keyboard_aim", KeyCode.Mouse1},
        {"keyboard_quick_reset", KeyCode.R}, {"map_overlay", KeyCode.Tab},
        {"keyboard_jump_ignore_extra_jumps", KeyCode.None}, {"keyboard_hold_to_wallrun", KeyCode.None}
    };
    static readonly Dictionary<string, KeyCode> cache = new Dictionary<string, KeyCode>();
    const string Prefix = "OpenBonk.Web.Key.v1.";
    public static KeyCode Get(string row)
    {
        if (!Defaults.TryGetValue(row, out var fallback)) return KeyCode.None;
        if (cache.TryGetValue(row, out var key)) return key;
        key = (KeyCode)PlayerPrefs.GetInt(Prefix + row, (int)fallback);
        if (!Allowed(key) && key != KeyCode.None) key = fallback;
        cache[row] = key;
        return key;
    }
    public static bool Allowed(KeyCode key) => key != KeyCode.None && key != KeyCode.Escape &&
        Enum.IsDefined(typeof(KeyCode), key) && (int)key < (int)KeyCode.JoystickButton0 &&
        key != KeyCode.LeftCommand && key != KeyCode.RightCommand &&
        key != KeyCode.LeftWindows && key != KeyCode.RightWindows;
    public static string Conflict(string row, KeyCode key)
    {
        foreach (var pair in Defaults)
            if (pair.Key != row && Get(pair.Key) == key) return pair.Key;
        return null;
    }
    public static bool Set(string row, KeyCode key)
    {
        if (!Defaults.ContainsKey(row) || !Allowed(key) || Conflict(row, key) != null) return false;
        cache[row] = key;
        PlayerPrefs.SetInt(Prefix + row, (int)key);
        PlayerPrefs.Save();
        KeyListener.A_MapChanged?.Invoke();
        return true;
    }
    public static void Reset()
    {
        foreach (var row in Defaults.Keys) PlayerPrefs.DeleteKey(Prefix + row);
        cache.Clear(); PlayerPrefs.Save(); KeyListener.A_MapChanged?.Invoke();
    }
    public static string Row(string action)
    {
        switch (action) {
            case "Jump": return "keyboard_jump"; case "Interact": return "keyboard_interact";
            case "Slide": return "keyboard_slide"; case "Aim": return "keyboard_aim";
            case "QuickReset": return "keyboard_quick_reset"; case "MapOverlay": return "map_overlay";
            case "Jump Bhop": return "keyboard_jump_ignore_extra_jumps";
            case "Wallrun": return "keyboard_hold_to_wallrun";
            default: return null;
        }
    }
    public static string Name(KeyCode key)
    {
        switch (key) {
            case KeyCode.None: return "—";
            case KeyCode.Mouse0: return "Mouse 1"; case KeyCode.Mouse1: return "Mouse 2";
            case KeyCode.Mouse2: return "Mouse 3"; case KeyCode.LeftControl: return "Ctrl";
            case KeyCode.LeftShift: return "Shift"; default: return key.ToString();
        }
    }
}
#endif
