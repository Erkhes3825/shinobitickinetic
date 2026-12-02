using UnityEngine;

/// <summary>
/// Throwable kunai. Instead of using physics, it probes the path every frame
/// and flies straight. On impact it sticks into the spot and stops.
/// Breakable lights get Break().
/// It never collides with the player's own body, so it is not deflected.
/// </summary>
public class Kunai : MonoBehaviour
{
    [Header("Lifetime")]
    [SerializeField] float lifetime = 8f;          // Lifetime while flying (when nothing is hit)
    [SerializeField] float stuckLifetime = 10f;    // Time to live after it sticks

    [Header("Embedding")]
    [SerializeField] float tipOffset = 0.25f;      // Length from the kunai center to the tip (0.25 for a 0.5 cube)
    [SerializeField] float embedDepth = 0.15f;     // How deep the tip sinks into the surface
    [SerializeField] float hitRadius = 0.05f;      // Hit thickness (larger hits thin objects more easily)

    [Header("Debug")]
    [SerializeField] bool logHits = true;          // Log the hit object and distance to the Console

    Vector3 direction;
    float speed;
    LayerMask hitMask;
    bool flying;
    Vector3 launchPos;

    void Awake()
    {
        // Do not use physics. Disable any Rigidbody / Collider left on the prefab
        var rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = true;
            rb.useGravity = false;
        }
        foreach (var c in GetComponentsInChildren<Collider>())
            c.enabled = false;
    }

    /// <param name="velocity">Flight direction and speed</param>
    /// <param name="mask">Layers to hit (the caster's body is excluded)</param>
    public void Launch(Vector3 velocity, LayerMask mask)
    {
        speed = velocity.magnitude;
        direction = velocity.normalized;
        hitMask = mask;
        launchPos = transform.position;
        transform.rotation = Quaternion.LookRotation(direction);
        flying = true;
        Invoke(nameof(DestroySelf), lifetime);
    }

    void Update()
    {
        if (!flying) return;

        float step = speed * Time.deltaTime;
        Vector3 tip = transform.position + direction * tipOffset;

        // Probe from the tip along this frame's travel distance
        if (Physics.SphereCast(tip, hitRadius, direction, out RaycastHit hit, step,
                               hitMask, QueryTriggerInteraction.Ignore))
        {
            Stick(hit);
            return;
        }

        transform.position += direction * step;
    }

    void Stick(RaycastHit hit)
    {
        flying = false;

        if (logHits)
        {
            float dist = Vector3.Distance(launchPos, hit.point);
            Debug.Log($"[Kunai] Hit: {hit.collider.name} (distance {dist:F1} m)");
        }

        var breakable = hit.collider.GetComponentInParent<BreakableLight>();
        if (breakable != null) breakable.Break();

        ShinobiAudio.Impact(hit.point);
        ShinobiVfx.Sparks(hit.point, 5);

        // Place it so the tip sinks into the hit point
        transform.position = hit.point - direction * (tipOffset - embedDepth);

        // Stop the flight timer and switch to the stuck lifetime
        CancelInvoke(nameof(DestroySelf));
        Invoke(nameof(DestroySelf), stuckLifetime);
    }

    void DestroySelf()
    {
        Destroy(gameObject);
    }
}