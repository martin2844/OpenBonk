#if UNITY_WEBGL
using System;
using UnityEngine;

// Default keyboard bindings recovered from MainMenu's PC Rewired maps.
// Mouse look stays in PlayerInput so sensitivity/inversion are applied once.
public static class OpenBonkWebInput
{
    public static KeyCode[] Keys(string action)
    {
        var row = OpenBonkWebBindings.Row(action);
        if (row != null) { var key = OpenBonkWebBindings.Get(row); return key == KeyCode.None ? empty : new[] { key }; }
        switch (action)
        {
            case "Jump": return jump;
            case "Interact": return interact;
            case "Slide": return slide;
            case "Aim": return aim;
            case "Ability": return ability;
            case "QuickReset": return reset;
            case "MapOverlay": return map;
            case "UISubmit": return submit;
            case "UICancel": case "UIAbort": return cancel;
            default: return empty;
        }
    }
    static readonly KeyCode[] jump = { KeyCode.Space }, interact = { KeyCode.E },
        slide = { KeyCode.LeftControl }, aim = { KeyCode.Mouse1 },
        ability = { KeyCode.LeftShift }, reset = { KeyCode.R }, map = { KeyCode.Tab },
        submit = { KeyCode.E, KeyCode.Space, KeyCode.Return }, cancel = { KeyCode.Escape },
        empty = new KeyCode[0];

    public static bool Query(string action, Func<KeyCode, bool> query)
    {
        if (OpenBonkWebBindings.Suppressed) return false;
        var row = OpenBonkWebBindings.Row(action);
        if (row != null) { var key = OpenBonkWebBindings.Get(row); return key != KeyCode.None && query(key); }
        foreach (var key in Keys(action)) if (query(key)) return true;
        return false;
    }

    public static float Axis(string action)
    {
        if (OpenBonkWebBindings.Suppressed) return 0;
        switch (action)
        {
            case "Move Horizontal": return Pair(OpenBonkWebBindings.Get("keyboard_move_left"), OpenBonkWebBindings.Get("keyboard_move_right"));
            case "Move Vertical": return Pair(OpenBonkWebBindings.Get("keyboard_move_backward"), OpenBonkWebBindings.Get("keyboard_move_forward"));
            case "UIHorizontal": return Mathf.Clamp(Pair(KeyCode.A, KeyCode.D) + Pair(KeyCode.LeftArrow, KeyCode.RightArrow), -1, 1);
            case "UIVertical": return Mathf.Clamp(Pair(KeyCode.S, KeyCode.W) + Pair(KeyCode.DownArrow, KeyCode.UpArrow), -1, 1);
            default: return 0;
        }
    }
    static float Pair(KeyCode negative, KeyCode positive) =>
        (Input.GetKey(positive) ? 1 : 0) - (Input.GetKey(negative) ? 1 : 0);

    public static string Label(string action)
    {
        var row = OpenBonkWebBindings.Row(action);
        if (row != null) return OpenBonkWebBindings.Name(OpenBonkWebBindings.Get(row));
        switch (action)
        {
            case "Move Horizontal": return "A / D";
            case "Move Vertical": return "W / S";
            case "UIHorizontal": return "A / D / Left / Right";
            case "UIVertical": return "W / S / Up / Down";
            case "Jump": return "Space";
            case "Interact": return "E";
            case "Slide": return "Ctrl";
            case "Aim": return "Mouse 2";
            case "Ability": return "Shift";
            case "QuickReset": return "R";
            case "MapOverlay": return "Tab";
            case "UISubmit": return "E / Space / Enter";
            case "UICancel": case "UIAbort": return "Esc";
            default: return null;
        }
    }
}
#endif
