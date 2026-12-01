using UnityEngine;

/// <summary>
/// Lights with this component are excluded from the shadow checks.
/// Use it for purely visual lights (moonlight, ambient light) that must never affect Shadow Step or guard detection.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Light))]
public class DecorativeLight : MonoBehaviour
{
}
