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
