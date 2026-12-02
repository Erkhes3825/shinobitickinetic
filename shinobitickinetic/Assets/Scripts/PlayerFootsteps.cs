using UnityEngine;

/// <summary>
/// Footsteps for the ninja, driven by the CharacterController's real speed.
///
/// Attached automatically by ShinobiAudio after every scene load. The cadence tightens as
/// the ninja runs, and standing still or being airborne stays silent.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerFootsteps : MonoBehaviour
{
    [SerializeField] float minInterval = 0.62f;   // Cadence at a walk
    [SerializeField] float maxInterval = 0.32f;   // Cadence at a run
    [SerializeField] float maxSpeed = 9f;         // Speed that reaches the fast cadence

    CharacterController controller;
    float nextStep;

    void Awake() => controller = GetComponent<CharacterController>();

    void Update()
    {
        if (PauseMenu.IsOpen || TitleScreen.IsOpen || !GameManager.Playing) return;

        if (!controller.isGrounded)
        {
            nextStep = 0f;
            return;
        }

        Vector3 velocity = controller.velocity;
        velocity.y = 0f;
        float speed = velocity.magnitude;

        if (speed < 0.9f)
        {
            nextStep = 0f;   // The first step after moving lands at once
            return;
        }

        if (Time.time < nextStep) return;

        float t = Mathf.InverseLerp(1f, maxSpeed, speed);
        nextStep = Time.time + Mathf.Lerp(minInterval, maxInterval, t);
        ShinobiAudio.Step(transform.position);
    }
}
