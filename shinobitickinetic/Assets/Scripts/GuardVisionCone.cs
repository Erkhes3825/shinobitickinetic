using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Draws each guard's vision cone on the ground.
///
/// Detection was a number on the HUD and a torch beam; the actual 70 degree, 12 m cone was
/// invisible, so players could only learn it by getting caught. This builds a faint fan
/// mesh that hugs the floor, follows the guard and shortens where a wall blocks it, and
/// tints with the guard's state (paper, gold, vermilion).
///
/// The mesh is generated in code and drawn with the project's unlit vertex-colour shader.
/// </summary>
[DisallowMultipleComponent]
public class GuardVisionCone : MonoBehaviour
{
    const int Segments = 14;
    const float UpdateInterval = 0.12f;

    static bool subscribed;
    static Material material;
    static readonly int ColorId = Shader.PropertyToID("_Color");

    EnemyAI guard;
    Mesh mesh;
    MeshRenderer meshRenderer;
    MeshFilter meshFilter;

    readonly Vector3[] vertices = new Vector3[Segments + 2];
    readonly Color[] colors = new Color[Segments + 2];
    readonly int[] triangles = new int[Segments * 3];

    float nextUpdate;
    float groundY;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        subscribed = false;
        material = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!subscribed)
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            subscribed = true;
        }

        Attach();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Attach();

    static void Attach()
    {
        EnemyAI[] guards = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
        for (int i = 0; i < guards.Length; i++)
        {
            if (guards[i].GetComponent<GuardVisionCone>() == null)
                guards[i].gameObject.AddComponent<GuardVisionCone>();
        }
    }

    void Awake()
    {
        guard = GetComponent<EnemyAI>();
        groundY = SampleGround();

        // The guard root already carries a MeshFilter (its capsule fallback), so the fan lives
        // on its own child object instead of competing for that slot.
        var cone = new GameObject("Vision Cone");
        cone.transform.SetParent(transform, false);
        cone.transform.localPosition = Vector3.zero;
        cone.transform.localRotation = Quaternion.identity;

        mesh = new Mesh { name = "Vision Cone Mesh" };
        mesh.MarkDynamic();

        meshFilter = cone.AddComponent<MeshFilter>();
        meshFilter.sharedMesh = mesh;

        meshRenderer = cone.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = SharedMaterial();
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
    }

    static Material SharedMaterial()
    {
        if (material != null) return material;

        Shader shader = Resources.Load<Shader>("ShinobiColor");
        material = shader != null ? new Material(shader) { hideFlags = HideFlags.DontSave } : null;
        return material;
    }

    void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }

    void Update()
    {
        if (guard == null) return;
        if (PauseMenu.IsOpen || TitleScreen.IsOpen || !GameManager.Playing) return;
        if (Time.unscaledTime < nextUpdate) return;

        nextUpdate = Time.unscaledTime + UpdateInterval;
        Rebuild();
    }

    // The guard roots sit at capsule-centre height, so the floor is found by a downward
    // probe instead of assuming transform.position is the ground.
    float SampleGround()
    {
        Vector3 from = transform.position + Vector3.up * 2f;
        if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 6f,
                            ShadowUtility.DefaultOccluders(), QueryTriggerInteraction.Ignore))
            return hit.point.y + 0.03f;

        return transform.position.y + 0.05f;
    }

    void Rebuild()
    {
        groundY = SampleGround();

        float range = guard.ViewDistance;
        float halfAngle = guard.ViewAngle * 0.5f;

        Vector3 origin = new Vector3(transform.position.x, groundY, transform.position.z);
        Vector3 eyes = guard.Eyes.position;

        Vector3 forward = transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();

        Color tint = guard.IsChasing ? GameUI.Vermilion
                   : guard.IsSuspicious ? GameUI.Gold
                   : GameUI.Paper;

        // A wash, not a carpet: enough to read the cone, faint enough to keep the night mood.
        float nearAlpha = (guard.IsChasing ? 0.18f : 0.08f) + guard.Awareness * 0.05f;
        nearAlpha = Mathf.Clamp(nearAlpha, 0.05f, 0.22f);

        vertices[0] = transform.InverseTransformPoint(origin);
        colors[0] = WithAlpha(tint, nearAlpha);

        int layerMask = ShadowUtility.DefaultOccluders();

        for (int i = 0; i <= Segments; i++)
        {
            float angle = Mathf.Lerp(-halfAngle, halfAngle, i / (float)Segments);
            Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * forward;

            float distance = range;
            Vector3 rim = origin + direction * range;

            if (Physics.Raycast(eyes, rim - eyes, out RaycastHit hit, range + 1f, layerMask, QueryTriggerInteraction.Ignore))
            {
                Vector3 flat = hit.point - origin;
                flat.y = 0f;
                distance = Mathf.Min(range, flat.magnitude);
            }

            Vector3 point = origin + direction * distance;
            vertices[i + 1] = transform.InverseTransformPoint(point);

            // Fade out towards the rim so the cone reads as light, not as a painted wedge.
            colors[i + 1] = WithAlpha(tint, nearAlpha * 0.08f);
        }

        for (int i = 0; i < Segments; i++)
        {
            triangles[i * 3] = 0;
            triangles[i * 3 + 1] = i + 1;
            triangles[i * 3 + 2] = i + 2;
        }

        mesh.Clear();
        mesh.vertices = vertices;
        mesh.colors = colors;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
    }

    static Color WithAlpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);
}
