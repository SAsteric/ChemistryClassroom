using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerController : MonoBehaviour
{
    [Header("Movement")]
    public float speed = 5f;

    [Header("Camera Look")]
    public Camera cam;
    public float xSensitivity = 30f;
    public float ySensitivity = 30f;

    private float xRotation = 0f;
    private InputSystem_Actions input;
    private Rigidbody rb;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        input = new InputSystem_Actions();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (cam == null)
        {
            cam = Camera.main;
        }

        // Đảm bảo Camera nằm ngay vị trí trung tâm phía trên thân nhân vật
        if (cam != null)
        {
            cam.transform.SetParent(this.transform); // Gán Camera làm con của Player
            cam.transform.localRotation = Quaternion.identity; // Reset góc xoay về 0
        }
    }
    private void OnEnable()
    {
        input.Enable();
    }

    private void OnDisable()
    {
        input.Disable();
    }

    private void Update()
    {
        // 1. Xử lý di chuyển
        Vector2 moveInput = input.Player.Move.ReadValue<Vector2>();
        PlayerMove(moveInput);

        // 2. Xử lý xoay camera (Đọc dữ liệu Look từ Input System)
        Vector2 lookInput = input.Player.Look.ReadValue<Vector2>();
        ProcessLook(lookInput);
    }

    private void PlayerMove(Vector2 movement)
    {
        // Chuyển đổi hướng di chuyển theo hướng mặt nhân vật đang nhìn (Local Space)
        Vector3 moveDirection = transform.right * movement.x + transform.forward * movement.y;

        // Cập nhật vận tốc di chuyển (giữ nguyên rb.linearVelocity.y để lực hấp dẫn hoạt động bình thường)
        rb.linearVelocity = new Vector3(moveDirection.x * speed, rb.linearVelocity.y, moveDirection.z * speed);
    }

    public void ProcessLook(Vector2 inputLook)
    {
        float mouseX = inputLook.x;
        float mouseY = inputLook.y;

        // Tính toán độ xoay trục X (nhìn lên / xuống)
        xRotation -= (mouseY * Time.deltaTime) * ySensitivity;
        xRotation = Mathf.Clamp(xRotation, -80f, 80f);

        // Xoay Camera theo trục X
        if (cam != null)
        {
            cam.transform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
        }

        // Xoay toàn bộ thân nhân vật theo trục Y (xoay trái / phải)
        transform.Rotate(Vector3.up * (mouseX * Time.deltaTime) * xSensitivity);
    }
}