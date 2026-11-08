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

    [Header("References")]
    public InventoryManager inventory;

    private float xRotation = 0f;
    private InputSystem_Actions input;
    private Rigidbody rb;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        input = new InputSystem_Actions();
        inventory = FindAnyObjectByType<InventoryManager>();

        // Đảm bảo Rigidbody không bị lật/nghiêng do lực va chạm vật lý
        if (rb != null)
        {
            rb.freezeRotation = true;
        }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (cam == null)
        {
            cam = Camera.main;
        }

        if (cam != null)
        {
            cam.transform.SetParent(this.transform);
            cam.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            cam.transform.localRotation = Quaternion.identity;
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
        Vector2 lookInput = input.Player.Look.ReadValue<Vector2>();
        ProcessLook(lookInput);

        WhatItemSee();
    }

    private void FixedUpdate()
    {
        // Nên thực hiện di chuyển Rigidbody trong FixedUpdate để ổn định vật lý
        Vector2 moveInput = input.Player.Move.ReadValue<Vector2>();
        PlayerMove(moveInput);
    }

    private void PlayerMove(Vector2 movement)
    {
        // 1. Tính hướng di chuyển THEO HƯỚNG MẶT NHÌN CỦA PLAYER (transform.forward & transform.right)
        Vector3 moveDirection = transform.right * movement.x + transform.forward * movement.y;
        moveDirection.Normalize(); // Đảm bảo di chuyển chéo không bị nhanh hơn

        // 2. Cập nhật vận tốc trục X, Z theo phím bấm, giữ nguyên vận tốc Y do Trọng lực (Gravity) xử lý
        Vector3 currentVelocity = rb.linearVelocity;
        rb.linearVelocity = new Vector3(moveDirection.x * speed, currentVelocity.y, moveDirection.z * speed);
    }

    public void ProcessLook(Vector2 inputLook)
    {
        float mouseX = inputLook.x * xSensitivity;
        float mouseY = inputLook.y * ySensitivity;

        xRotation -= mouseY * Time.deltaTime;

        xRotation = Mathf.Clamp(xRotation, -80f, 80f);

        if (cam != null)
        {
            cam.transform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
        }

        transform.Rotate(Vector3.up * mouseX * Time.deltaTime);
    }

    private void WhatItemSee()
    {
        if (cam == null) return;

        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
        RaycastHit hit;

        if (Physics.Raycast(ray, out hit, 3f))
        {
            PickupItem itemToPick = hit.collider.GetComponentInParent<PickupItem>();

            if (itemToPick != null)
            {
                if (inventory != null && inventory.itemNameText != null)
                {
                    inventory.itemNameText.text = itemToPick.itemName;
                }
            }
            else
            {
                ClearItemName();
            }
        }
        else
        {
            ClearItemName();
        }
    }

    private void ClearItemName()
    {
        if (inventory != null && inventory.itemNameText != null)
        {
            inventory.itemNameText.text = "";
        }
    }
}