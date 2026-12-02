using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Patrolling guard with a flashlight.
/// Awareness rises when the player is inside the view cone, unobstructed and lit,
/// and the player stays hidden in shadow until very close.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class EnemyAI : MonoBehaviour
{
    enum State { Patrol, Suspicious, Chase, Search }

    [Header("References")]
    [SerializeField] Transform player;
    [SerializeField] Transform eyes;              // Eye position. The flashlight (Spot Light) is attached here too
    [SerializeField] Transform[] waypoints;
    [SerializeField] GuardAnimator visuals;       // Ninja body: shows the state as a color (optional)
    [SerializeField] Renderer statusRenderer;     // Capsule fallback when there is no ninja body

    [Header("Vision")]
    [SerializeField] float viewDistance = 12f;
    [SerializeField] float viewAngle = 70f;       // Full angle. Match the Spot Light angle
    [SerializeField] float shadowDetectRange = 2f; // Spots the player this close even inside shadow
    [SerializeField] LayerMask occluderMask;      // Occluders. When 0 this is filled automatically (all terrain layers)

    [Header("Awareness")]
    [SerializeField] float gainPerSecond = 1.0f;  // Up to 2x faster when close
    [SerializeField] float decayPerSecond = 0.4f;
    [SerializeField] float suspiciousThreshold = 0.3f;

    [Header("Movement")]
    [SerializeField] float patrolSpeed = 2f;
    [SerializeField] float chaseSpeed = 5f;
    [SerializeField] float waitAtWaypoint = 1.5f;
    [SerializeField] float loseSightTime = 3f;
    [SerializeField] float searchWaitTime = 4f;
    [SerializeField] float catchDistance = 1.2f;

    static readonly RaycastHit[] SightHits = new RaycastHit[16];

    NavMeshAgent agent;
    State state = State.Patrol;
    float awareness;          // 0..1
    float timer;
    float lostTimer;
    int waypointIndex;
    Vector3 lastKnownPos;
    Vector3 spawnPosition;
    Quaternion spawnRotation;

    /// <summary>0..1 awareness of the player (used by the HUD).</summary>
    public float Awareness => awareness;

    /// <summary>The guard's eye transform (used by the vision cone).</summary>
    public Transform Eyes => eyes != null ? eyes : transform;

    /// <summary>How far this guard sees (used by the vision cone).</summary>
    public float ViewDistance => viewDistance;

    /// <summary>Full width of the view cone in degrees (used by the vision cone).</summary>
    public float ViewAngle => viewAngle;

    /// <summary>True while this guard is walking to the last known position.</summary>
    public bool IsSearching => state == State.Search;

    /// <summary>True while this guard is actively chasing (used by the HUD).</summary>
    public bool IsChasing => state == State.Chase;

    /// <summary>True while this guard is suspicious or searching (used by the HUD).</summary>
    public bool IsSuspicious => state == State.Suspicious || state == State.Search;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        if (eyes == null) eyes = transform;

        spawnPosition = transform.position;
        spawnRotation = transform.rotation;
        // Unset means the shared rule: everything except the player, the guards and the UI
        if (occluderMask.value == 0) occluderMask = ShadowUtility.DefaultOccluders();
    }

    /// <summary>True when the view line is not blocked by terrain. Ignores both bodies.</summary>
    bool HasLineOfSight(Vector3 from, Vector3 to)
    {
        Vector3 delta = to - from;
        float dist = delta.magnitude;
        if (dist < 0.001f) return true;

        int count = Physics.RaycastNonAlloc(from, delta / dist, SightHits, dist,
                                            occluderMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider c = SightHits[i].collider;
            if (c == null || c.transform == null) continue;

            Transform t = c.transform;
            if (t == transform || t.IsChildOf(transform)) continue;                 // Own body
            if (player != null && (t == player || t.IsChildOf(player))) continue;   // The player
            return false;
        }

        return true;
    }

    void Start()
    {
        EnterPatrol();
    }

    void OnEnable() { BreakableLight.Broken += OnLightBroken; }
    void OnDisable() { BreakableLight.Broken -= OnLightBroken; }

    // Investigate the noise of a broken light
    void OnLightBroken(Vector3 pos, float radius)
    {
        if (state == State.Chase) return;                       // Ignore while chasing
        if (Vector3.Distance(transform.position, pos) > radius) return;

        // Snap the broken light's position to a walkable point if it is off the NavMesh
        if (!NavMesh.SamplePosition(pos, out NavMeshHit navHit, 4f, NavMesh.AllAreas)) return;

        lastKnownPos = navHit.position;
        EnterSearch();
    }

    void Update()
    {
        bool seen = CanSeePlayer(out float dist);
        UpdateAwareness(seen, dist);

        switch (state)
        {
            case State.Patrol: TickPatrol(); break;
            case State.Suspicious: TickSuspicious(); break;
            case State.Chase: TickChase(seen); break;
            case State.Search: TickSearch(); break;
        }

        UpdateStatusColor();
    }

    // ---------- Vision ----------
    bool CanSeePlayer(out float dist)
    {
        dist = float.MaxValue;
        if (player == null) return false;

        Vector3 eyePos = eyes.position;
        Vector3 target = player.position + Vector3.up * 1.0f; // Chest height
        Vector3 to = target - eyePos;
        dist = to.magnitude;

        if (dist > viewDistance) return false;
        if (Vector3.Angle(eyes.forward, to) > viewAngle * 0.5f) return false;

        // Check the line of sight is not blocked by walls
        if (!HasLineOfSight(eyePos, target))
            return false;

        // Inside shadow the player is invisible unless very close
        bool inShadow = ShadowUtility.IsInShadow(target, LightRegistry.All, occluderMask);
        if (inShadow && dist > shadowDetectRange) return false;

        return true;
    }

    void UpdateAwareness(bool seen, float dist)
    {
        if (seen)
        {
            float closeness = 1f - Mathf.Clamp01(dist / viewDistance);
            awareness += gainPerSecond * (1f + closeness) * Time.deltaTime;
            lastKnownPos = player.position;
        }
        else if (state != State.Chase)
        {
            awareness -= decayPerSecond * Time.deltaTime;
        }
        awareness = Mathf.Clamp01(awareness);
    }

    // ---------- States ----------
    void EnterPatrol()
    {
        state = State.Patrol;
        agent.isStopped = false;
        agent.speed = patrolSpeed;
        timer = 0f;
        GoToWaypoint();
    }

    void TickPatrol()
    {
        if (awareness >= suspiciousThreshold) { EnterSuspicious(); return; }
        if (waypoints == null || waypoints.Length == 0) return;

        if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.1f)
        {
            timer += Time.deltaTime;
            if (timer >= waitAtWaypoint)
            {
                timer = 0f;
                waypointIndex = (waypointIndex + 1) % waypoints.Length;
                GoToWaypoint();
            }
        }
    }

    void GoToWaypoint()
    {
        if (waypoints == null || waypoints.Length == 0) return;
        agent.SetDestination(waypoints[waypointIndex].position);
    }

    void EnterSuspicious()
    {
        state = State.Suspicious;
        agent.isStopped = true;   // Stop and look at the suspicious direction
        ShinobiAudio.Alert(transform.position);
    }

    void TickSuspicious()
    {
        if (awareness >= 1f) { EnterChase(); return; }
        if (awareness <= 0f) { EnterPatrol(); return; }
        FaceTowards(lastKnownPos);
    }

    void EnterChase()
    {
        state = State.Chase;
        agent.isStopped = false;
        agent.speed = chaseSpeed;
        lostTimer = 0f;

        ShinobiAudio.Spotted(transform.position);
        RunStats.Spotted();
    }

    /// <summary>Back to the start of the patrol, used by the retry-from-cover offer.</summary>
    public void ResetGuard()
    {
        awareness = 0f;
        lostTimer = 0f;
        timer = 0f;
        waypointIndex = 0;

        if (agent.isOnNavMesh && NavMesh.SamplePosition(spawnPosition, out NavMeshHit spot, 2f, NavMesh.AllAreas))
            agent.Warp(spot.position);
        else
            transform.position = spawnPosition;

        transform.rotation = spawnRotation;
        EnterPatrol();
    }

    void TickChase(bool seen)
    {
        awareness = 1f;
        if (seen)
        {
            lostTimer = 0f;
            agent.SetDestination(player.position);
        }
        else
        {
            lostTimer += Time.deltaTime;
            agent.SetDestination(lastKnownPos);
            if (lostTimer >= loseSightTime) { EnterSearch(); return; }
        }

        if (Vector3.Distance(transform.position, player.position) <= catchDistance)
            Caught();
    }

    void EnterSearch()
    {
        state = State.Search;
        awareness = 0.6f;
        timer = 0f;
        agent.isStopped = false;
        agent.speed = patrolSpeed * 1.5f;
        agent.SetDestination(lastKnownPos);
    }

    void TickSearch()
    {
        if (awareness >= 1f) { EnterChase(); return; }

        if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.3f)
        {
            timer += Time.deltaTime;
            if (timer >= searchWaitTime) { awareness = 0f; EnterPatrol(); }
        }
    }

    void FaceTowards(Vector3 worldPos)
    {
        Vector3 dir = worldPos - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) return;
        transform.rotation = Quaternion.Slerp(transform.rotation,
            Quaternion.LookRotation(dir), 6f * Time.deltaTime);
    }

    void Caught()
    {
        // Do nothing once the game is over (called every frame)
        if (GameManager.Instance != null && !GameManager.Instance.IsPlaying) return;

        Debug.Log("Spotted!");
        if (GameManager.Instance != null)
            GameManager.Instance.Lose("CAUGHT!");
        else
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);   // Safety net
    }

    void UpdateStatusColor()
    {
        Color c = state switch
        {
            State.Patrol => Color.white,
            State.Suspicious => Color.yellow,
            State.Chase => Color.red,
            _ => new Color(1f, 0.55f, 0f), // Search: orange
        };

        if (visuals != null) visuals.SetStateColor(c);                        // Ninja body
        else if (statusRenderer != null) statusRenderer.material.color = c;   // Primitive capsule
    }

    // Gizmo to inspect the view cone in the Scene view
    void OnDrawGizmosSelected()
    {
        Transform e = eyes != null ? eyes : transform;
        Gizmos.color = Color.yellow;
        Vector3 left = Quaternion.Euler(0, -viewAngle * 0.5f, 0) * e.forward;
        Vector3 right = Quaternion.Euler(0, viewAngle * 0.5f, 0) * e.forward;
        Gizmos.DrawRay(e.position, left * viewDistance);
        Gizmos.DrawRay(e.position, right * viewDistance);
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, shadowDetectRange);
    }
}