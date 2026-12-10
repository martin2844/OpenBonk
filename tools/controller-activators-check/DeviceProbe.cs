#if UNITY_ANDROID && !UNITY_EDITOR && OPENBONK_CONTROLLER_RULES_QA
using System.Collections;
using UnityEngine;
// Copy into an isolated QA workspace only. Never included by the normal build.
internal sealed class ControllerRulesDeviceProbe : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Application.identifier!="com.openbonk.controllerrulestest")return;
        var root=new GameObject("Controller rules QA");DontDestroyOnLoad(root);root.AddComponent<ControllerRulesDeviceProbe>();
    }
    IEnumerator Start()
    {
        float end=Time.realtimeSinceStartup+90;
        while(FindObjectOfType<MainMenu>()?.mapSelectionUi?.runConfig==null && Time.realtimeSinceStartup<end)yield return null;
        var menu=FindObjectOfType<MainMenu>();
        if(menu?.mapSelectionUi?.runConfig!=null)menu.mapSelectionUi.StartMap();
    }
    int previous, previousButtons = -1; bool previousActive;
    void Update()
    {
        int raw=0; for(int i=0;i<16;i++)if(Input.GetKey((KeyCode)((int)KeyCode.JoystickButton0+i)))raw|=1<<i;
        bool active=AndroidDeviceInput.WantsPointerCapture();
        if(raw!=previousButtons||active!=previousActive)Debug.Log("ControllerRulesQA raw="+raw+" active="+active+" consumesRB="+AndroidControllerActivators.Consumes(5)+" revision="+AndroidDeviceInput.ControllerRevision);
        previousButtons=raw;previousActive=active;
        int held=0,down=0;
        for(int i=1;i<ControllerActivators.Actions.Length;i++)
        {
            string action=ControllerActivators.Actions[i];
            if(AndroidControllerActivators.Held(action))held|=1<<i;
            if(AndroidControllerActivators.Down(action))down|=1<<i;
        }
        if(previous!=held||down!=0)Debug.Log("ControllerRulesQA t="+Time.realtimeSinceStartup.ToString("0.000")+" held="+held+" down="+down+" jump="+AndroidNativeInput.PhysicalJumpDown);
        previous=held;
    }
}
#endif
