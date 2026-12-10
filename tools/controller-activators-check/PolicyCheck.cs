using System;
static class PolicyCheck
{
    static int checks;
    static void Check(bool value,string label) { checks++;if(!value)throw new Exception(label); }
    static ControllerActivators.Engine Make(ControllerActivators.Rule r) { var e=new ControllerActivators.Engine(new ControllerActivators.Settings{enabled=true,rules=new[]{r}});e.Step(0,0,true);return e; }
    static void Main()
    {
        var r=new ControllerActivators.Rule{enabled=true};var e=Make(r);
        Check(e.Consumed==32,"only RB consumed");e.Step(.1,32,true);Check(e.Down("Jump")&&!e.Down("Jump Bhop"),"normal press");
        e.Step(.2,0,true);Check(e.Up("Jump")&&!e.Down("Jump Bhop"),"short release");
        e.Step(1,32,true);e.Step(1.301,32,true);Check(e.Down("Jump Bhop")&&!e.Held("Jump"),"long hold replaces normal, distinct bhop");
        e.Step(1.322,32,true);Check(e.Up("Jump Bhop"),"pulse releases");e.Step(1.343,32,true);Check(e.Down("Jump Bhop"),"repeat starts again");
        e.Step(1.35,0,true);Check(e.Up("Jump Bhop"),"physical release stops pulse early");
        r=new ControllerActivators.Rule{enabled=true,tapOnPress=false};e=Make(r);e.Step(.1,32,true);Check(!e.Held("Jump"),"release-only no premature jump");e.Step(.2,0,true);Check(e.Down("Jump"),"short release emits jump");e.Step(.21,0,true);Check(e.Up("Jump"),"release tap is one frame");
        e.Step(1,32,true);e.Step(1.31,32,true);e.Step(1.32,0,true);Check(!e.Down("Jump"),"long hold suppresses release tap");
        r=new ControllerActivators.Rule{enabled=true,keepTapOnHold=true,repeat=false};e=Make(r);e.Step(.1,32,true);e.Step(.41,32,true);Check(e.Held("Jump")&&e.Held("Jump Bhop"),"noninterruptible normal with hold");e.Step(5,32,true);Check(e.Held("Jump Bhop")&&!e.Down("Jump Bhop"),"nonrepeat stays held");
        e.Step(5.1,32,false);Check(!e.Held("Jump")&&!e.Held("Jump Bhop"),"menu/focus block releases both");e.Step(6,32,true);Check(!e.Held("Jump"),"resume held cannot restart");e.Step(6.1,0,true);e.Step(6.2,32,true);Check(e.Down("Jump"),"release then fresh press works");
        e.Step(7,0,false);e.Step(8,32,true);Check(!e.Held("Jump"),"press while blocked must release before rearming");
        e=Make(new ControllerActivators.Rule{enabled=true});e.Step(.1,32,true);e.Step(.41,32,true);e.Step(20,32,true);Check(!e.Held("Jump Bhop"),"hitch releases without catch-up burst");e.Step(20.01,32,true);Check(!e.Held("Jump Bhop"),"gap preserved after hitch");
        var settings=new ControllerActivators.Settings{enabled=false,rules=new[]{r}};e=new ControllerActivators.Engine(settings);e.Step(0,0,true);e.Step(1,32,true);Check(e.Consumed==0&&!e.Held("Jump"),"master disabled passes through");
        settings.enabled=true;settings.rules=new[]{new ControllerActivators.Rule{enabled=false}};e=new ControllerActivators.Engine(settings);Check(e.Consumed==0,"disabled individual rule passes through");
        settings.rules=new[]{r,r};Check(!settings.Valid(),"duplicate buttons rejected");settings.rules=new[]{new ControllerActivators.Rule{button=8}};Check(!settings.Valid(),"unsupported buttons rejected");
        settings.rules=new[]{new ControllerActivators.Rule{repeatGapMs=0}};Check(!settings.Valid(),"unbounded repeat rejected");settings.rules=new[]{new ControllerActivators.Rule{tapAction=100}};Check(!settings.Valid(),"unknown action rejected");settings.rules=null;Check(!settings.Valid(),"null rule array rejected");
        var a=new ControllerActivators.Rule{button=0,enabled=true,tapAction=5,holdAction=0};var b=new ControllerActivators.Rule{button=1,enabled=true,tapAction=5,holdAction=0};
        e=new ControllerActivators.Engine(new ControllerActivators.Settings{enabled=true,rules=new[]{a,b}});e.Step(0,0,true);e.Step(.1,3,true);Check(e.Down("Aim"),"two rules merge same action");e.Step(.2,2,true);Check(e.Held("Aim")&&!e.Up("Aim"),"releasing one does not release other");e.Step(.3,0,true);Check(e.Up("Aim"),"last release clears action");
        Console.WriteLine("PASS controller activators: "+checks+" assertions");
    }
}
