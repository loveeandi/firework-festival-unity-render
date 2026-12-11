using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[RequireComponent(typeof(CharacterController))]
public class MatsuriPlayerController : MonoBehaviour
{
    [Header("References")]
    [Tooltip("The camera (child of the player).")]
    public Transform cameraPivot;

    [Header("Movement")]
    public float walkSpeed = 2.2f;
    public float fastSpeed = 4.5f;
    public float gravity = -15f;

    [Header("Look")]
    [Tooltip("Degrees turned per pixel of mouse movement.")]
    public float lookSensitivity = 0.12f;

    [Tooltip("Higher = snappier, lower = smoother camera.")]
    public float lookSmoothing = 12f;

    public float minPitch = -80f;
    public float maxPitch = 80f;

    CharacterController controller;
    float yaw, pitch, targetYaw, targetPitch;
    float verticalVelocity;

    void Start()
    {
        controller = GetComponent<CharacterController>();
        yaw = targetYaw = transform.eulerAngles.y;
        SetCursorLocked(true);
    }

    void Update()
    {
        HandleKeys();
        Look();
        Move();
    }

    // ---------- Input helpers (new or old input system) ----------

    Vector2 ReadMove()
    {
#if ENABLE_INPUT_SYSTEM
        var k = Keyboard.current;
        if (k == null) return Vector2.zero;
        float x = (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1f : 0f) - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1f : 0f);
        float y = (k.wKey.isPressed || k.upArrowKey.isPressed ? 1f : 0f) - (k.sKey.isPressed || k.downArrowKey.isPressed ? 1f : 0f);
        return new Vector2(x, y);
#else
        return new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
#endif
    }

    Vector2 ReadLookDelta()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
#else
        // Old input axes are already scaled
        return new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 10f;
#endif
    }

    bool FastHeld()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
#else
        return Input.GetKey(KeyCode.LeftShift);
#endif
    }

    bool EscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Escape);
#endif
    }

    bool ClickPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
        return Input.GetMouseButtonDown(0);
#endif
    }

    // ---------- Behaviour ----------

    void HandleKeys()
    {
        if (EscapePressed()) SetCursorLocked(false);
        else if (ClickPressed() && Cursor.lockState != CursorLockMode.Locked) SetCursorLocked(true);
    }

    void Look()
    {
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            Vector2 delta = ReadLookDelta() * lookSensitivity;
            targetYaw += delta.x;
            targetPitch = Mathf.Clamp(targetPitch - delta.y, minPitch, maxPitch);
        }

        // Smooth the camera
        float blend = 1f - Mathf.Exp(-lookSmoothing * Time.deltaTime);
        yaw = Mathf.Lerp(yaw, targetYaw, blend);
        pitch = Mathf.Lerp(pitch, targetPitch, blend);

        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    void Move()
    {
        Vector2 input = Vector2.ClampMagnitude(ReadMove(), 1f);
        float speed = FastHeld() ? fastSpeed : walkSpeed;
        Vector3 move = (transform.right * input.x + transform.forward * input.y) * speed;

        if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity += gravity * Time.deltaTime;
        move.y = verticalVelocity;

        controller.Move(move * Time.deltaTime);
    }

    static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
