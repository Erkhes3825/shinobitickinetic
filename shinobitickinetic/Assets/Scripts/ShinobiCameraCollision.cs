using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Keeps the third-person camera out of walls.
///
/// The FreeLook rig orbits at a 5 m radius with nothing to stop it, so backing into the
/// stage's alleys put the camera inside geometry: you ended up looking through a wall while
/// trying to aim. This adds Cinemachine's deoccluder to the camera at runtime (the scene is
/// never touched) and resolves obstructions towards the player's chest.
/// </summary>
[DisallowMultipleComponent]
public class ShinobiCameraCollision : MonoBehaviour
{
    [SerializeField] float cameraRadius = 0.3f;      // Gap kept between the camera and a wall
    [SerializeField] float chestOffset = 1.2f;       // Line of sight resolves to the player's chest

    static ShinobiCameraCollision instance;

    CinemachineDeoccluder deoccluder;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (FindFirstObjectByType<ShinobiCameraCollision>() != null) return;

        var go = new GameObject("Camera Collision");
        DontDestroyOnLoad(go);
        go.AddComponent<ShinobiCameraCollision>();
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
    }

    // Runs until a camera exists; a scene reload destroys the old one, so it is re-acquired.
    void Update()
    {
        if (deoccluder != null) return;
        Acquire();
    }

    bool Acquire()
    {
        CinemachineCamera camera = FindFirstObjectByType<CinemachineCamera>();
        if (camera == null) return false;

        deoccluder = camera.GetComponent<CinemachineDeoccluder>();
        if (deoccluder == null)
            deoccluder = camera.gameObject.AddComponent<CinemachineDeoccluder>();

        deoccluder.CollideAgainst = ShadowUtility.DefaultOccluders();
        deoccluder.MinimumDistanceFromTarget = 0.5f;

        var avoid = deoccluder.AvoidObstacles;
        avoid.Enabled = true;
        avoid.CameraRadius = cameraRadius;
        avoid.Strategy = CinemachineDeoccluder.ObstacleAvoidance.ResolutionStrategy.PullCameraForward;
        avoid.MinimumOcclusionTime = 0f;
        avoid.SmoothingTime = 0.08f;
        avoid.Damping = 0.25f;
        avoid.DampingWhenOccluded = 0.06f;
        avoid.UseFollowTarget.Enabled = true;    // Resolve towards the ninja, not a missing LookAt
        avoid.UseFollowTarget.YOffset = chestOffset;
        deoccluder.AvoidObstacles = avoid;

        return true;
    }
}
