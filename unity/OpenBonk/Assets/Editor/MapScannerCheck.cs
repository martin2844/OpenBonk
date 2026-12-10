using System;
using UnityEngine;
public static class MapScannerCheck
{
    private static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
    public static void Run()
    {
        var s=new OpenBonkMapScanner.Settings();
        Check(!OpenBonkMapScanner.Evaluate(s,new[]{1,0,0,0,0,0}).matched,"reject insufficient microwave");
        Check(OpenBonkMapScanner.Evaluate(s,new[]{2,0,0,0,0,0}).matched,"minimum inclusive");
        s.targets[0].maximum[0]=2;
        Check(!OpenBonkMapScanner.Evaluate(s,new[]{3,0,0,0,0,0}).matched,"real counts not clamped");
        s.targets.Add(new OpenBonkMapScanner.Target{name="Combined",combined=4});
        Check(OpenBonkMapScanner.Evaluate(s,new[]{0,2,2,0,0,0}).matched,"OR presets and combined inclusive");
        Check(!OpenBonkMapScanner.Evaluate(s,new[]{0,1,2,0,0,0}).matched,"combined mismatch");
        s.targets.ForEach(t=>t.enabled=false);Check(!s.CanSearch(out _),"empty active set");
        s.scores=true;s.threshold=20;s.requiredMicrowaves=2;
        Check(!OpenBonkMapScanner.Evaluate(s,new[]{1,10,10,0,0,0}).matched,"required microwaves independent of score");
        var result=OpenBonkMapScanner.Evaluate(s,new[]{2,4,2,0,0,0});Check(result.matched&&Math.Abs(result.score-20)<.001,"score inclusive and multiplier");
        s.weights[1]=float.NaN;Check(!s.Valid(out _),"nonfinite reject");s.weights[1]=3;
        s.attemptLimit=0;Check(!s.Valid(out _),"bounded search required");s.attemptLimit=100;
        var roundtrip=JsonUtility.FromJson<OpenBonkMapScanner.Settings>(JsonUtility.ToJson(s));Check(roundtrip.Valid(out _)&&roundtrip.requiredMicrowaves==2,"settings round trip");
        OpenBonkMapScanner.SetEnabled(false);OpenBonkOptionalUiPolicy.Apply("map_scanner",false);Check(!OpenBonkMapScanner.Enabled,"disabled default");
        OpenBonkOptionalUiPolicy.Apply("map_scanner",true);Check(OpenBonkMapScanner.Enabled,"activation");OpenBonkMapScanner.SetEnabled(false);
        Debug.Log("MapScannerCheck PASS");
    }
}
