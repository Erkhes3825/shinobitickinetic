using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Shadow Step: when the point under the screen center is in shadow, warp there.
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
    [SerializeField] Transform marker;            // Placeholder object showing the landing spot (a sphere etc.)
    [SerializeField] Renderer markerRenderer;

    [Header("Checks")]
    [SerializeField] LayerMask groundMask;        // Surfaces you can warp onto. 0 = all terrain layers
    [SerializeField] LayerMask occluderMask;      // Shadow occluders. 0 = same as groundMask
    [SerializeField] float maxRange = 25f;        // Distance to search for a warp target from the screen center
    [SerializeField, Range(0f, 1f)] float minGroundNormalY = 0.7f;   // Minimum floor normal Y (1 = straight up; wall sides are excluded)
    [SerializeField] float shadowProbeHeight = 1f;                   // Height above the feet used for the shadow test (same chest height as guard vision)
    [SerializeField, Range(0.5f, 1f)] float clearanceScale = 0.9f;   // Strictness of the landing clearance check
    [SerializeField] bool requireClearPath = true;                   // Never warp through walls or doors

    [Header("Cost")]
    [SerializeField] float cooldown = 0.6f;

    [Header("Input")]
    [SerializeField]
    InputAction stepAction = new InputAction("ShadowStep", InputActionType.Button, "<Keyboard>/f");

    // Reused RaycastNonAlloc buffer (avoids GC)
    static readonly RaycastHit[] AimHits = new RaycastHit[32];
    static readonly RaycastHit[] PathHits = new RaycastHit[32];
    static readonly Collider[] FitHits = new Collider[16];

    static readonly int BaseColorID = Shader.PropertyToID("_BaseColor");
    static readonly int ColorID = Shader.PropertyToID("_Color");

    CharacterController cc;
    ShinobiPlayerController playerController;
    LayerMask aimMask;      // Effective groundMask (surfaces you can warp onto)
    LayerMask solidMask;    // All terrain (excluding player, guards, UI). Used for wall/overlap checks
    LayerMask fitMask;      // solidMask + guards (landing clearance check)
    float nextStepTime;
    Vector3 targetPoint;
    bool targetValid;
    MaterialPropertyBlock mpb;

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        playerController = GetComponent<ShinobiPlayerController>();
        if (aimCamera == null) aimCamera = Camera.main;

        // Auto when 0 (values set in the Inspector win)
        if (groundMask.value == 0) groundMask = BuildSolidMask();
        if (occluderMask.value == 0) occluderMask = groundMask;

        aimMask = groundMask;
        solidMask = BuildSolidMask();   // Wall/overlap checks always use all terrain regardless of groundMask
        fitMask = solidMask.value | EnemyLayerMask().value;

        mpb = new MaterialPropertyBlock();
        HideMarker();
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
        targetValid = false;

        // Point at nothing when there is no camera or the game is over
        if (aimCamera == null || (GameManager.Instance != null && !GameManager.Instance.IsPlaying))
        {
            HideMarker();
            return;
        }

        Ray ray = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (!TryGetAimHit(ray, out RaycastHit hit))
        {
            HideMarker();
            return;
        }

        Vector3 feet = hit.point + hit.normal * 0.05f;
        targetPoint = feet;

        bool isFloor = hit.normal.y >= minGroundNormalY;                      // Never warp onto wall sides
        bool inRange = Vector3.Distance(transform.position, feet) <= maxRange + 0.5f;
        bool inShadow = IsInShadowAt(feet);
        bool canFit = HasRoomAt(feet);
        bool pathClear = !requireClearPath || HasClearPathTo(feet);

        targetValid = isFloor && inRange && inShadow && canFit && pathClear;

        ShowMarker(feet, targetValid);
    }

    /// <summary>Nearest non-self collider hit by the center ray.</summary>
    bool TryGetAimHit(Ray ray, out RaycastHit result)
    {
        result = default;

        int count = Physics.RaycastNonAlloc(ray, AimHits, maxRange, aimMask, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            RaycastHit h = AimHits[i];
            if (h.collider == null) continue;
            if (IsSelf(h.collider.transform)) continue;
            if (IsMarker(h.collider.transform)) continue;
            if (h.distance >= nearest) continue;

            nearest = h.distance;
            result = h;
            found = true;
        }

        return found;
    }

    /// <summary>Whether that point is in shadow, using the same rule as guard vision (ShadowUtility).</summary>
    bool IsInShadowAt(Vector3 feet)
    {
        Vector3 probe = feet + Vector3.up * shadowProbeHeight;
        return ShadowUtility.IsInShadow(probe, LightRegistry.All, occluderMask);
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

    void OnStep(InputAction.CallbackContext _)
    {
        if (PauseMenu.IsOpen || TitleScreen.IsOpen) return;
        if (!targetValid || Time.time < nextStepTime) return;
        nextStepTime = Time.time + cooldown;
        Teleport(targetPoint);
    }

    void Teleport(Vector3 feetPosition)
    {
        // transform.position is the capsule center, not the feet.
        // Compute the center so the feet land on the target (keeps the body above ground)
        Vector3 pivotOffset = Vector3.up * (cc.height * 0.5f - cc.center.y);
        Vector3 pivotPosition = feetPosition + pivotOffset + Vector3.up * (cc.skinWidth + 0.01f);

        // The CharacterController must be disabled to move the transform directly
        cc.enabled = false;
        transform.position = pivotPosition;
        cc.enabled = true;

        if (playerController != null) playerController.ResetVerticalVelocity();

        targetValid = false;
        HideMarker();

        // TODO: vanish/appear VFX, SFX, brief invulnerability
    }

    /// <summary>True when a shadow target is under the reticle and the cooldown is over (used by the HUD).</summary>
    public bool StepReady => targetValid && Time.time >= nextStepTime;

    // ---------- Marker ----------
    void ShowMarker(Vector3 position, bool valid)
    {
        if (marker == null) return;

        if (!marker.gameObject.activeSelf) marker.gameObject.SetActive(true);
        marker.position = position + Vector3.up * 0.02f;

        if (markerRenderer == null) return;
        Color color = valid ? Color.cyan : Color.red;
        markerRenderer.GetPropertyBlock(mpb);
        mpb.SetColor(BaseColorID, color);   // URP Lit
        mpb.SetColor(ColorID, color);       // Compatibility
        markerRenderer.SetPropertyBlock(mpb);
    }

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
