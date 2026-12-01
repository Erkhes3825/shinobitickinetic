using UnityEngine;

/// <summary>
/// Decides whether a point is "in shadow".
/// It raycasts from the point to every enabled light; the point counts as lit
/// when at least one light reaches it unobstructed.
/// </summary>
public static class ShadowUtility
{
    /// <summary>Layers that can block a light: everything except the player, the guards and the UI.</summary>
    public static LayerMask DefaultOccluders()
    {
        int mask = Physics.DefaultRaycastLayers;

        int player = LayerMask.NameToLayer("Player");
        if (player >= 0) mask &= ~(1 << player);
        int enemy = LayerMask.NameToLayer("Enemy");
        if (enemy >= 0) mask &= ~(1 << enemy);
        int ui = LayerMask.NameToLayer("UI");
        if (ui >= 0) mask &= ~(1 << ui);

        return mask;
    }

    public static bool IsInShadow(Vector3 point, Light[] lights, LayerMask occluders)
    {
        foreach (var light in lights)
        {
            if (light == null || !light.enabled || !light.gameObject.activeInHierarchy) continue;
            if (light.intensity <= 0.01f) continue;

            if (IsLitBy(point, light, occluders)) return false;
        }
        return true;
    }

    static bool IsLitBy(Vector3 point, Light light, LayerMask occluders)
    {
        Vector3 dirToLight;
        float distance;

        switch (light.type)
        {
            case LightType.Directional:
                dirToLight = -light.transform.forward;
                distance = 200f;
                break;

            case LightType.Point:
            case LightType.Spot:
                Vector3 toLight = light.transform.position - point;
                distance = toLight.magnitude;
                if (distance > light.range) return false;   // Out of range
                dirToLight = toLight / distance;

                if (light.type == LightType.Spot)
                {
                    float angle = Vector3.Angle(light.transform.forward, -dirToLight);
                    if (angle > light.spotAngle * 0.5f) return false; // Outside the cone
                }
                break;

            default:
                return false; // Area lights are ignored for now
        }

        // Hit an occluder = shadow, no hit = light reaches the point
        bool blocked = Physics.Raycast(point, dirToLight, distance, occluders,
                                       QueryTriggerInteraction.Ignore);
        return !blocked;
    }
}
