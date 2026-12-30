#if UNITY_WEBGL && !UNITY_EDITOR
using UnityEngine;
using UnityEngine.EventSystems;

// Reconstructed Rewired UI methods are empty. Use Unity's native browser input.
[DefaultExecutionOrder(-32000)]
public sealed class OpenBonkWebUiInput : MonoBehaviour
{
    EventSystem configured;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        var root = new GameObject("OpenBonk Web UI Input");
        DontDestroyOnLoad(root);
        root.AddComponent<OpenBonkWebUiInput>();
    }

    void Update()
    {
        var events = EventSystem.current;
        if (events == null || events == configured) return;
        var native = events.GetComponent<StandaloneInputModule>();
        if (native == null) native = events.gameObject.AddComponent<StandaloneInputModule>();
        foreach (var module in events.GetComponents<BaseInputModule>())
            if (module != native) module.enabled = false;
        native.horizontalAxis = "Horizontal";
        native.verticalAxis = "Vertical";
        native.submitButton = "Submit";
        native.cancelButton = "Cancel";
        var input = events.GetComponent<OpenBonkWebUiInputOverride>();
        if (input == null) input = events.gameObject.AddComponent<OpenBonkWebUiInputOverride>();
        native.inputOverride = input;
        native.enabled = true;
        events.UpdateModules();
        configured = events;
        Debug.Log("Web UI: native mouse and keyboard module enabled.");
    }
}

public sealed class OpenBonkWebUiInputOverride : BaseInput
{
    public override float GetAxisRaw(string name)
    {
        if (name == "Horizontal") return OpenBonkWebInput.Axis("UIHorizontal");
        if (name == "Vertical") return OpenBonkWebInput.Axis("UIVertical");
        return base.GetAxisRaw(name);
    }

    public override bool GetButtonDown(string name)
    {
        if (name == "Submit") return OpenBonkWebInput.Query("UISubmit", Input.GetKeyDown);
        if (name == "Cancel") return OpenBonkWebInput.Query("UICancel", Input.GetKeyDown);
        return base.GetButtonDown(name);
    }
}
#endif
