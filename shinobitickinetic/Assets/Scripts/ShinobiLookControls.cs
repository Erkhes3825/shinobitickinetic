using Unity.Cinemachine;
using Unity.Cinemachine.TargetTracking;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// FPS-style look for the third-person orbit camera, driven from the mouse and the
/// right stick of a gamepad.
///
/// The Cinemachine Input Axis Controller feeds a look axis with the raw mouse delta
/// multiplied by the frame time, so mouse movement counts as a rate: 200 px of travel
/// turned the camera less than one degree, and the speed depended on the frame rate.
/// This drives the orbit axes directly instead, so sensitivity is a fixed number of
/// degrees per pixel (mouse) or per second (stick). The controller is switched off on
/// the camera so the two cannot fight over the same axes.
/// </summary>
public class ShinobiLookControls : MonoBehaviour
{
    [Header("Sensitivity")]
    [SerializeField] float mouseDegreesPerPixel = 0.25f;
    [SerializeField] float stickDegreesPerSecond = 170f;

    [Header("Pitch")]
    [SerializeField] float minPitch = -20f;
    [SerializeField] float maxPitch = 60f;

    [Header("Follow")]
    [Tooltip("Seconds of lag on the camera follow. 0 is rigid, larger is smoother but slower to settle.")]
    [SerializeField] float followDamping = 0.1f;

    CinemachineOrbitalFollow orbit;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (FindFirstObjectByType<ShinobiLookControls>() != null) return;

        var go = new GameObject("Look Controls");
        DontDestroyOnLoad(go);
        go.AddComponent<ShinobiLookControls>();
    }

    void Start()
    {
        Acquire();
    }

    /// <summary>Finds the orbit rig and takes the look axes away from the Cinemachine controller.</summary>
    bool Acquire()
    {
        if (orbit != null) return true;

        orbit = FindFirstObjectByType<CinemachineOrbitalFollow>();
        if (orbit == null) return false;

        // One owner for the look axes.
        foreach (var controller in FindObjectsByType<CinemachineInputAxisController>(FindObjectsSortMode.None))
            controller.enabled = false;

        orbit.HorizontalAxis.Range = new Vector2(-180f, 180f);
        orbit.HorizontalAxis.Wrap = true;
        orbit.VerticalAxis.Range = new Vector2(minPitch, maxPitch);
        orbit.VerticalAxis.Value = Mathf.Clamp(orbit.VerticalAxis.Value, minPitch, maxPitch);

        TrackerSettings tracker = orbit.TrackerSettings;
        tracker.PositionDamping = Vector3.one * followDamping;
        tracker.RotationDamping = Vector3.one * followDamping;
        orbit.TrackerSettings = tracker;

        return true;
    }

    // Update, not LateUpdate: Cinemachine reads the axes when it updates the camera.
    void Update()
    {
        if (PauseMenu.IsOpen || TitleScreen.IsOpen) return;
        if (!Acquire()) return;

        Vector2 look = Vector2.zero;

        // The options screen owns sensitivity and inversion, so they are live-editable.
        float sensitivity = GameOptions.Sensitivity;

        if (Mouse.current != null)
            look = Mouse.current.delta.ReadValue() * (mouseDegreesPerPixel * sensitivity);

        if (Gamepad.current != null)
            look += Gamepad.current.rightStick.ReadValue() * (stickDegreesPerSecond * sensitivity * Time.unscaledDeltaTime);

        if (look.sqrMagnitude < 0.000001f) return;

        if (GameOptions.InvertY) look.y = -look.y;

        InputAxis horizontal = orbit.HorizontalAxis;
        horizontal.Value += look.x;
        orbit.HorizontalAxis = horizontal;

        // Mouse up looks up: the orbit drops so the character keeps the upper view.
        InputAxis vertical = orbit.VerticalAxis;
        vertical.Value -= look.y;
        orbit.VerticalAxis = vertical;
    }
}
