using UnityEngine;

/// <summary>
/// Small driver that animates humanoid models (Mixamo etc.).
/// It writes these parameters on the PlayerAnimator.controller built by StageBuilder:
///   Speed(float)         gait: 0 = idle / 0.5 = walk / 1 = full run
///   Grounded(bool)       whether the character is grounded
///   Dashing(bool)        whether the teleport dash is active
///   WalkPlayback(float)  playback rate of the walk clip
///   RunPlayback(float)   playback rate of the run clip
///
/// Foot sliding is prevented by matching the two speeds exactly:
///  - StageBuilder measures how fast each clip walks the ground at 1x (metres per second).
///  - The base move speed is aligned to the run clip, so the body never outruns its legs.
///  - Every frame each clip is played at "body speed / clip ground speed", so the planted
///    foot stays glued to the ground at any speed.
/// It runs without warnings on controllers that lack these parameters.
/// </summary>
[RequireComponent(typeof(Animator))]
public class ShinobiLocomotion : MonoBehaviour
{
    [Header("Animation and move speed (StageBuilder writes measured values)")]
    [Tooltip("Ground speed of the walk clip at 1x playback [m/s]")]
    [SerializeField] private float walkGroundSpeed = 1.2f;
    [Tooltip("Ground speed of the run clip at 1x playback [m/s]")]
    [SerializeField] private float runGroundSpeed = 3.3f;
    [Tooltip("Run clip playback rate at full speed. 1 keeps the legs at their natural cadence")]
    [SerializeField] private float playbackAtFullSpeed = 1.0f;
    [Tooltip("Bounds when aligning the move speed to the animation [m/s]")]
    [SerializeField] private float minAlignedMoveSpeed = 1.5f;
    [SerializeField] private float maxAlignedMoveSpeed = 8.0f;
    [Tooltip("Align the base move speed with the animation, removing foot sliding")]
    [SerializeField] private bool alignMoveSpeedToAnimation = true;

    [Header("Playback rate")]
    [SerializeField] private float minPlaybackSpeed = 0.1f;
    [SerializeField] private float maxPlaybackSpeed = 6.0f;

    [Header("Gait switching")]
    [SerializeField] private float gaitDamping = 0.08f;
    [SerializeField] private float dashSpeedThreshold = 14.0f;         // Detects the teleport dash (40)

    [Header("Animator parameter names")]
    [SerializeField] private string speedParameter = "Speed";
    [SerializeField] private string groundedParameter = "Grounded";
    [SerializeField] private string dashParameter = "Dashing";
    [SerializeField] private string walkPlaybackParameter = "WalkPlayback";
    [SerializeField] private string runPlaybackParameter = "RunPlayback";

    [Header("Debug")]
    [SerializeField] private bool logFootSync = false;

    private Animator animator;
    private CharacterController controller;
    private ShinobiPlayerController player;

    private int speedHash;
    private int groundedHash;
    private int dashHash;
    private int walkPlaybackHash;
    private int runPlaybackHash;
    private bool hasSpeed;
    private bool hasGrounded;
    private bool hasDash;
    private bool hasWalkPlayback;
    private bool hasRunPlayback;

    private float walkPlayback = 1f;
    private float runPlayback = 1f;
    private float gait;
    private float nextLogTime;

    /// <summary>
    /// Receives the ground speeds StageBuilder measured from the clips as initial values.
    /// Values of 0 or less (not measurable) leave the defaults untouched.
    /// </summary>
    public void SetGroundSpeeds(float walkMetersPerSecond, float runMetersPerSecond)
    {
        if (walkMetersPerSecond > 0.1f) walkGroundSpeed = walkMetersPerSecond;

        // A run clip cannot be slower than the walk clip, so such a measurement is ignored
        runGroundSpeed = runMetersPerSecond > Mathf.Max(0.1f, walkGroundSpeed * 1.15f)
            ? runMetersPerSecond
            : Mathf.Max(walkGroundSpeed * 2.6f, 3f);
    }

    private void Awake()
    {
        animator = GetComponent<Animator>();
        controller = GetComponentInParent<CharacterController>();
        player = GetComponentInParent<ShinobiPlayerController>();

        // A saved run speed below the walk speed can only come from a bad measurement
        if (runGroundSpeed < walkGroundSpeed * 1.15f)
            runGroundSpeed = Mathf.Max(walkGroundSpeed * 2.6f, 3f);

        speedHash = Animator.StringToHash(speedParameter);
        groundedHash = Animator.StringToHash(groundedParameter);
        dashHash = Animator.StringToHash(dashParameter);
        walkPlaybackHash = Animator.StringToHash(walkPlaybackParameter);
        runPlaybackHash = Animator.StringToHash(runPlaybackParameter);

        if (animator == null) return;

        foreach (var parameter in animator.parameters)
        {
            if (parameter.nameHash == speedHash) hasSpeed = true;
            else if (parameter.nameHash == groundedHash) hasGrounded = true;
            else if (parameter.nameHash == dashHash) hasDash = true;
            else if (parameter.nameHash == walkPlaybackHash) hasWalkPlayback = true;
            else if (parameter.nameHash == runPlaybackHash) hasRunPlayback = true;
        }
    }

