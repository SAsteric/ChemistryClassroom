using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerController : MonoBehaviour
{
    [Header("Movement")]
    public float speed = 5f;

    [Header("Camera Look")]
    public Camera cam;
    public float xSensitivity = 10f;
    public float ySensitivity = 10f;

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
            cam.transform.localRotation = Quaternion.identity;
        }
    }
    private void Start()
    {
        if (inventory == null)
        {
            inventory = FindAnyObjectByType<InventoryManager>();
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
        Vector2 moveInput = input.Player.Move.ReadValue<Vector2>();
        PlayerMove(moveInput);
    }

    private void PlayerMove(Vector2 movement)
    {
        Vector3 moveDirection = transform.right * movement.x + transform.forward * movement.y;
        moveDirection.Normalize(); // Đảm bảo di chuyển chéo không bị nhanh hơn

        Vector3 currentVelocity = rb.linearVelocity;
        rb.linearVelocity = new Vector3(moveDirection.x * speed, currentVelocity.y, moveDirection.z * speed);
    }

    public void ProcessLook(Vector2 inputLook)
    {
        if (cam == null) return;

        float mouseX = inputLook.x * xSensitivity * 0.1f;
        float mouseY = inputLook.y * ySensitivity * 0.1f;

        xRotation -= mouseY; // Trừ mouseY để không bị đảo ngược hướng nhìn
        xRotation = Mathf.Clamp(xRotation, -80f, 80f); // Giới hạn góc nhìn

        cam.transform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);

        transform.Rotate(Vector3.up * mouseX);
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