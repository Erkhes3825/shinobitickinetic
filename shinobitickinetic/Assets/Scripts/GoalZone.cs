using UnityEngine;

/// <summary>
/// Goal zone. The player wins on contact.
/// Attach it to a cube or similar (the Collider is set to Is Trigger automatically).
/// </summary>
[RequireComponent(typeof(Collider))]
public class GoalZone : MonoBehaviour
{
    /// <summary>Objective used when a goal has no text of its own.
    /// Scenes built before this field existed resolve to it, so they need no rebuild.</summary>
    public const string DefaultObjective = "Reach the shrine gate";

    [Tooltip("Objective line shown in the HUD. Empty uses DefaultObjective.")]
    [SerializeField] string objective = DefaultObjective;

    /// <summary>Objective text for the HUD. Never empty.</summary>
    public string Objective => string.IsNullOrWhiteSpace(objective) ? DefaultObjective : objective;

    // Automatically set Is Trigger when the component is added
    void Reset()
    {
        GetComponent<Collider>().isTrigger = true;
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.GetComponentInParent<ShinobiPlayerController>() == null) return;

        if (GameManager.Instance != null)
            GameManager.Instance.Win();
        else
            Debug.LogWarning("[GoalZone] GameManager not found.");
    }

    // Draw a green box in the Scene view so the goal area is visible
    void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.35f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawCube(Vector3.zero, Vector3.one);
    }
}
