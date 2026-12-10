using System;
using System.Collections.Generic;
using System.Linq;

// Pure search policy. Counts are actual spawned totals, never normalized to 1/2.
public static class OpenBonkMapScanner
{
    public static bool Enabled { get; private set; }
    public static void SetEnabled(bool value) { Enabled = value; }
    public static readonly string[] Keys = { "Microwaves", "Moais", "Shady Guy", "Boss Curses", "Magnet Shrines", "Challenges" };
    [Serializable] public sealed class Target
    {
        public string name = "Custom target";
        public bool enabled = true;
        public int[] minimum = new int[6];
        public int[] maximum = { -1, -1, -1, -1, -1, -1 };
        public int combined;
    }
    [Serializable] public sealed class Settings
    {
        public int schema = 1;
        public bool scores;
        public List<Target> targets = new List<Target> { new Target { name = "Two microwaves", minimum = new[] {2,0,0,0,0,0} } };
        public float[] weights = { 0, 3, 2, 1, .5f, 0 };
        public float oneMicrowave = 1, twoMicrowaves = 1.25f, threshold = 20;
        public int requiredMicrowaves, attemptLimit = 100;
        public bool Valid(out string error)
        {
            error = "Invalid scanner settings";
            if (schema != 1 || targets == null || targets.Count > 12 || weights == null || weights.Length != 6 ||
                weights.Any(x => !Finite(x) || Math.Abs(x) > 100) || !Finite(threshold) || threshold < 0 || threshold > 10000 ||
                !Finite(oneMicrowave) || !Finite(twoMicrowaves) || oneMicrowave < 0 || twoMicrowaves < 0 || oneMicrowave > 10 || twoMicrowaves > 10 ||
                requiredMicrowaves < 0 || requiredMicrowaves > 100 || attemptLimit < 1 || attemptLimit > 10000) return false;
            foreach (var t in targets)
            {
                if (t == null || string.IsNullOrWhiteSpace(t.name) || t.name.Length > 40 || t.minimum == null || t.maximum == null || t.minimum.Length != 6 || t.maximum.Length != 6 || t.combined < 0 || t.combined > 100) return false;
                for (int i = 0; i < 6; i++) if (t.minimum[i] < 0 || t.minimum[i] > 100 || t.maximum[i] < -1 || t.maximum[i] > 100 || (t.maximum[i] >= 0 && t.maximum[i] < t.minimum[i])) return false;
            }
            error = null; return true;
        }
        public bool CanSearch(out string error)
        {
            if (!Valid(out error)) return false;
            if (!scores && !targets.Any(t => t.enabled)) { error = "Enable at least one target"; return false; }
            return true;
        }
    }
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    // Conservative generation bounds, not a promise that a roll will occur.
    public sealed class Limits
    {
        public int shrineSlots;
        public int[] maximum = new int[6], extra = new int[6];
        public bool[] shrine = new bool[6];
        public bool Allows(Target t, out string error)
        {
            for (int i=0;i<6;i++) if(t.minimum[i]>maximum[i]) {
                error=$"{Keys[i]}: at most {maximum[i]} on this map."; return false;
            }
            int pairMax=Math.Min(maximum[1],t.maximum[1]<0?maximum[1]:t.maximum[1])+
                Math.Min(maximum[2],t.maximum[2]<0?maximum[2]:t.maximum[2]);
            if(t.combined>pairMax){error=$"Moais + Shady Guys cannot exceed {pairMax} with these limits.";return false;}
            int needed=0;
            for(int i=1;i<6;i++) needed+=Math.Max(0,t.minimum[i]-extra[i]);
            int pairNeeded=Math.Max(0,t.minimum[1]-extra[1])+Math.Max(0,t.minimum[2]-extra[2]);
            needed+=Math.Max(0,t.combined-extra[1]-extra[2]-pairNeeded);
            if(needed>shrineSlots){error=$"These counts need {needed} shrine slots; this map has at most {shrineSlots}.";return false;}
            error=null;return true;
        }
        public bool Allows(Settings s,out string error)
        {
            if(!s.CanSearch(out error))return false;
            if(!s.scores){
                string first=null;
                foreach(var t in s.targets)if(t.enabled){if(Allows(t,out string why))return true;if(first==null)first=why;}
                error=first;return false;
            }
            if(s.requiredMicrowaves>maximum[0]){error=$"Microwaves: at most {maximum[0]} on this map.";return false;}
            float best=0,upper=0;
            for(int i=1;i<6;i++){upper+=extra[i]*Math.Max(0,s.weights[i]);if(shrine[i])best=Math.Max(best,s.weights[i]);}
            upper+=shrineSlots*best;
            float multiplier=1;
            if(maximum[0]>=1)multiplier=Math.Max(multiplier,s.oneMicrowave);
            if(maximum[0]>=2)multiplier=Math.Max(multiplier,s.twoMicrowaves);
            if(s.threshold>upper*multiplier){error=$"Target score exceeds the map's upper bound ({upper*multiplier:0.##}).";return false;}
            error=null;return true;
        }
    }
    public sealed class Result
    {
        public bool matched;
        public float score;
        public string reason;
        public int[] counts;
    }
    public static Result Evaluate(Settings settings, int[] counts)
    {
        if (!settings.CanSearch(out string error)) throw new ArgumentException(error);
        if (counts == null || counts.Length != 6 || counts.Any(x => x < 0)) throw new ArgumentException("Incomplete map counts");
        var result = new Result { counts = (int[])counts.Clone() };
        for (int i = 1; i < 6; i++) result.score += counts[i] * settings.weights[i];
        result.score *= counts[0] >= 2 ? settings.twoMicrowaves : counts[0] == 1 ? settings.oneMicrowave : 1;
        var reasons = new List<string>();
        if (settings.scores)
        {
            if (result.score < settings.threshold) reasons.Add($"Score {result.score:0.##}/{settings.threshold:0.##}");
            if (counts[0] < settings.requiredMicrowaves) reasons.Add($"Microwaves {counts[0]}/{settings.requiredMicrowaves}");
            result.matched = reasons.Count == 0;
            result.reason = result.matched ? "Target score reached" : string.Join(", ", reasons);
            return result;
        }
        foreach (var target in settings.targets.Where(t => t.enabled))
        {
            var gaps = new List<string>();
            for (int i = 0; i < 6; i++)
            {
                if (counts[i] < target.minimum[i]) gaps.Add($"{Keys[i]} {counts[i]}/{target.minimum[i]}");
                if (target.maximum[i] >= 0 && counts[i] > target.maximum[i]) gaps.Add($"{Keys[i]} {counts[i]} > {target.maximum[i]}");
            }
            if (counts[1] + counts[2] < target.combined) gaps.Add($"Shady + Moai {counts[1] + counts[2]}/{target.combined}");
            if (gaps.Count == 0) { result.matched = true; result.reason = target.name; return result; }
            reasons.Add(target.name + ": " + string.Join(", ", gaps));
        }
        result.reason = string.Join("\n", reasons); return result;
    }
}
