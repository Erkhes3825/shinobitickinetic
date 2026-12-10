using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Main controller for the ninja player.
/// Handles movement / jump / lock-on / teleport dash / substitution jutsu / cursor lock.
/// (Shadow Step lives in ShadowStepAbility and kunai in KunaiThrower)
/// Uses the Input System package.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class ShinobiPlayerController : MonoBehaviour
{
    [Header("Basic movement")]
    [SerializeField] private float moveSpeed = 8.0f;
    [SerializeField] private float rotationSpeed = 15.0f;
    [SerializeField] private float gravity = -20.0f;
    [SerializeField] private float jumpHeight = 2.0f;

    [Header("Facing")]
    // FPS-style: the body turns with the camera, so forward always goes where you look
    // and strafing keeps the body facing the reticle. Turn off for the older style where
    // the character only faces the direction it travels.
    [SerializeField] private bool faceCamera = true;
    [SerializeField] private float faceCameraTurnSpeed = 22.0f;   // Faster than the body's own turns, so the aim never lags far behind

    [Header("Lock-on")]
    [SerializeField] private float lockOnRange = 25.0f;
    [SerializeField] private LayerMask enemyLayer;   // Set the enemy layer (e.g. Enemy)
    private Transform currentTarget;

    [Header("Teleport dash")]
    [SerializeField] private float dashSpeed = 40.0f;
    [SerializeField] private float dashStoppingDistance = 2.0f;
    [SerializeField] private float dashMaxDuration = 1.5f;   // Safety net so the dash always ends, even against a wall
    private bool isDashing = false;

    [Header("Substitution jutsu")]
    [SerializeField] private GameObject logPrefab;   // Log prefab (works even when unassigned)
    [SerializeField] private float substitutionDistance = 3.0f;
    [SerializeField] private float slowMotionDuration = 1.0f;

    [Header("Camera and cursor")]
    [SerializeField] private Transform cameraTransform;   // When empty the Main Camera is used
    [SerializeField] private bool lockCursor = true;      // Lock the cursor so the mouse rotates the camera

    private CharacterController controller;
    private float verticalVelocity;
    private Coroutine slowMotionCoroutine;
    private int dashes;

    // --- Input (keyboard / mouse / gamepad) ---
    private readonly InputAction moveAction = new InputAction("Move", InputActionType.Value);
    private readonly InputAction jumpAction = new InputAction("Jump", InputActionType.Button);
    private readonly InputAction lockOnAction = new InputAction("LockOn", InputActionType.Button);
    private readonly InputAction dashAction = new InputAction("Dash", InputActionType.Button);
    private readonly InputAction substituteAction = new InputAction("Substitute", InputActionType.Button);

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;

        moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w")
            .With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a")
            .With("Right", "<Keyboard>/d");
        moveAction.AddBinding("<Gamepad>/leftStick");

        jumpAction.AddBinding("<Keyboard>/space");
        jumpAction.AddBinding("<Gamepad>/buttonSouth");

        lockOnAction.AddBinding("<Keyboard>/tab");
        lockOnAction.AddBinding("<Mouse>/middleButton");
        lockOnAction.AddBinding("<Gamepad>/rightStickPress");

        dashAction.AddBinding("<Keyboard>/leftShift");
        dashAction.AddBinding("<Keyboard>/e");
        dashAction.AddBinding("<Gamepad>/rightShoulder");

        substituteAction.AddBinding("<Keyboard>/q");
        substituteAction.AddBinding("<Gamepad>/leftShoulder");

        // Registered for the controls page and for prompts that name the right key.
        ShinobiBindings.Register("jump", "Jump", jumpAction, 0, 1);
        ShinobiBindings.Register("lockon", "Lock-on", lockOnAction, 0, 2);
        ShinobiBindings.Register("dash", "Dash", dashAction, 0, 2);
        ShinobiBindings.Register("substitute", "Substitute", substituteAction, 0, 1);
    }

    private void OnEnable()
    {
        moveAction.Enable();
        jumpAction.Enable();
        lockOnAction.Enable();
        dashAction.Enable();
        substituteAction.Enable();
    }

    private void OnDisable()
    {
        moveAction.Disable();
        jumpAction.Disable();
        lockOnAction.Disable();
        dashAction.Disable();
        substituteAction.Disable();

        isDashing = false;

        // Ensure time is not left slowed if disabled or reloaded during slow motion
        if (slowMotionCoroutine != null)
        {
            Time.timeScale = 1.0f;
            slowMotionCoroutine = null;
        }
    }

    private void Start()
    {
        if (lockCursor)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void Update()
    {
        // The title screen and the pause menu own the game while one is open
        // (no warping, no movement).
        if (PauseMenu.IsOpen || TitleScreen.IsOpen) return;

        HandleCursor();
        HandleLockOnInput();

        if (isDashing) return; // Skip normal movement while dashing

        HandleSubstitutionInput();
        HandleDashInput();
        HandleMovement();
    }

    // --- 0. Cursor lock (the pause menu releases it, clicking the game view locks it again) ---
    private void HandleCursor()
    {
        if (!lockCursor) return;

        if (Cursor.lockState != CursorLockMode.Locked
            && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    // --- 1. Lock-on ---
    private void HandleLockOnInput()
    {
        if (!lockOnAction.WasPressedThisFrame()) return;

        if (currentTarget == null)
        {
            FindTarget();
        }
        else
        {
            currentTarget = null; // release
            Debug.Log("Lock-on released");
        }
    }

    private void FindTarget()
    {
        if (enemyLayer.value == 0)
        {
            Debug.LogWarning("Enemy Layer is not set. Assign the enemy layer to Enemy Layer in the Inspector.");
            return;
        }

        Collider[] enemies = Physics.OverlapSphere(transform.position, lockOnRange, enemyLayer);
        float closestDistance = Mathf.Infinity;
        Transform closestEnemy = null;

        foreach (var enemy in enemies)
        {
            float distance = Vector3.Distance(transform.position, enemy.transform.position);
            if (distance < closestDistance)
            {
                closestDistance = distance;
                closestEnemy = enemy.transform;
            }
        }

        if (closestEnemy != null)
        {
            currentTarget = closestEnemy;
            Debug.Log($"Locked on: {currentTarget.name}");
        }
    }

    // --- 2. Teleport dash ---
    private void HandleDashInput()
    {
        if (dashAction.WasPressedThisFrame()) TryDash();
    }

    /// <summary>Dashes at the locked-on enemy. Used by the dash key and by voice control
    /// (ShinobiVoice); needs a lock-on target.</summary>
    public bool TryDash()
    {
        if (currentTarget == null || isDashing) return false;

        StartCoroutine(PerformInstantDash());
        return true;
    }

    private IEnumerator PerformInstantDash()
    {
        isDashing = true;
        verticalVelocity = 0f;
        float elapsed = 0f;

        dashes++;
        ShinobiAudio.Dash(transform.position);
        ShinobiVfx.Smoke(transform.position + Vector3.up * 0.2f, 0.20f, 5);

        while (currentTarget != null && elapsed < dashMaxDuration)
        {
            Vector3 direction = currentTarget.position - transform.position;
            direction.y = 0; // Keep the height level
            float distance = direction.magnitude;

            if (distance <= dashStoppingDistance) break;

            // Turn toward the enemy and dash at high speed
            transform.rotation = Quaternion.Slerp(transform.rotation,
                Quaternion.LookRotation(direction), Time.deltaTime * rotationSpeed);
            controller.Move(direction.normalized * dashSpeed * Time.deltaTime);

            elapsed += Time.deltaTime;
            yield return null;
        }

        isDashing = false;
    }

    // --- 3. Substitution jutsu ---
    private void HandleSubstitutionInput()
    {
        if (substituteAction.WasPressedThisFrame()) TrySubstitute();
    }

    /// <summary>Swaps places with a log. Used by the substitute key and by voice control
    /// (ShinobiVoice).</summary>
    public bool TrySubstitute()
    {
        if (PauseMenu.IsOpen || TitleScreen.IsOpen) return false;

        PerformSubstitution();
        return true;
    }

    private void PerformSubstitution()
    {
        // 1. Spawn the log at the current position (when assigned)
        if (logPrefab != null)
        {
            Instantiate(logPrefab, transform.position, transform.rotation);
        }

        // 2. Pick the destination (behind the locked enemy, else behind the player)
        Vector3 destination;
        Quaternion rotation = transform.rotation;

        if (currentTarget != null)
        {
            destination = currentTarget.position - currentTarget.forward * substitutionDistance;
            Vector3 look = currentTarget.position - destination;
            look.y = 0f;
            if (look.sqrMagnitude > 0.001f) rotation = Quaternion.LookRotation(look);
        }
        else
        {
            destination = transform.position - transform.forward * substitutionDistance;
        }

        Vector3 from = transform.position;
        controller.enabled = false;
        transform.SetPositionAndRotation(destination, rotation);
        controller.enabled = true;
        verticalVelocity = 0f;

        ShinobiVfx.Smoke(from, 0.28f, 7);
        ShinobiVfx.Smoke(destination, 0.28f, 7);
        ShinobiAudio.Substitute(destination);

        // 3. Brief slow-motion flourish (never stacked by mashing)
        if (slowMotionCoroutine != null) StopCoroutine(slowMotionCoroutine);
        slowMotionCoroutine = StartCoroutine(SlowMotionRoutine());
        Debug.Log("Substitution jutsu!");
    }

    private IEnumerator SlowMotionRoutine()
    {
        Time.timeScale = 0.2f;
        yield return new WaitForSecondsRealtime(slowMotionDuration);
        Time.timeScale = 1.0f;
        slowMotionCoroutine = null;
    }

    // --- 4. Normal movement and gravity ---
    private void HandleMovement()
    {
        bool isGrounded = controller.isGrounded;
        if (isGrounded && verticalVelocity < 0f)
        {
            verticalVelocity = -2f;
        }

        Vector2 input = moveAction.ReadValue<Vector2>();
        Vector3 inputDir = Vector3.ClampMagnitude(new Vector3(input.x, 0f, input.y), 1f);

        Vector3 horizontalVelocity = Vector3.zero;

        if (inputDir.magnitude >= 0.1f)
        {
            // Build the move vector relative to the camera
            float cameraYaw = GetCameraYaw();
            float targetAngle = Mathf.Atan2(inputDir.x, inputDir.z) * Mathf.Rad2Deg + cameraYaw;
            Vector3 moveDir = Quaternion.Euler(0f, targetAngle, 0f) * Vector3.forward;

            // Face the travel direction unless the body follows the camera
            if (!faceCamera)
            {
                Quaternion targetRotation = Quaternion.Euler(0f, targetAngle, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation,
                                                      Time.deltaTime * rotationSpeed);
            }

            // Walking along the body's facing avoids sideways sliding while turning; once the
            // body follows the camera that is the camera's forward, so strafing needs moveDir.
            horizontalVelocity = !faceCamera
                ? ForwardMove(targetAngle, moveSpeed * inputDir.magnitude)
                : moveDir.normalized * (moveSpeed * inputDir.magnitude);
        }

        // FPS-style: the body follows the camera even when standing still. Lock-on no longer
        // pins the body to the target, so looking around stays free while it is held; the dash
        // turns toward the enemy by itself.
        if (faceCamera)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation,
                Quaternion.Euler(0f, GetCameraYaw(), 0f), Time.deltaTime * faceCameraTurnSpeed);
        }

        // Jump
        if (isGrounded && jumpAction.WasPressedThisFrame())
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }

        // Apply gravity (horizontal and vertical in one Move keeps grounding stable)
        verticalVelocity += gravity * Time.deltaTime;
        Vector3 velocity = horizontalVelocity + Vector3.up * verticalVelocity;
        controller.Move(velocity * Time.deltaTime);
    }

    private float GetCameraYaw()
    {
        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;
        return cameraTransform != null ? cameraTransform.eulerAngles.y : 0f;
    }

    /// <summary>Resets the fall speed after a warp (called by ShadowStepAbility).</summary>
    public void ResetVerticalVelocity() => verticalVelocity = 0f;

    /// <summary>True while an enemy is locked on (used by the HUD).</summary>
    public bool HasLockOnTarget => currentTarget != null;

    /// <summary>How many dashes this run has made (used by the first-run hints).</summary>
    public int Dashes => dashes;

    /// <summary>Base move speed, aligned with the animation to avoid foot sliding.</summary>
    public float MoveSpeed => moveSpeed;

    /// <summary>Aligns the base move speed with the measured animation speed (used by StageBuilder / ShinobiLocomotion).</summary>
    public void SetMoveSpeed(float speed) => moveSpeed = Mathf.Max(0.1f, speed);

    // Move along the body's facing. Moving straight along the input direction makes
    // the character slide sideways while turning, so movement follows the facing.
    private Vector3 ForwardMove(float targetAngle, float speed)
    {
        Vector3 forward = transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();

        // Full speed when facing ahead, slowed down on sharp turns so it can pivot
        float misalignment = Mathf.Abs(Mathf.DeltaAngle(transform.rotation.eulerAngles.y, targetAngle));
        float alignment = Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(1f - (misalignment - 20f) / 100f));
        return forward * (speed * alignment);
    }

    private void OnDrawGizmosSelected()
    {
        // Dev aid: draw the lock-on range as a red wire sphere
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, lockOnRange);
    }
}