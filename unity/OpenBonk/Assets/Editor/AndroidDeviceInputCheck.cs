using System;
using System.Reflection;
using UnityEngine;

public static class AndroidDeviceInputCheck
{
    public static void Run()
    {
        var type = typeof(MyInputManager).Assembly.GetType("AndroidDeviceInput", true);
        var combine = type.GetMethod("CombineMovement", BindingFlags.Static | BindingFlags.NonPublic);
        Vector2 Move(Vector2 stick, Vector2 dpad) => (Vector2)combine.Invoke(null, new object[] { stick, dpad });
        void Check(Vector2 actual, Vector2 expected, string why)
        {
            if ((actual - expected).sqrMagnitude > .000001f) throw new Exception(why + ": " + actual);
        }
        Check(Move(Vector2.zero, Vector2.zero), Vector2.zero, "idle");
        Check(Move(new Vector2(.1f, .1f), Vector2.zero), Vector2.zero, "stick drift");
        Check(Move(new Vector2(.25f, 0), Vector2.zero), Vector2.zero, "dead zone boundary");
        Check(Move(new Vector2(.625f, 0), Vector2.zero), new Vector2(.5f, 0), "analog magnitude");
        Check(Move(new Vector2(0, -1), Vector2.zero), new Vector2(0, -1), "full backward");
        Check(Move(Vector2.zero, new Vector2(-1, 1)), new Vector2(-1, 1), "diagonal dpad");
        Check(Move(new Vector2(.4f, 0), new Vector2(-1, 0)), new Vector2(-1, 0), "dpad overrides partial stick");
        Check(Move(new Vector2(1, 0), new Vector2(0, 1)), Vector2.one, "independent axes");
        Check(Move(new Vector2(4, -4), Vector2.zero), new Vector2(1, -1), "clamp invalid device range");
        AndroidInputBindingCheck.Run();
        AndroidMenuSwapCheck.Run();
        AndroidControllerBindingsCheck.Run();
        Debug.Log("AndroidDeviceInputCheck PASS: movement and existing controller regressions");
    }
}
