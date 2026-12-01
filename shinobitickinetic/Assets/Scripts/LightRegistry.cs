using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shared cache of the gameplay-relevant lights in the scene.
/// Refreshed every 0.5 s so guards and the player do not search on their own.
/// Lights with DecorativeLight (visual only) are excluded.
/// </summary>
public static class LightRegistry
{
    const float RefreshInterval = 0.5f;

    static Light[] cache = new Light[0];
    static float nextRefresh;

    // Reset the state on every play, even when Domain Reload is disabled
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetState()
    {
        cache = new Light[0];
        nextRefresh = 0f;
    }

    public static Light[] All
    {
        get
        {
            if (Time.time >= nextRefresh)
            {
                Light[] found = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
                var gameplayLights = new List<Light>(found.Length);
                foreach (var l in found)
                {
                    if (l.GetComponent<DecorativeLight>() == null)
                        gameplayLights.Add(l);
                }
                cache = gameplayLights.ToArray();
                nextRefresh = Time.time + RefreshInterval;
            }
            return cache;
        }
    }
}