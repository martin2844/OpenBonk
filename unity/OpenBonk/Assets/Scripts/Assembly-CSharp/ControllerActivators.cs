using System;

// Pure timing/state policy. No Unity or Android dependencies; time is monotonic seconds.
public static class ControllerActivators
{
    public static readonly string[] Actions = { "None", "Jump", "Jump Bhop", "Interact", "Slide", "Aim", "MapOverlay", "Wallrun", "QuickReset" };
    [Serializable] public sealed class Rule
    {
        public int button = 5;
        public bool enabled;
        public int tapAction = 1, holdAction = 2;
        public bool tapOnPress = true, keepTapOnHold;
        public int holdDelayMs = 300;
        public bool repeat = true;
        public int pressMs = 20, repeatGapMs = 20;
    }
    [Serializable] public sealed class Settings
    {
        public int version = 1;
        public bool enabled;
        public Rule[] rules = new Rule[0];
        public bool Valid()
        {
            if (version != 1 || rules == null || rules.Length > 8) return false;
            int seen = 0;
            foreach (var r in rules)
            {
                if (r == null || r.button < 0 || r.button > 7 || (seen & (1 << r.button)) != 0 ||
                    r.tapAction < 0 || r.tapAction >= Actions.Length || r.holdAction < 0 || r.holdAction >= Actions.Length ||
                    r.holdDelayMs < 100 || r.holdDelayMs > 3000 || r.pressMs < 1 || r.pressMs > 2000 ||
                    r.repeatGapMs < 20 || r.repeatGapMs > 2000) return false;
                seen |= 1 << r.button;
            }
            return true;
        }
    }
    public sealed class Engine
    {
        private sealed class State { public bool armed, pressed, holding, pulse; public double started, next; }
        private readonly Settings settings;
        private readonly State[] states;
        private int held, down, up;
        public int Consumed { get; private set; }
        public Engine(Settings value)
        {
            settings = value != null && value.Valid() ? value : new Settings();
            states = new State[settings.rules.Length];
            for (int i = 0; i < states.Length; i++) states[i] = new State();
            if (settings.enabled) foreach (var r in settings.rules) if (r.enabled) Consumed |= 1 << r.button;
        }
        public bool HasAction(string action)
        {
            int id = Array.IndexOf(Actions, action);
            if (!settings.enabled || id <= 0) return false;
            foreach (var r in settings.rules) if (r.enabled && (r.tapAction == id || r.holdAction == id)) return true;
            return false;
        }
        public bool Held(string action) => Test(held, action);
        public bool Down(string action) => Test(down, action);
        public bool Up(string action) => Test(up, action);
        private static bool Test(int mask, string action) { int id = Array.IndexOf(Actions, action); return id > 0 && (mask & (1 << id)) != 0; }
        private void Emit(int action) { if (action > 0) held |= 1 << action; }
        // Blocking always disarms. A physical release is required before reactivation.
        public void Step(double now, int buttons, bool active)
        {
            int previous = held; held = down = up = 0;
            for (int i = 0; i < states.Length; i++)
            {
                var r = settings.rules[i]; var s = states[i]; bool pressed = (buttons & (1 << r.button)) != 0;
                if (!active || !settings.enabled || !r.enabled)
                { s.armed = s.pressed = s.holding = s.pulse = false; continue; }
                if (!s.armed) { if (!pressed) s.armed = true; continue; }
                if (!pressed)
                {
                    if (s.pressed && !s.holding && !r.tapOnPress) Emit(r.tapAction);
                    s.pressed = s.holding = s.pulse = false;
                    continue;
                }
                if (!s.pressed) { s.pressed = true; s.started = now; s.holding = s.pulse = false; }
                bool longPress = r.holdAction != 0 && now - s.started >= r.holdDelayMs / 1000.0;
                if (r.tapOnPress && (!longPress || r.keepTapOnHold)) Emit(r.tapAction);
                if (!longPress) continue;
                if (!s.holding) { s.holding = true; s.pulse = true; s.next = now + r.pressMs / 1000.0; }
                else if (r.repeat && now >= s.next)
                {
                    // One transition per frame, never catch up missed pulses after a hitch.
                    s.pulse = !s.pulse;
                    s.next = now + (s.pulse ? r.pressMs : r.repeatGapMs) / 1000.0;
                }
                if (!r.repeat || s.pulse) Emit(r.holdAction);
            }
            down = held & ~previous; up = previous & ~held;
        }
    }
}
