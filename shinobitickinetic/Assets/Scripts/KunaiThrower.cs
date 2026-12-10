using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Throws a kunai toward the screen center (reticle). Attach it to the player.
/// The spawn point is computed as "player chest height + a bit forward along the aim",
/// so no muzzle object is needed.
/// </summary>
public class KunaiThrower : MonoBehaviour
{
    [Header("References")]
    [SerializeField] Camera aimCamera;
    [SerializeField] Kunai kunaiPrefab;

    [Header("Spawn")]
    [SerializeField] float spawnHeight = 0.5f;     // Height above the player origin (the capsule origin is its center, 0.5 is the chest)
    [SerializeField] float spawnForward = 0.8f;    // How far forward along the aim direction to spawn it
    [SerializeField] bool faceAimWhenThrowing = true;  // Face the aim direction when throwing

    [Header("Settings")]
    [SerializeField] float throwSpeed = 50f;
    [SerializeField] float cooldown = 0.4f;
    [SerializeField] float maxAimDistance = 60f;
    [SerializeField] bool limitDownAngle = true;   // Never throw too far downward
    [SerializeField] float maxDownAngle = 10f;     // Downward limit in degrees; aiming at the ground in front will not go past it
    [SerializeField] LayerMask aimMask = ~0;       // Aim and hit layers. Environment + Breakable (add Enemy to hit guards)

    [Header("Debug")]
    [SerializeField] bool logThrowSource = true;   // Log which key/button threw the kunai

    // Inputs are defined in code so inspector-saved bindings cannot drift
    readonly InputAction throwAction = new InputAction("Throw", InputActionType.Button);

    float nextThrowTime;

    void Awake()
    {
        if (aimCamera == null) aimCamera = Camera.main;

        // Throw: left mouse click or gamepad right trigger only
        throwAction.AddBinding("<Mouse>/leftButton");
        throwAction.AddBinding("<Gamepad>/rightTrigger");

        ShinobiBindings.Register("throw", "Kunai", throwAction, 0, 1);
    }

    void OnEnable()
    {
        throwAction.Enable();
        throwAction.performed += OnThrow;
    }

    void OnDisable()
    {
        throwAction.performed -= OnThrow;
        throwAction.Disable();
    }

    void OnThrow(InputAction.CallbackContext ctx)
    {
        if (logThrowSource && ctx.control != null)
            Debug.Log($"[KunaiThrower] Throw trigger: {ctx.control.path}");

        TryThrow();
    }

    /// <summary>Throws when the cooldown is over. Used by the mouse/trigger and by voice
    /// control (ShinobiVoice).</summary>
    public bool TryThrow()
    {
        if (Time.time < nextThrowTime || kunaiPrefab == null || aimCamera == null) return false;
        if (Cursor.lockState != CursorLockMode.Locked) return false;   // Do not throw while the cursor is unlocked
        nextThrowTime = Time.time + cooldown;
        ShinobiAudio.Throw(transform.position);

        // Exclude the player's own layer from aiming and hits (guards against a bad aim mask).
        // If it is still on Default, excluding it would also exclude walls, so do nothing
        int selfLayer = gameObject.layer;
        LayerMask mask = selfLayer == 0 ? aimMask : (LayerMask)(aimMask.value & ~(1 << selfLayer));

        // Find the point the screen center points at
        Ray ray = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        bool aimHit = Physics.Raycast(ray, out RaycastHit hit, maxAimDistance, mask, QueryTriggerInteraction.Ignore);
        Vector3 target = aimHit ? hit.point : ray.origin + ray.direction * maxAimDistance;

        // Direction from the spawn point (player chest) to the aim point
        Vector3 origin = transform.position + Vector3.up * spawnHeight;
        Vector3 toTarget = target - origin;
        Vector3 dir = toTarget.normalized;

        // If the aim ends up behind or beside the player (standing next to a wall), throw along the camera
        if (toTarget.sqrMagnitude < 0.01f || Vector3.Dot(dir, ray.direction) < 0.3f)
            dir = ray.direction;

        // Clamp steep downward aims so it does not stick into the ground in front
        float downAngleBefore = Mathf.Asin(Mathf.Clamp(-dir.y, -1f, 1f)) * Mathf.Rad2Deg;
        if (limitDownAngle && downAngleBefore > maxDownAngle)
        {
            Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
            if (flatDir.sqrMagnitude > 0.0001f)
            {
                float a = maxDownAngle * Mathf.Deg2Rad;
                dir = (flatDir.normalized * Mathf.Cos(a) + Vector3.down * Mathf.Sin(a)).normalized;
            }
        }

        if (logThrowSource)
        {
            float downAngleAfter = Mathf.Asin(Mathf.Clamp(-dir.y, -1f, 1f)) * Mathf.Rad2Deg;
            string aimName = aimHit ? hit.collider.name : "nothing";
            Debug.Log($"[KunaiThrower] Aim target: {aimName} / downward {downAngleBefore:F1}° -> {downAngleAfter:F1}°");
        }

        // Spawn a bit forward along the aim, but never past a nearby target
        float forward = Mathf.Min(spawnForward, toTarget.magnitude * 0.5f);
        Vector3 spawnPos = origin + dir * forward;

        // Turn the player toward the throw direction (horizontal)
        if (faceAimWhenThrowing)
        {
            Vector3 flat = new Vector3(dir.x, 0f, dir.z);
            if (flat.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(flat);
        }

        Kunai k = Instantiate(kunaiPrefab, spawnPos, Quaternion.LookRotation(dir));
        // Only layers in the mask are hit (never the caster)
        k.Launch(dir * throwSpeed, mask);
        return true;
    }

    /// <summary>True when the throw cooldown is over (used by the HUD).</summary>
    public bool ThrowReady => Time.time >= nextThrowTime;

    /// <summary>Seconds left on the throw cooldown (used by the HUD).</summary>
    public float ThrowCooldown => Mathf.Max(0f, nextThrowTime - Time.time);

    // Yellow sphere showing the spawn point when selected
    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Vector3 p = transform.position + Vector3.up * spawnHeight + transform.forward * spawnForward;
        Gizmos.DrawWireSphere(p, 0.1f);
    }
}