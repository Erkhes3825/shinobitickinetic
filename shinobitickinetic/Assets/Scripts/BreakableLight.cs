using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Breakable light source (street lamp, lantern, ...). Attach it to the root object.
/// Break() makes it flicker, go dark, and alert nearby guards with a "noise".
/// </summary>
public class BreakableLight : MonoBehaviour
{
    /// <summary>Raised when the light breaks (position, noise radius). Guards subscribe.</summary>
    public static event Action<Vector3, float> Broken;

    [Header("Targets (auto-filled from children when empty)")]
    [SerializeField] Light[] lights;
    [SerializeField] Renderer[] glowRenderers;   // Bulb visuals (emission is switched off)
    [SerializeField] ParticleSystem sparks;      // Sparks (optional)

    [Header("Settings")]
    [SerializeField] float noiseRadius = 15f;    // Distance the noise reaches guards
    [SerializeField] float flickerTime = 0.25f;

    public bool IsBroken { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Broken = null;

    void Awake()
    {
        if (lights == null || lights.Length == 0)
            lights = GetComponentsInChildren<Light>();
    }

    [ContextMenu("Test: Break")]   // Also runnable from the component context menu in Play mode
    public void Break()
    {
        if (IsBroken) return;
        IsBroken = true;

        if (sparks != null) sparks.Play();

        ShinobiAudio.Glass(transform.position);
        ShinobiVfx.Sparks(transform.position, 10);

        Broken?.Invoke(transform.position, noiseRadius);
        StartCoroutine(FlickerOff());
    }

    IEnumerator FlickerOff()
    {
        float t = 0f;
        while (t < flickerTime)
        {
            bool on = Mathf.FloorToInt(t / 0.05f) % 2 == 0; // Toggle on/off every 0.05 s
            foreach (var l in lights) if (l != null) l.enabled = on;
            t += Time.deltaTime;
            yield return null;
        }

        foreach (var l in lights) if (l != null) l.enabled = false;

        foreach (var r in glowRenderers)
        {
            if (r == null) continue;
            r.material.DisableKeyword("_EMISSION");
            r.material.SetColor("_EmissionColor", Color.black);
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, noiseRadius);
    }
}
