using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Asset-free effects: puffs of pale ink smoke made from short-lived spheres.
///
/// The verbs used to move the ninja with no visual at all, so a warp read as a teleport
/// glitch. These puffs mark the origin and destination of Shadow Step, the dash, the
/// substitution log, kunai impacts and broken lamps. Everything is generated in code and
/// shares one material, so the project still imports no art.
/// </summary>
public static class ShinobiVfx
{
    sealed class Particle
    {
        public Transform Transform;
        public MeshRenderer Renderer;
        public MaterialPropertyBlock Block;
        public Vector3 Velocity;
        public float Age;
        public float Life;
        public float BaseSize;
        public Color Color;
    }

    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly List<Particle> puffs = new List<Particle>();

    static Runner runner;
    static Mesh sphereMesh;
    static Material material;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        puffs.Clear();
        runner = null;
        sphereMesh = null;
        material = null;
        logMaterial = null;
    }

    /// <summary>A no-asset copy of the ink smoke, used by the warps and impacts.</summary>
    static void Puff(Vector3 position, Color color, float size = 0.3f, int count = 7, float spread = 0.55f)
    {
        Ensure();
        if (runner == null || sphereMesh == null || material == null) return;

        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("Puff");
            go.hideFlags = HideFlags.HideInHierarchy;

            Transform t = go.transform;
            t.SetParent(runner.transform, false);
            t.position = position + Random.insideUnitSphere * (spread * 0.5f);
            t.localScale = Vector3.one * (size * Random.Range(0.7f, 1.15f));

            go.AddComponent<MeshFilter>().sharedMesh = sphereMesh;

            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var block = new MaterialPropertyBlock();
            block.SetColor(ColorId, color);
            renderer.SetPropertyBlock(block);

            puffs.Add(new Particle
            {
                Transform = t,
                Renderer = renderer,
                Block = block,
                Velocity = Random.insideUnitSphere * 0.5f + Vector3.up * 0.35f,
                Life = Random.Range(0.28f, 0.45f),
                BaseSize = size,
                Color = color
            });
        }
    }

    /// <summary>The pale smoke a shinobi leaves behind: thin enough to see through.</summary>
    public static void Smoke(Vector3 position, float size = 0.3f, int count = 7)
        => Puff(position, new Color(0.82f, 0.84f, 0.82f, 0.32f), size, count);

    /// <summary>A quick golden spray for lamp glass and kunai sparks.</summary>
    public static void Sparks(Vector3 position, int count = 9)
        => Puff(position, new Color(1f, 0.79f, 0.34f, 0.95f), 0.09f, count, 0.3f);

    /// <summary>Live particles, used by the smoke test to prove the puff system runs.</summary>
    public static int LiveCount => puffs.Count;

    // ------------------------------ substitution log ------------------------------

    // A cut log left where the ninja stood. It used to be a bare capsule; now it is built from
    // primitives with bark, sawn end grain and growth rings, tinted through a property block on
    // the shared lit material, so it still needs no imported art and no per-log materials.
    const float LogRadius = 0.19f;
    const float LogLength = 1.3f;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
    static Material logMaterial;

    // Warm wood tones, a little brighter than the stage crates so the log reads at night.
    static readonly Color BarkColor = new Color(0.40f, 0.27f, 0.145f);
    static readonly Color BarkDark = new Color(0.24f, 0.155f, 0.085f);
    static readonly Color BarkLight = new Color(0.49f, 0.34f, 0.19f);
    static readonly Color CutWood = new Color(0.84f, 0.68f, 0.44f);
    static readonly Color RingWood = new Color(0.60f, 0.45f, 0.26f);
    static readonly Color HeartWood = new Color(0.47f, 0.33f, 0.18f);

    /// <summary>Spawns a cut wooden log on the ground where the ninja stood.</summary>
    public static GameObject SubstitutionLog(Vector3 position, Quaternion rotation)
    {
        // Find the floor below the ninja. The ray starts inside the ninja's own controller and
        // skips any CharacterController hit, so the log lands on the ground and not on the ninja.
        float groundY = position.y - 0.9f;
        bool foundGround = false;
        RaycastHit[] hits = Physics.RaycastAll(position + Vector3.up * 0.5f, Vector3.down, 8f,
                                               ShadowUtility.DefaultOccluders(), QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].collider is CharacterController) continue;
            if (!foundGround || hits[i].point.y < groundY)
            {
                groundY = hits[i].point.y;
                foundGround = true;
            }
        }

        var root = new GameObject("Substitution Log");
        // Lying across the ninja's facing, with a little random yaw so no two look stamped.
        root.transform.position = new Vector3(position.x, groundY + 0.004f, position.z);
        root.transform.rotation = Quaternion.Euler(0f, rotation.eulerAngles.y + 90f + Random.Range(-7f, 7f), 0f);

        // Solid like the old capsule prefab, so the ninja cannot walk through the trunk.
        var body = root.AddComponent<CapsuleCollider>();
        body.direction = 0;                 // Along local X, the trunk's axis
        body.radius = LogRadius;
        body.height = LogLength;
        body.center = new Vector3(0f, LogRadius, 0f);

        Transform t = root.transform;
        // Root space: X runs along the log, Y is up, and y = LogRadius is the trunk's centre.

        LogPart(t, "Trunk", PrimitiveType.Cylinder, new Vector3(0f, LogRadius, 0f),
                Quaternion.Euler(0f, 0f, 90f), new Vector3(LogRadius * 2f, LogLength * 0.5f, LogRadius * 2f),
                BarkColor, 0.06f);

        // Sawn ends with growth rings standing slightly proud of the cut face.
        float[] ringRadii = { 0.72f, 0.50f, 0.31f, 0.15f };
        Color[] ringColors = { RingWood, CutWood, RingWood, HeartWood };

        for (int side = -1; side <= 1; side += 2)
        {
            LogPart(t, "Cut End", PrimitiveType.Cylinder,
                    new Vector3(side * (LogLength * 0.5f + 0.006f), LogRadius, 0f),
                    Quaternion.Euler(0f, 0f, 90f),
                    new Vector3(LogRadius * 2.03f, 0.012f, LogRadius * 2.03f), CutWood, 0.2f);

            for (int ring = 0; ring < ringRadii.Length; ring++)
            {
                float radius = LogRadius * ringRadii[ring];
                float x = side * (LogLength * 0.5f + 0.020f + ring * 0.004f);
                LogPart(t, "Growth Ring", PrimitiveType.Cylinder, new Vector3(x, LogRadius, 0f),
                        Quaternion.Euler(0f, 0f, 90f), new Vector3(radius * 2f, 0.004f, radius * 2f),
                        ringColors[ring], 0.16f);
            }
        }

        // Bark ridges running the length of the trunk.
        for (int i = 0; i < 9; i++)
        {
            float angle = (i * 40f + 12f) * Mathf.Deg2Rad;
            float offset = LogRadius - 0.012f;
            float length = LogLength * (0.72f + 0.2f * Hash01(i * 7 + 3));
            float radius = 0.022f + 0.012f * Hash01(i * 5 + 1);

            Vector3 pos = new Vector3((Hash01(i * 11 + 5) - 0.5f) * 0.16f,
                                      LogRadius + Mathf.Cos(angle) * offset,
                                      Mathf.Sin(angle) * offset);

            LogPart(t, "Bark Ridge", PrimitiveType.Cylinder, pos, Quaternion.Euler(0f, 0f, 90f),
                    new Vector3(radius * 2f, length * 0.5f, radius * 2f),
                    i % 2 == 0 ? BarkDark : BarkLight, 0.05f);
        }

        // Knots on the upper side: a lighter swell around a dark heart.
        float[] knotX = { -0.36f, 0.06f, 0.46f };
        float[] knotAngle = { 28f, 12f, 38f };

        for (int i = 0; i < knotX.Length; i++)
        {
            float a = knotAngle[i] * Mathf.Deg2Rad;
            Vector3 normal = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
            Vector3 pos = new Vector3(knotX[i], LogRadius, 0f) + normal * (LogRadius - 0.006f);
            Quaternion rot = Quaternion.Euler(knotAngle[i], 0f, 0f);

            LogPart(t, "Knot", PrimitiveType.Sphere, pos, rot,
                    new Vector3(0.11f, 0.05f, 0.13f), BarkLight, 0.06f);
            LogPart(t, "Knot Heart", PrimitiveType.Sphere, pos + normal * 0.012f, rot,
                    new Vector3(0.055f, 0.03f, 0.07f), BarkDark, 0.04f);
        }

        // One sawn-off branch stub on the upper side, with its own pale cut face.
        float stubAngle = 34f * Mathf.Deg2Rad;
        Vector3 stubDir = new Vector3(0f, Mathf.Cos(stubAngle), Mathf.Sin(stubAngle));
        Vector3 stubBase = new Vector3(0.30f, LogRadius, 0f) + stubDir * (LogRadius - 0.02f);
        const float stubLength = 0.17f;
        Quaternion stubRot = Quaternion.Euler(34f, 0f, 0f);

        LogPart(t, "Branch Stub", PrimitiveType.Cylinder, stubBase + stubDir * (stubLength * 0.5f),
                stubRot, new Vector3(0.085f, stubLength * 0.5f, 0.085f), BarkLight, 0.07f);
        LogPart(t, "Stub Cut", PrimitiveType.Cylinder, stubBase + stubDir * (stubLength + 0.002f),
                stubRot, new Vector3(0.088f, 0.005f, 0.088f), CutWood, 0.2f);

        return root;
    }

    static float Hash01(int n) => Mathf.Repeat(Mathf.Sin(n * 12.9898f + 4.1414f) * 43758.5453f, 1f);

    // One piece of the log: a primitive without its collider, tinted through a property block.
    static void LogPart(Transform parent, string name, PrimitiveType type, Vector3 localPos,
                        Quaternion localRot, Vector3 localScale, Color color, float smoothness)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;

        Collider collider = go.GetComponent<Collider>();
        if (collider != null) Object.Destroy(collider);

        Transform part = go.transform;
        part.SetParent(parent, false);
        part.localPosition = localPos;
        part.localRotation = localRot;
        part.localScale = localScale;

        MeshRenderer renderer = go.GetComponent<MeshRenderer>();
        if (renderer == null) return;

        if (logMaterial == null)
        {
            // A primitive's own material uses the built-in Standard shader, which URP does not
            // draw, so the log gets its own URP Lit material (the stage materials use the same
            // shader, so it is always in the build).
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) lit = Shader.Find("Standard");
            if (lit != null) logMaterial = new Material(lit) { hideFlags = HideFlags.DontSave };
        }
        if (logMaterial != null) renderer.sharedMaterial = logMaterial;

        var block = new MaterialPropertyBlock();
        block.SetColor(BaseColorId, color);
        block.SetFloat(SmoothnessId, smoothness);
        renderer.SetPropertyBlock(block);
    }

    static void Ensure()
    {
        if (material == null)
        {
            Shader shader = Resources.Load<Shader>("ShinobiColor");
            if (shader != null)
                material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        if (sphereMesh == null)
        {
            // The primitive sphere has no colour channel; the vertex-colour shader needs one,
            // so the copy gets white vertices and the tint comes from the property block.
            GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Mesh source = temp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(temp);

            sphereMesh = Object.Instantiate(source);
            sphereMesh.name = "Puff Sphere";
            sphereMesh.hideFlags = HideFlags.DontSave;

            var colors = new Color[sphereMesh.vertexCount];
            for (int i = 0; i < colors.Length; i++) colors[i] = Color.white;
            sphereMesh.colors = colors;
        }

        if (runner == null)
        {
            var go = new GameObject("Shinobi VFX");
            go.hideFlags = HideFlags.HideInHierarchy;
            runner = go.AddComponent<Runner>();
            Object.DontDestroyOnLoad(go);
        }
    }

    sealed class Runner : MonoBehaviour
    {
        void Update()
        {
            float dt = Time.deltaTime;

            for (int i = puffs.Count - 1; i >= 0; i--)
            {
                Particle puff = puffs[i];
                puff.Age += dt;

                if (puff.Age >= puff.Life || puff.Transform == null)
                {
                    if (puff.Transform != null) Object.Destroy(puff.Transform.gameObject);
                    puffs.RemoveAt(i);
                    continue;
                }

                float t = puff.Age / puff.Life;

                puff.Velocity += Vector3.up * (0.9f * dt);
                puff.Transform.position += puff.Velocity * dt;
                puff.Transform.localScale = Vector3.one * (puff.BaseSize * (0.8f + 1.1f * t));

                Color color = puff.Color;
                color.a *= 1f - t * t;
                puff.Block.SetColor(ColorId, color);
                puff.Renderer.SetPropertyBlock(puff.Block);
            }
        }
    }
}
