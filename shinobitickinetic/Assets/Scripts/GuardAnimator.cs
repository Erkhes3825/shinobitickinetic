using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Visual driver for a guard: plays the shared PlayerAnimator.controller from the
/// NavMeshAgent's velocity, and paints the guard state colour on the ninja body.
///
/// It writes the same parameters as ShinobiLocomotion (Speed / Grounded / WalkPlayback /
/// RunPlayback) and does nothing when the controller lacks them. EnemyAI owns every
/// decision; this component only reads the agent.
/// It sits on the body model under the guard root, so the agent is found in the parent.
/// </summary>
[RequireComponent(typeof(Animator))]
public class GuardAnimator : MonoBehaviour
{
    [Header("Clip ground speed (StageBuilder writes measured values)")]
    [Tooltip("Ground speed of the walk clip at 1x playback [m/s]")]
    [SerializeField] private float walkGroundSpeed = 1.2f;
    [Tooltip("Ground speed of the run clip at 1x playback [m/s]")]
    [SerializeField] private float runGroundSpeed = 3.3f;
    [Tooltip("Agent speed that counts as a full gait (1.0). Matches EnemyAI's chase speed")]
    [SerializeField] private float fullGaitSpeed = 5.0f;

    [Header("State colour")]
    [Tooltip("How strongly the state colour tints the body. Patrol is white, so it does not tint")]
    [SerializeField] private float stateTint = 0.6f;
    [Tooltip("Glow added on top of the body's own emission for the yellow / red / orange states")]
    [SerializeField] private float stateGlow = 1.5f;

    [Header("Animator parameters")]
    [SerializeField] private string speedParameter = "Speed";
    [SerializeField] private string groundedParameter = "Grounded";
    [SerializeField] private string walkPlaybackParameter = "WalkPlayback";
    [SerializeField] private string runPlaybackParameter = "RunPlayback";

    [Header("Playback rate")]
    [SerializeField] private float minPlaybackSpeed = 0.35f;
    [SerializeField] private float maxPlaybackSpeed = 3.0f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private Animator animator;
    private NavMeshAgent agent;
    private Renderer[] renderers;
    private MaterialPropertyBlock block;
    private Color lastStateColor = new Color(0f, 0f, 0f, 0f);   // Never equals a state colour, so the first call applies

    private int speedHash;
    private int groundedHash;
    private int walkPlaybackHash;
    private int runPlaybackHash;
    private bool hasSpeed;
    private bool hasGrounded;
    private bool hasWalkPlayback;
    private bool hasRunPlayback;

    /// <summary>Receives the ground speeds StageBuilder measured from the clips.</summary>
    public void SetGroundSpeeds(float walkMetersPerSecond, float runMetersPerSecond)
    {
        if (walkMetersPerSecond > 0.1f) walkGroundSpeed = walkMetersPerSecond;

        // A run clip cannot be slower than the walk clip, so such a measurement is ignored
        runGroundSpeed = runMetersPerSecond > Mathf.Max(0.1f, walkGroundSpeed * 1.15f)
            ? runMetersPerSecond
            : Mathf.Max(walkGroundSpeed * 2.6f, 3f);   // Keeps a stale bad value from an older build
    }

    /// <summary>
    /// Paints the EnemyAI state on the whole body (white = patrol, which leaves the ninja
    /// exactly as modelled). Overrides are written through a property block, so the shared
    /// materials are never modified.
    /// </summary>
    public void SetStateColor(Color color)
    {
        if (renderers == null || color == lastStateColor) return;
        lastStateColor = color;

        // White has no saturation, so patrol neither tints nor glows and the eyes keep their own emission
        float saturation = Mathf.Max(color.r, Mathf.Max(color.g, color.b)) -
                           Mathf.Min(color.r, Mathf.Min(color.g, color.b));

        // Patrol writes an empty block, which drops the overrides and restores the model's own materials
        block.Clear();
        if (saturation > 0.01f)
        {
            block.SetColor(BaseColorId, Color.Lerp(Color.white, color, stateTint));
            block.SetColor(EmissionColorId, color * stateGlow);
        }

        foreach (var renderer in renderers) renderer.SetPropertyBlock(block);
    }

    private void Awake()
    {
        animator = GetComponent<Animator>();
        agent = GetComponentInParent<NavMeshAgent>();
        renderers = GetComponentsInChildren<Renderer>(true);
        block = new MaterialPropertyBlock();

        // A saved run speed below the walk speed can only come from a bad measurement,
        // so a guard falls back to a normal run clip speed instead of skating its legs
        if (runGroundSpeed < walkGroundSpeed * 1.15f)
            runGroundSpeed = Mathf.Max(walkGroundSpeed * 2.6f, 3f);

        speedHash = Animator.StringToHash(speedParameter);
        groundedHash = Animator.StringToHash(groundedParameter);
        walkPlaybackHash = Animator.StringToHash(walkPlaybackParameter);
        runPlaybackHash = Animator.StringToHash(runPlaybackParameter);

        if (animator == null) return;

        foreach (var parameter in animator.parameters)
        {
            if (parameter.nameHash == speedHash) hasSpeed = true;
            else if (parameter.nameHash == groundedHash) hasGrounded = true;
            else if (parameter.nameHash == walkPlaybackHash) hasWalkPlayback = true;
            else if (parameter.nameHash == runPlaybackHash) hasRunPlayback = true;
        }
    }

    private void Update()
    {
        if (animator == null || agent == null) return;

        Vector3 velocity = agent.velocity;
        float speed = new Vector2(velocity.x, velocity.z).magnitude;

        // Patrol speed (2) lands in the walk range; search (3) and chase (5) reach the run clip
        if (hasSpeed) animator.SetFloat(speedHash, Mathf.Clamp01(speed / Mathf.Max(0.1f, fullGaitSpeed)));
        if (hasGrounded) animator.SetBool(groundedHash, true);   // Guards never leave the NavMesh

        // Play the clip at the rate that covers the ground actually travelled (no foot sliding)
        if (hasWalkPlayback) animator.SetFloat(walkPlaybackHash, PlaybackFor(speed, walkGroundSpeed));
        if (hasRunPlayback) animator.SetFloat(runPlaybackHash, PlaybackFor(speed, runGroundSpeed));
    }

    private float PlaybackFor(float speed, float clipGroundSpeed)
    {
        return Mathf.Clamp(speed / Mathf.Max(0.1f, clipGroundSpeed), minPlaybackSpeed, maxPlaybackSpeed);
    }
}