    private void Start()
    {
        AlignMoveSpeedToAnimation();
    }

    private void Update()
    {
        if (animator == null || controller == null) return;

        Vector3 velocity = controller.velocity;
        Vector3 planar = new Vector3(velocity.x, 0f, velocity.z);
        float speed = planar.magnitude;

        // CharacterController.isGrounded flickers to false while running, so a small
        // downward fall is treated as grounded to avoid false switches to the air state
        bool grounded = controller.isGrounded || (velocity.y < 0f && velocity.y > -6f);

        gait = GaitValue(speed);
        if (hasSpeed) animator.SetFloat(speedHash, gait, gaitDamping, Time.deltaTime);

        walkPlayback = PlaybackFor(speed, walkGroundSpeed);
        runPlayback = PlaybackFor(speed, runGroundSpeed);
        if (hasWalkPlayback) animator.SetFloat(walkPlaybackHash, walkPlayback);
        if (hasRunPlayback) animator.SetFloat(runPlaybackHash, runPlayback);

        if (hasGrounded) animator.SetBool(groundedHash, grounded);
        if (hasDash) animator.SetBool(dashHash, speed >= dashSpeedThreshold);

        if (logFootSync) LogFootSync(speed, grounded);
    }

    // Align the base move speed to the run clip, so the body never travels faster than the
    // legs can push. Running faster than the clip makes it look like the feet are skating.
    private void AlignMoveSpeedToAnimation()
    {
        if (!alignMoveSpeedToAnimation || player == null) return;

        float clipSpeed = runGroundSpeed > 0.5f ? runGroundSpeed : 3.3f;
        float aligned = Mathf.Clamp(clipSpeed * playbackAtFullSpeed, minAlignedMoveSpeed, maxAlignedMoveSpeed);

        // Raise as well as lower: a bad measurement may have left the speed too far off
        if (Mathf.Abs(player.MoveSpeed - aligned) <= 0.05f) return;

        Debug.Log($"[ShinobiLocomotion] Move speed {player.MoveSpeed:F2} -> {aligned:F2} m/s " +
                  $"(run clip at 1x is {clipSpeed:F2} m/s x {playbackAtFullSpeed:F2})");
        player.SetMoveSpeed(aligned);
    }

    // Gait value: 0 = idle, 0.5 = walk clip ground speed, 1 = full run.
    // This makes the controller thresholds (0.6 for Walk->Run, 0.55 for Run->Walk)
    // follow the gait instead of absolute speeds.
    private float GaitValue(float speed)
    {
        float walk = Mathf.Max(0.2f, walkGroundSpeed);
        float runTarget = Mathf.Max(walk + 0.5f, runGroundSpeed * playbackAtFullSpeed);

        if (speed <= walk) return 0.5f * Mathf.Clamp01(speed / walk);

        return 0.5f + 0.5f * Mathf.Clamp01((speed - walk) / (runTarget - walk));
    }

    // The clip plays as fast as the body travels over it, so the planted foot does not slide
    private float PlaybackFor(float speed, float clipGroundSpeed)
    {
        if (clipGroundSpeed < 0.01f) return 1f;
        return Mathf.Clamp(speed / clipGroundSpeed, minPlaybackSpeed, maxPlaybackSpeed);
    }

    /// <summary>
    /// Finds a foot bone on any humanoid rig: by name, or through the Avatar.</summary>
    /// <remarks>StageBuilder measures the clips with the same bones this driver would use.</remarks>
    public static Transform FindFoot(Transform root, Animator animator, string side)
    {
        string wanted = side + "foot";
        foreach (var child in root.GetComponentsInChildren<Transform>())
        {
            // "mixamorig:LeftFoot", and the voxel rig's "Left_Foot-global" / "Left_Foot-local"
            string name = child.name.ToLowerInvariant()
                .Replace(":", string.Empty).Replace("_", string.Empty)
                .Replace(" ", string.Empty).Replace("-", string.Empty)
                .Replace("global", string.Empty).Replace("local", string.Empty);
            if (name.EndsWith(wanted)) return child;
        }

        if (animator == null || !animator.isHuman) return null;
        return side == "left"
            ? animator.GetBoneTransform(HumanBodyBones.LeftFoot)
            : animator.GetBoneTransform(HumanBodyBones.RightFoot);
    }

    private void LogFootSync(float speed, bool grounded)
    {
        if (Time.unscaledTime < nextLogTime) return;
        nextLogTime = Time.unscaledTime + 3f;
        if (speed < 0.3f) return;

        Debug.Log($"[ShinobiLocomotion] speed={speed:F2}m/s walkPB={walkPlayback:F2} runPB={runPlayback:F2} " +
                  $"gait={gait:F2} grounded={grounded} walkClip={walkGroundSpeed:F2} runClip={runGroundSpeed:F2}");
    }
}
