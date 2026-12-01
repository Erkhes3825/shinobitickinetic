using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Camera-relative third-person movement (WASD / left stick + jump).
/// Attach it to the player together with a CharacterController.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] Transform cameraTransform;   // Assign the Main Camera

    [Header("Movement")]
    [SerializeField] float moveSpeed = 6f;
    [SerializeField] float rotationSpeed = 12f;

    [Header("Jump and gravity")]
    [SerializeField] float jumpHeight = 1.5f;
    [SerializeField] float gravity = -25f;

    CharacterController cc;
    float verticalVelocity;

    InputAction moveAction = new InputAction("Move", InputActionType.Value);
    InputAction jumpAction = new InputAction("Jump", InputActionType.Button);

    void Awake()
    {
        cc = GetComponent<CharacterController>();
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
    }

    void OnEnable()
    {
        moveAction.Enable();
        jumpAction.Enable();
    }

    void OnDisable()
    {
        moveAction.Disable();
        jumpAction.Disable();
    }

    void Start()
    {
        // Lock the cursor so the mouse rotates the camera (Esc releases it)
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        // --- Horizontal movement (camera relative) ---
        Vector2 input = moveAction.ReadValue<Vector2>();

        Vector3 camForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        Vector3 camRight   = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
        Vector3 moveDir = camForward * input.y + camRight * input.x;
        moveDir = Vector3.ClampMagnitude(moveDir, 1f);

        if (moveDir.sqrMagnitude > 0.001f)
        {
            Quaternion target = Quaternion.LookRotation(moveDir);
            transform.rotation = Quaternion.Slerp(transform.rotation, target,
                                                  rotationSpeed * Time.deltaTime);
        }

        // --- Vertical (gravity and jump) ---
        if (cc.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -2f;   // Small downward push to stay grounded

        if (cc.isGrounded && jumpAction.WasPressedThisFrame())
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);

        verticalVelocity += gravity * Time.deltaTime;

        Vector3 velocity = moveDir * moveSpeed + Vector3.up * verticalVelocity;
        cc.Move(velocity * Time.deltaTime);
    }

    /// <summary>Resets the fall speed after a warp.</summary>
    public void ResetVerticalVelocity() => verticalVelocity = 0f;
}
