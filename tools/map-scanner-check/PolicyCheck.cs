using System;
public static class PolicyCheck
{
    private static int assertions;
    private static void Check(bool value,string label){assertions++;if(!value)throw new Exception(label);}
    public static void Main()
    {
        var s=new OpenBonkMapScanner.Settings();
        Check(s.CanSearch(out _),"default valid");
        Check(!OpenBonkMapScanner.Evaluate(s,new[]{0,0,0,0,0,0}).matched,"zero microwave stays zero");
        Check(!OpenBonkMapScanner.Evaluate(s,new[]{1,0,0,0,0,0}).matched,"one microwave fails");
        Check(OpenBonkMapScanner.Evaluate(s,new[]{2,0,0,0,0,0}).matched,"inclusive minimum");
        s.targets[0].maximum[0]=2;
        Check(!OpenBonkMapScanner.Evaluate(s,new[]{3,0,0,0,0,0}).matched,"no 2+ count clamping");
        s.targets.Add(new OpenBonkMapScanner.Target{name="Combined",combined=4});
        Check(OpenBonkMapScanner.Evaluate(s,new[]{0,2,2,0,0,0}).matched,"OR presets and inclusive sum");
        Check(!OpenBonkMapScanner.Evaluate(s,new[]{0,1,2,0,0,0}).matched,"combined mismatch");
        s.targets[1].enabled=false;Check(!OpenBonkMapScanner.Evaluate(s,new[]{0,2,2,0,0,0}).matched,"disabled target ignored");
        s.targets[0].enabled=false;Check(!s.CanSearch(out _),"no active targets rejected");
        s.scores=true;s.threshold=20;s.requiredMicrowaves=2;
        var counts=new[]{2,4,2,0,0,0};var r=OpenBonkMapScanner.Evaluate(s,counts);
        Check(r.matched&&Math.Abs(r.score-20)<.001,"exact weighted threshold");
        counts[0]=0;Check(r.counts[0]==2,"snapshot detached");
        Check(!OpenBonkMapScanner.Evaluate(s,new[]{1,10,10,0,0,0}).matched,"microwave requirement gates high score");
        s.requiredMicrowaves=0;Check(OpenBonkMapScanner.Evaluate(s,new[]{0,4,2,0,0,0}).score==16,"zero microwave multiplier neutral");
        s.weights[3]=-1;Check(OpenBonkMapScanner.Evaluate(s,new[]{2,4,2,4,0,0}).score==15,"negative weighting");
        s.weights[1]=float.NaN;Check(!s.Valid(out _),"NaN weight");s.weights[1]=3;
        s.twoMicrowaves=float.PositiveInfinity;Check(!s.Valid(out _),"infinite multiplier");s.twoMicrowaves=1.25f;
        s.threshold=float.NaN;Check(!s.Valid(out _),"NaN threshold");s.threshold=20;
        s.attemptLimit=0;Check(!s.Valid(out _),"zero attempt limit");s.attemptLimit=10001;Check(!s.Valid(out _),"oversize attempt limit");s.attemptLimit=100;
        s.targets[0].minimum[0]=3;Check(!s.Valid(out _),"contradictory bounds");s.targets[0].minimum[0]=2;
        s.targets[0].name=" ";Check(!s.Valid(out _),"blank name");s.targets[0].name="ok";
        s.targets[0].minimum=new int[2];Check(!s.Valid(out _),"invalid saved count shape");s.targets[0].minimum=new int[6];
        bool threw=false;try{OpenBonkMapScanner.Evaluate(s,new[]{0,-1,0,0,0,0});}catch(ArgumentException){threw=true;}Check(threw,"negative source count rejected");
        var limits=new OpenBonkMapScanner.Limits { shrineSlots=14,maximum=new[]{2,14,14,0,14,14},extra=new[]{2,0,0,0,0,0},shrine=new[]{false,true,true,false,true,true} };
        var rule=new OpenBonkMapScanner.Target();rule.minimum[1]=9;
        Check(limits.Allows(rule,out _),"nine moais possible");rule.minimum[2]=9;
        Check(!limits.Allows(rule,out _),"shared 14 slots reject 9 plus 9");rule.minimum[2]=5;
        Check(limits.Allows(rule,out _),"shared boundary inclusive");rule.combined=15;
        Check(!limits.Allows(rule,out _),"combined shares slots");rule.combined=0;rule.minimum[3]=1;
        Check(!limits.Allows(rule,out _),"unavailable shrine rejected");rule.minimum[3]=0;rule.minimum[0]=3;
        Check(!limits.Allows(rule,out _),"three microwaves impossible");rule.minimum[0]=0;rule.maximum[1]=9;rule.maximum[2]=5;rule.combined=15;
        Check(!limits.Allows(rule,out _),"combined respects maxima");
        var bounded=new OpenBonkMapScanner.Settings();bounded.targets[0]=rule;bounded.targets.Add(new OpenBonkMapScanner.Target());
        Check(limits.Allows(bounded,out _),"OR allows one feasible rule");bounded.targets[1].enabled=false;
        Check(!limits.Allows(bounded,out _),"all enabled rules impossible");bounded.scores=true;bounded.threshold=53;
        Check(!limits.Allows(bounded,out _),"score above upper bound rejected");bounded.threshold=52.5f;
        Check(limits.Allows(bounded,out _),"score upper boundary inclusive");bounded.requiredMicrowaves=3;
        Check(!limits.Allows(bounded,out _),"score microwave bound");
        Console.WriteLine("PASS Map Scanner: "+assertions+" policy assertions");
    }
}
