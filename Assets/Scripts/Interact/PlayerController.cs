using TMPro;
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
    public GameObject blockDisplay;
    private BeakerPosOnTable BeakerPos;
    private PipetController pipetController;
    private bool readyToDispense;
    private SelectBottle selected;
    [Header("Table Cam Setting")]
    public Vector3 tablePosition1;
    public Vector3 tableRotation1;
    public Vector3 tablePosition2;
    public Vector3 tableRotation2;
    public Vector3 displayPosition;
    public Vector3 displayRotation;
    public Vector3 sinkPosition;
    public Vector3 sinkRotation;
    public bool isOnTable = false;
    public bool isOnDisplayRackSide = false;

    // Lưu trạng thái camera
    public bool onCam1 = false;
    public bool onCam2 = false;
    private bool onDisplay = false;
    public bool onEquipment = false;
    public bool isAtSink = false;
    public bool isUsingSink = false;
    [SerializeField] private GameObject pipet;

    [Header("Cấu hình chuyển Camera")]
    public float camMoveDuration = 0.5f;
    private Coroutine moveCamCoroutine;

    // Chỉ lưu MỘT LẦN lúc bắt đầu tương tác, không lưu lại ở mỗi góc camera.
    private bool interactionPoseSaved;
    private Vector3 savedPlayerPosition;
    private Quaternion savedPlayerRotation;
    private Vector3 savedCameraLocalPosition;
    private Quaternion savedCameraLocalRotation;
    private float savedLookPitch;
    private bool savedKinematic;
    private bool savedDetectCollisions;
    private bool savedAtSink;
    private bool exitingInteraction;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        input = new InputSystem_Actions();
        inventory = FindAnyObjectByType<InventoryManager>();
        blockDisplay = GameObject.FindGameObjectWithTag("BlockDisplay");
        pipet = GameObject.FindGameObjectWithTag("Pipet");
        pipetController = FindAnyObjectByType<PipetController>();
        BeakerPos = FindAnyObjectByType<BeakerPosOnTable>();
        selected = FindAnyObjectByType<SelectBottle>();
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

        if (blockDisplay != null) blockDisplay.SetActive(true);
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
        input.Player.Interact.performed += OnInteract;
        input.Player.Exit.performed += OnExitTable;
        input.Player.OnScreenLeft.performed += OnSwitchSideLeft;
        input.Player.OnScreenRight.performed += OnSwitchSideRight;
    }

    private void OnDisable()
    {
        input.Player.Exit.performed -= OnExitTable;
        input.Player.Interact.performed -= OnInteract;
        input.Player.OnScreenLeft.performed -= OnSwitchSideLeft;
        input.Player.OnScreenRight.performed -= OnSwitchSideRight;
        input.Disable();
        CancelCameraMove();
        // Nếu controller bị tắt giữa chừng, không để lại Rigidbody bị khóa.
        if (interactionPoseSaved)
            ExitTableMode();
    }

    private void Update()
    {
        Vector2 lookInput = input.Player.Look.ReadValue<Vector2>();

        if (!isOnTable && !isUsingSink && !onEquipment && !exitingInteraction)
        {
            ProcessLook(lookInput);
        }
    }

    private void FixedUpdate()
    {
        if (!isOnTable && !isUsingSink && !onEquipment && !exitingInteraction)
        {
            Vector2 moveInput = input.Player.Move.ReadValue<Vector2>();
            PlayerMove(moveInput);
        }
    }

    private void PlayerMove(Vector2 movement)
    {
        if (rb == null || rb.isKinematic) return;
        Vector3 moveDirection = transform.right * movement.x + transform.forward * movement.y;
        moveDirection.Normalize(); // Đảm bảo di chuyển chéo không bị nhanh hơn

        Vector3 currentVelocity = rb.linearVelocity;
        rb.linearVelocity = new Vector3(moveDirection.x * speed, currentVelocity.y, moveDirection.z * speed);
    }

    private void ProcessLook(Vector2 inputLook)
    {
        if (cam == null) return;

        float mouseX = inputLook.x * xSensitivity * 0.1f;
        float mouseY = inputLook.y * ySensitivity * 0.1f;

        xRotation -= mouseY;
        xRotation = Mathf.Clamp(xRotation, -80f, 80f);

        cam.transform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);

        transform.Rotate(Vector3.up * mouseX);
    }
    private void OnInteract(InputAction.CallbackContext context)
    {
        if (exitingInteraction) return;
        if (!isOnTable && !isUsingSink && !onEquipment)
        {
            if (inventory != null)
                inventory.UnequipCurrent();

            if (isAtSink)
            {
                EnterSinkView();
                return;
            }

            InteractWith();
        }

        if (cam == null)
            return;

        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
        RaycastHit hit;

        if (Physics.Raycast(ray, out hit, 3f))
        {
            if (hit.collider.gameObject.CompareTag("Door"))
            {
                DoorOpen door = hit.collider.GetComponentInParent<DoorOpen>();
                if (door != null)
                {
                    if (door.isOpen)
                        door.Close();
                    else
                        door.Open();
                }
            }
        }
    }
    // Giữ nguyên chữ ký: HUD.Navigation gọi chính hàm này qua reflection.
    private void OnExitTable(InputAction.CallbackContext context)
    {
        ExitInteraction();
    }

    // API công khai cho UI mới. Phím Exit và nút X cũ vẫn đi cùng một đường.
    public void ExitInteraction()
    {
        if (exitingInteraction || (!isOnTable && !isUsingSink && !onEquipment && !interactionPoseSaved))
            return;
        ExitTableMode();
    }

    private void OnSwitchSideLeft(InputAction.CallbackContext context)
    {
        if (!isOnTable || isUsingSink || exitingInteraction) return;
        // Máy -> bàn 2, bàn 2 -> bàn 1, bàn 1 -> kệ.
        if (onEquipment)
            SwitchToCamTable2();
        else if (onCam1)
            SwitchToCamDisplayStand();
        else if (onCam2)
            SwitchToCamTable1();
    }
    private void OnSwitchSideRight(InputAction.CallbackContext context)
    {
        if (!isOnTable || isUsingSink || exitingInteraction) return;
        if (onCam1)
            SwitchToCamTable2();
        else if (onDisplay)
            SwitchToCamTable1();
    }
    private void InteractWith()
    {
        if (cam == null)
            return;

        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
        RaycastHit hit;

        if (Physics.Raycast(ray, out hit, 3f))
        {
            if (hit.collider.gameObject.CompareTag("TableSide1"))
            {
                EnterTableMode();
                SwitchToCamTable1();
            }
            else if (hit.collider.gameObject.CompareTag("TableSide2"))
            {
                EnterTableMode();
                SwitchToCamTable2();
            }
        }
    }

    private void SaveInteractionPose()
    {
        if (interactionPoseSaved) return;
        savedPlayerPosition = transform.position;
        savedPlayerRotation = transform.rotation;
        savedLookPitch = xRotation;
        savedAtSink = isAtSink;
        if (cam != null)
        {
            savedCameraLocalPosition = cam.transform.localPosition;
            savedCameraLocalRotation = cam.transform.localRotation;
        }
        if (rb != null)
        {
            savedKinematic = rb.isKinematic;
            savedDetectCollisions = rb.detectCollisions;
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            rb.isKinematic = true;
            // Camera cũ dịch chuyển cả player: không cho collider player
            // đẩy đồ vật hoặc chạm vào bàn trong chế độ quan sát.
            rb.detectCollisions = false;
        }
        interactionPoseSaved = true;
    }

    private void EnterTableMode()
    {
        SaveInteractionPose();
        isOnTable = true;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (blockDisplay != null) blockDisplay.SetActive(false);

        Debug.Log("Đã vào bàn pha chế!");
    }
    private void EnterSinkView()
    {
        SaveInteractionPose();
        isUsingSink = true;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (blockDisplay != null) blockDisplay.SetActive(false);

        SwitchToSink();
    }
    private void ExitTableMode()
    {
        if (exitingInteraction) return;
        exitingInteraction = true;
        CancelCameraMove();
        bool wasEquipment = onEquipment;
        // Trả hóa chất từ máy về cốc giống đường quay về bàn 2, nhưng
        // KHÔNG chạy camera tới bàn 2 trước khi trả người chơi về chỗ đứng.
        try
        {
            if (wasEquipment) RestoreBeakerAtTable2();
        }
        finally
        {
            // Không để lỗi của máy/cốc làm người chơi bị mắc trong chế độ xem.
            isOnTable = false;
            isUsingSink = false;
            isOnDisplayRackSide = false;
            ResetStateCamera();

            if (interactionPoseSaved)
            {
                // Di chuyển khi Rigidbody vẫn kinematic và không va chạm.
                if (rb != null)
                {
                    rb.isKinematic = true;
                    rb.detectCollisions = false;
                    rb.position = savedPlayerPosition;
                    rb.rotation = savedPlayerRotation;
                }
                transform.SetPositionAndRotation(savedPlayerPosition, savedPlayerRotation);
                if (cam != null)
                {
                    cam.transform.localPosition = savedCameraLocalPosition;
                    cam.transform.localRotation = savedCameraLocalRotation;
                }
                xRotation = savedLookPitch;
                isAtSink = savedAtSink;
                if (blockDisplay != null) blockDisplay.SetActive(true);
                Physics.SyncTransforms();
                if (rb != null)
                {
                    rb.detectCollisions = savedDetectCollisions;
                    rb.isKinematic = savedKinematic;
                    if (!rb.isKinematic)
                    {
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                        rb.WakeUp();
                    }
                }
                interactionPoseSaved = false;
            }
            else
            {
                // Các đường vào trong script này luôn lưu pose. Nếu có script
                // ngoài sửa trực tiếp flags, không đoán vị trí thoát an toàn.
                if (blockDisplay != null) blockDisplay.SetActive(true);
                if (rb != null && rb.isKinematic)
                    rb.isKinematic = false;
                Debug.LogWarning("[PlayerController] Không có vị trí đứng đã lưu.", this);
            }
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            exitingInteraction = false;
            Debug.Log("Đã rời bàn pha chế!");
        }
    }

    public void SwitchToCamTable1()
    {
        isOnDisplayRackSide = false;
        ResetStateCamera();
        onCam1 = true;

        StartMoveCamera(tablePosition1, tableRotation1);
        if (BeakerPos != null) BeakerPos.MoveBeakerTo(BeakerPos.MatPos1);
        pipetPlace();
    }

    private void RestoreBeakerAtTable2()
    {
        BeakerController beaker = BeakerPos != null ? BeakerPos.GetComponent<BeakerController>() : null;
        if (beaker == null) beaker = FindAnyObjectByType<BeakerController>();
        ElectrolysisVisual visual = FindAnyObjectByType<ElectrolysisVisual>();
        if (visual != null && beaker != null) visual.AddAllToBeaker(beaker);
        if (BeakerPos != null) BeakerPos.MoveBeakerTo(BeakerPos.MatPos2);
    }

    public void SwitchToCamTable2()
    {
        isOnDisplayRackSide = false;
        ResetStateCamera();
        onCam2 = true;
        RestoreBeakerAtTable2();
        StartMoveCamera(tablePosition2, tableRotation2);
    }

    public void SwitchToCamDisplayStand()
    {
        isOnDisplayRackSide = true;
        ResetStateCamera();
        onDisplay = true;

        StartMoveCamera(displayPosition, displayRotation);
    }

    // Zoom vào máy đun / điện phân; không ghi đè pose đứng ban đầu.
    public void SwitchToEquipmentView(Vector3 targetLocalPos, Vector3 targetEulerRot)
    {
        if (exitingInteraction || isUsingSink) return;
        if (!isOnTable) EnterTableMode();
        isOnDisplayRackSide = false;
        ResetStateCamera();
        onEquipment = true;

        StartMoveCamera(targetLocalPos, targetEulerRot);
    }
    public void SwitchToSink()
    {
        ResetStateCamera();
        StartMoveCamera(sinkPosition, sinkRotation);
    }

    private void CancelCameraMove()
    {
        if (moveCamCoroutine == null) return;
        StopCoroutine(moveCamCoroutine);
        moveCamCoroutine = null;
    }

    public void StartMoveCamera(Vector3 targetLocalPos, Vector3 targetEulerRot)
    {
        if (exitingInteraction || cam == null) return;
        // Hỗ trợ đường gọi trực tiếp từ UnityEvent mà vẫn lưu chỗ đứng.
        if (!isOnTable && !isUsingSink && !onEquipment) EnterTableMode();
        if (!interactionPoseSaved) SaveInteractionPose();
        CancelCameraMove();
        Quaternion targetRot = Quaternion.Euler(targetEulerRot);
        if (camMoveDuration <= 0f)
        {
            transform.localPosition = targetLocalPos;
            cam.transform.rotation = targetRot;
            return;
        }
        moveCamCoroutine = StartCoroutine(MoveCameraRoutine(targetLocalPos, targetRot));
    }

    private System.Collections.IEnumerator MoveCameraRoutine(Vector3 targetLocalPos, Quaternion targetRot)
    {
        Vector3 startLocalPos = transform.localPosition;
        Quaternion startRot = cam.transform.rotation;

        float elapsedTime = 0f;
        float duration = Mathf.Max(0.001f, camMoveDuration);

        while (elapsedTime < duration)
        {
            elapsedTime += Time.deltaTime;
            float t = Mathf.Clamp01(elapsedTime / duration);
            t = t * t * (3f - 2f * t);

            transform.localPosition = Vector3.Lerp(startLocalPos, targetLocalPos, t);
            cam.transform.rotation = Quaternion.Slerp(startRot, targetRot, t);

            yield return null;
        }

        transform.localPosition = targetLocalPos;
        cam.transform.rotation = targetRot;
        moveCamCoroutine = null;
    }
    private void ResetStateCamera()
    {
        onCam1 = false; onCam2 = false; onDisplay = false; onEquipment = false;
    }
    public void pipetPlace()
    {
        if (pipetController == null || selected == null) return;
        readyToDispense = pipetController.heldVolumeMl > 0;
        if (!readyToDispense)
        {
            Vector3 pos = new Vector3(-3.55f,1.197f,9.8615f);
            Vector3 rot = new Vector3(0, -90, -19.058f);
            selected.SetPipetPos(pos, rot);
        }
        else
        {
            BeakerController beakerController = FindAnyObjectByType<BeakerController>();
            GameObject beaker = beakerController != null ? beakerController.gameObject : null;
            if (beaker == null) return;

            Vector3 temp = beaker.gameObject.transform.position;
            Vector3 pos = new Vector3(temp.x-0.03f, temp.y + 0.2f, temp.z);
            Vector3 rot = new Vector3(0f, -45f, 120f);
            selected.SetPipetPos(pos, rot);
        }
    }
    private void OnTriggerEnter(Collider other)
    {
        if(other.gameObject.CompareTag("StandingAtSink"))
            isAtSink = true;
    }
    private void OnTriggerExit(Collider other)
    {
        if (other.gameObject.CompareTag("StandingAtSink"))
            isAtSink = false;
    }
}
