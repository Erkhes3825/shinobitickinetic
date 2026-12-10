using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Shadow Step: when the point under the screen center is in shadow, warp there.
/// Aim assist makes the search forgiving: a fat probe plus a small ring of samples around the
/// reticle, so the shadow does not have to be pixel-perfect under the crosshair.
/// Attach it to the player (with a CharacterController).
///
/// The layers used for checks can be set in the Inspector. When 0 they are
/// chosen automatically, so it works whether the terrain is on Default or
/// Environment.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class ShadowStepAbility : MonoBehaviour
{
    [Header("References")]
    [SerializeField] Camera aimCamera;
    [SerializeField] Transform marker;            // Old landing-sphere placeholder; kept disabled (see Awake)

    [Header("Checks")]
    [SerializeField] LayerMask groundMask;        // Surfaces you can warp onto. 0 = all terrain layers
    [SerializeField] LayerMask occluderMask;      // Shadow occluders. 0 = same as groundMask
    [SerializeField] float maxRange = 25f;        // Distance to search for a warp target from the screen center

    [Header("Aim assist")]
    [Tooltip("Fraction of the screen height searched around the reticle when the exact aim point is not a " +
             "valid landing spot (0 = off). 0.12 is about 130 px at 1080p.")]
    [SerializeField, Range(0f, 0.4f)] float aimAssistRadius = 0.12f;
    [Tooltip("Rings of sample points tried around the reticle, nearest first (8 points per ring).")]
    [SerializeField, Range(0, 4)] int aimAssistRings = 2;
    [Tooltip("Radius of the aim probe. A fatter probe ignores thin gaps, railings and edges, so a near miss still counts.")]
    [SerializeField, Range(0f, 1f)] float aimProbeRadius = 0.35f;

    [SerializeField, Range(0f, 1f)] float minGroundNormalY = 0.7f;   // Minimum floor normal Y (1 = straight up; wall sides are excluded)
    [SerializeField] float shadowProbeHeight = 1f;                   // Height above the feet used for the shadow test (same chest height as guard vision)
    [SerializeField, Range(0.5f, 1f)] float clearanceScale = 0.9f;   // Strictness of the landing clearance check
    [SerializeField] bool requireClearPath = true;                   // Never warp through walls or doors

    [Header("Cost")]
    [SerializeField] float cooldown = 0.6f;

    [Header("Input")]
    [SerializeField]
    InputAction stepAction = new InputAction("ShadowStep", InputActionType.Button, "<Keyboard>/f");

    const int AssistSamplesPerRing = 8;
    const int MaxAssistRings = 4;

    // Reused RaycastNonAlloc buffer (avoids GC)
    static readonly RaycastHit[] AimHits = new RaycastHit[32];
    static readonly RaycastHit[] PathHits = new RaycastHit[32];
    static readonly Collider[] FitHits = new Collider[16];

    CharacterController cc;
    ShinobiPlayerController playerController;
    LayerMask aimMask;      // Effective groundMask (surfaces you can warp onto)
    LayerMask solidMask;    // All terrain (excluding player, guards, UI). Used for wall/overlap checks
    LayerMask fitMask;      // solidMask + guards (landing clearance check)
    float nextStepTime;
    Vector3 targetPoint;
    bool targetValid;
    int stepsTaken;

    void Awake()
    {
        // The gamepad needs a warp button too; it sits next to the other face buttons.
        if (stepAction.bindings.Count == 1)
            stepAction.AddBinding("<Gamepad>/buttonWest");

        cc = GetComponent<CharacterController>();
        playerController = GetComponent<ShinobiPlayerController>();
        if (aimCamera == null) aimCamera = Camera.main;

        // Auto when 0 (values set in the Inspector win)
        if (groundMask.value == 0) groundMask = BuildSolidMask();
        if (occluderMask.value == 0) occluderMask = groundMask;

        aimMask = groundMask;
        solidMask = BuildSolidMask();   // Wall/overlap checks always use all terrain regardless of groundMask
        fitMask = solidMask.value | EnemyLayerMask().value;

        HideMarker();   // The landing marker is never shown (see HideMarker)
    }

    // Hit terrain whether it is on Default or Environment
    static LayerMask BuildSolidMask()
    {
        int mask = Physics.DefaultRaycastLayers;   // Every layer except Ignore Raycast
        mask &= ~(1 << 3);                         // Player
        int ui = LayerMask.NameToLayer("UI");
        if (ui >= 0) mask &= ~(1 << ui);
        mask &= ~EnemyLayerMask().value;
        return mask;
    }

    static LayerMask EnemyLayerMask()
    {
        int enemy = LayerMask.NameToLayer("Enemy");
        return enemy >= 0 ? (1 << enemy) : 0;
    }

    void OnEnable()
    {
        ShinobiBindings.Register("step", "Shadow Step", stepAction, 0, 1);
        stepAction.Enable();
        stepAction.performed += OnStep;
    }

    void OnDisable()
    {
        stepAction.performed -= OnStep;
        stepAction.Disable();
        targetValid = false;
        HideMarker();
    }

    void Update()
    {
        UpdateAim();
    }

    void UpdateAim()
    {
        // Point at nothing when there is no camera or the game is over
        if (aimCamera == null || (GameManager.Instance != null && !GameManager.Instance.IsPlaying))
        {
            targetValid = false;
            HideMarker();
            return;
        }

        targetValid = TryFindTarget(out targetPoint);
    }

    /// <summary>
    /// Finds a landing point for the reticle. The exact aim point is tried first; when it is not
    /// a valid spot (a wall, a guard, or a lit patch), rings of samples around the reticle are
    /// tried, nearest first, so aiming roughly at a shadow is enough.
    /// </summary>
    bool TryFindTarget(out Vector3 feet)
    {
        feet = default;

        if (TryEvaluateAimPoint(aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)), out feet))
            return true;

        // The options screen can turn the assist off for players who want a strict reticle.
        int rings = GameOptions.AimAssist ? Mathf.Clamp(aimAssistRings, 0, MaxAssistRings) : 0;
        if (aimAssistRadius <= 0f || rings == 0) return false;

        // Keep the sample ring round on screen instead of stretched by the aspect ratio
        float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 1f;
        float xScale = aspect > 0.01f ? 1f / aspect : 1f;

        for (int ring = 1; ring <= rings; ring++)
        {
            float radius = aimAssistRadius * ring / rings;
            for (int i = 0; i < AssistSamplesPerRing; i++)
            {
                // Offset every other ring by half a step so the samples do not line up
                float angle = (i + 0.5f * (ring & 1)) * Mathf.PI * 2f / AssistSamplesPerRing;
                Vector2 viewport = new Vector2(
                    0.5f + Mathf.Cos(angle) * radius * xScale,
                    0.5f + Mathf.Sin(angle) * radius);

                if (TryEvaluateAimPoint(aimCamera.ViewportPointToRay(viewport), out feet))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Every check a landing point has to pass, shared by the reticle and the assist samples.</summary>
    bool TryEvaluateAimPoint(Ray ray, out Vector3 feet)
    {
        feet = default;
        if (!TryGetAimHit(ray, out RaycastHit hit)) return false;

        feet = hit.point + hit.normal * 0.05f;

        if (hit.normal.y < minGroundNormalY) return false;                              // Never warp onto wall sides
        if (Vector3.Distance(transform.position, feet) > maxRange + 0.5f) return false;
        if (!IsInShadowAt(feet)) return false;
        if (!HasRoomAt(feet)) return false;
        if (requireClearPath && !HasClearPathTo(feet)) return false;

        return true;
    }

    /// <summary>Nearest non-self collider hit by the aim ray (a fat probe when aimProbeRadius is above 0).</summary>
    bool TryGetAimHit(Ray ray, out RaycastHit result)
    {
        result = default;

        int count = aimProbeRadius > 0f
            ? Physics.SphereCastNonAlloc(ray, aimProbeRadius, AimHits, maxRange, aimMask, QueryTriggerInteraction.Ignore)
            : Physics.RaycastNonAlloc(ray, AimHits, maxRange, aimMask, QueryTriggerInteraction.Ignore);

        float nearest = float.MaxValue;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            RaycastHit h = AimHits[i];
            if (h.collider == null) continue;
            if (IsSelf(h.collider.transform)) continue;
            if (IsMarker(h.collider.transform)) continue;
            if (h.distance <= 0.01f) continue;               // The camera is clipped into this collider; no usable point
            if (h.normal.y < minGroundNormalY) continue;     // Wall sides never count, even when the fat probe grazes them first
            if (h.distance >= nearest) continue;

            nearest = h.distance;
            result = h;
            found = true;
        }

        return found;
    }

    /// <summary>Whether that point counts as shadowed: chest height (guard vision) or right at the floor.</summary>
    bool IsInShadowAt(Vector3 feet)
    {
        if (ShadowUtility.IsInShadow(feet + Vector3.up * shadowProbeHeight, LightRegistry.All, occluderMask))
            return true;

        // At the edge of a lamp's shadow only the floor is dark, but that dark patch is exactly
        // what the player is aiming at, so it counts too.
        return ShadowUtility.IsInShadow(feet + Vector3.up * 0.2f, LightRegistry.All, occluderMask);
    }

    /// <summary>Whether the player can stand there without overlapping anything.</summary>
    bool HasRoomAt(Vector3 feet)
    {
        Vector3 bottom = feet + Vector3.up * (cc.radius + 0.05f);
        Vector3 top = feet + Vector3.up * (cc.height - cc.radius);
        float radius = cc.radius * clearanceScale;

        // Never count the player's own body as an obstacle
        int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, FitHits, fitMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider c = FitHits[i];
            if (c == null || c.transform == null) continue;
            if (IsSelf(c.transform)) continue;
            if (IsMarker(c.transform)) continue;
            return false;   // Overlapping a wall or a guard
        }

        return true;
    }

    /// <summary>Whether the path to the landing point is unobstructed (prevents warping through walls).</summary>
    bool HasClearPathTo(Vector3 feet)
    {
        Vector3 start = transform.position + Vector3.up * 0.1f;
        Vector3 end = feet + Vector3.up * (cc.height * 0.5f - cc.center.y);

        Vector3 delta = end - start;
        float distance = delta.magnitude;
        if (distance < 0.05f) return true;

        int count = Physics.RaycastNonAlloc(new Ray(start, delta / distance), PathHits,
                                            distance, solidMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = PathHits[i];
            if (h.collider == null) continue;
            if (IsSelf(h.collider.transform)) continue;
            if (IsMarker(h.collider.transform)) continue;
            return false;   // Something blocks the path
        }

        return true;
    }

    /// <summary>True when the collider belongs to the player.</summary>
    bool IsSelf(Transform t)
    {
        return t == transform || t.IsChildOf(transform);
    }

    /// <summary>True when the collider belongs to the landing marker.</summary>
    bool IsMarker(Transform t)
    {
        return marker != null && (t == marker || t.IsChildOf(marker));
    }

    void OnStep(InputAction.CallbackContext _) => TryStep();

    /// <summary>Warp to the reticle when it has a shadowed landing spot. Used by the key and
    /// by voice control (ShinobiVoice).</summary>
    public bool TryStep()
    {
        if (PauseMenu.IsOpen || TitleScreen.IsOpen) return false;
        if (!targetValid || Time.time < nextStepTime) return false;

        nextStepTime = Time.time + cooldown;
        Teleport(targetPoint);
        return true;
    }

    void Teleport(Vector3 feetPosition)
    {
        Vector3 from = transform.position;

        // transform.position is the capsule center, not the feet.
        // Compute the center so the feet land on the target (keeps the body above ground)
        Vector3 pivotOffset = Vector3.up * (cc.height * 0.5f - cc.center.y);
        Vector3 pivotPosition = feetPosition + pivotOffset + Vector3.up * (cc.skinWidth + 0.01f);

        // The CharacterController must be disabled to move the transform directly
        cc.enabled = false;
        transform.position = pivotPosition;
        cc.enabled = true;

        if (playerController != null) playerController.ResetVerticalVelocity();

        stepsTaken++;

        // Smoke at both ends makes the warp readable, not a teleport glitch.
        ShinobiVfx.Smoke(from + Vector3.up * 0.3f, 0.26f, 6);
        ShinobiVfx.Smoke(feetPosition + Vector3.up * 0.3f, 0.30f, 7);
        ShinobiAudio.Warp(feetPosition);

        // The spot you warped into is the cover the retry offer returns you to.
        if (GameManager.Instance != null)
            GameManager.Instance.SetCheckpoint(pivotPosition, transform.rotation);

        targetValid = false;
        HideMarker();
    }

    /// <summary>How many warps this run has made (used by the first-run hints).</summary>
    public int StepsTaken => stepsTaken;

    /// <summary>Whether the reticle currently has a valid shadowed landing spot.</summary>
    public bool HasTarget => targetValid;

    /// <summary>True when a shadow target is under the reticle and the cooldown is over (used by the HUD).</summary>
    public bool StepReady => targetValid && Time.time >= nextStepTime;

    // ---------- Marker ----------
    // The landing sphere is deliberately never drawn: it sat on the aim point and hid both
    // the target and the reticle, which made aiming worse. Readiness is still reported by
    // the HUD's SHADOW STEP row, which reads StepReady.
    void HideMarker()
    {
        if (marker != null && marker.gameObject.activeSelf)
            marker.gameObject.SetActive(false);
    }

    // Gizmo showing the warp range in the Scene view
    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, maxRange);
    }
}
