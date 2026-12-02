using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Remembers which device the player last touched, so prompts can name the right keys.
///
/// The controls line and every first-run hint used to say "SHIFT", "F", "LMB" even while a
/// gamepad was driving the ninja. This watches the two device families and reports the one
/// in hand; the prompt code then asks the binding registry for that device's label.
/// </summary>
[DisallowMultipleComponent]
public class ShinobiInputDevice : MonoBehaviour
{
    /// <summary>True while the last input came from a gamepad.</summary>
    public static bool UsingGamepad { get; private set; }

    static ShinobiInputDevice instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        instance = null;
        UsingGamepad = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (FindFirstObjectByType<ShinobiInputDevice>() != null) return;

        var go = new GameObject("Input Device");
        DontDestroyOnLoad(go);
        go.AddComponent<ShinobiInputDevice>();
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
    }

    void Update()
    {
        if (Gamepad.current != null && GamepadWentActive(Gamepad.current))
        {
            UsingGamepad = true;
            return;
        }

        if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame)
        {
            UsingGamepad = false;
            return;
        }

        if (Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 4f)
            UsingGamepad = false;
    }

    static bool GamepadWentActive(Gamepad pad)
    {
        if (pad.rightStick.ReadValue().sqrMagnitude > 0.04f) return true;
        if (pad.leftStick.ReadValue().sqrMagnitude > 0.04f) return true;
        if (pad.rightTrigger.ReadValue() > 0.2f) return true;
        if (pad.leftTrigger.ReadValue() > 0.2f) return true;

        return pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame
            || pad.buttonWest.wasPressedThisFrame || pad.buttonNorth.wasPressedThisFrame
            || pad.leftShoulder.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame
            || pad.startButton.wasPressedThisFrame || pad.selectButton.wasPressedThisFrame;
    }
}
