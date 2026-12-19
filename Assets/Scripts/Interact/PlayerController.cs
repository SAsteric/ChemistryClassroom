using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerController : MonoBehaviour
{
    [Header("Movement")]
    public float walking = 3f;
    public float running = 5f;
    private float currentSpeed;
    private CapsuleCollider playerCollider;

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
    private bool isRunning;
    private bool isCrouching;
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

    [Header("Vị trí đứng khi rời bàn")]
    [SerializeField, Min(0.5f)] private float nearbyExitRadius = 3.5f;
    [SerializeField, Range(0.05f, 0.5f)] private float exitFloorTolerance = 0.25f;
    [SerializeField, Min(0f)] private float exitBackOffset = 0.35f;
    // Tùy chọn: chỉ cần gán nếu bố trí phòng đặc biệt khiến tìm tự động thất bại.
    [SerializeField] private Transform rackExitPoint, middleExitPoint, equipmentTableExitPoint, sinkExitPoint;
    private bool viewTargetSaved, standingGeometryValid;
    private Vector3 viewTargetPosition;
    private Quaternion viewTargetRotation;
    private float standingFloorY, standingFootOffset;
    private Vector3 standingHalfSize;
    private const float ExitSkin = 0.04f;
    private bool standingRound;
    private float standingRadius;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        playerCollider = GetComponent<CapsuleCollider>();
        input = new InputSystem_Actions();
        inventory = FindAnyObjectByType<InventoryManager>();
        blockDisplay = GameObject.FindGameObjectWithTag("BlockDisplay");
        pipet = GameObject.FindGameObjectWithTag("Pipet");
        pipetController = FindAnyObjectByType<PipetController>();
        BeakerPos = FindAnyObjectByType<BeakerPosOnTable>();
        selected = FindAnyObjectByType<SelectBottle>();
        isRunning = false;
        isCrouching = false;
        currentSpeed = walking;
        if (rb != null)
        {
            rb.freezeRotation = true;
        }

        SetStandingCursor();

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
    // Android must leave the screen pointer free for its on-screen UI.
    // The desktop continues to use normal locked first-person mouse-look.
    private static void SetStandingCursor()
    {
        Cursor.lockState = Application.isMobilePlatform ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = false;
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
        isRunning = input.Player.Run.IsPressed();
        input.Player.Run.performed += OnPressShift;
        input.Player.Run.canceled += OnPressShift;

        input.Player.Crouch.performed += OnPressCtl;
    }

    private void OnDisable()
    {
        input.Player.Exit.performed -= OnExitTable;
        input.Player.Interact.performed -= OnInteract;
        input.Player.OnScreenLeft.performed -= OnSwitchSideLeft;
        input.Player.OnScreenRight.performed -= OnSwitchSideRight;

        input.Player.Run.performed -= OnPressShift;
        input.Player.Run.canceled -= OnPressShift;
        isRunning = false;

        input.Player.Crouch.performed -= OnPressCtl;
        input.Disable();
        CancelCameraMove();
        // Nếu controller bị tắt giữa chừng, không để lại Rigidbody bị khóa.
        if (interactionPoseSaved)
            ExitTableMode();
    }

    private void Update()
    {
        if (PauseMenu.BlocksGameplayInput) return;
        Vector2 lookInput = input.Player.Look.ReadValue<Vector2>();

        if (!isOnTable && !isUsingSink && !onEquipment && !exitingInteraction)
        {
            ProcessLook(lookInput);
        }
    }

    private void FixedUpdate()
    {
        if (PauseMenu.BlocksGameplayInput)
        {
            // Tab frees the mouse without pausing physics. Don't keep the
            // player's previous walking velocity while clicking the shortcut.
            if (!PauseMenu.IsPaused && !isOnTable && !isUsingSink && !onEquipment && !exitingInteraction)
                PlayerMove(Vector2.zero);
            return;
        }
        if (!isOnTable && !isUsingSink && !onEquipment && !exitingInteraction)
        {
            Vector2 moveInput = input.Player.Move.ReadValue<Vector2>();
            PlayerMove(moveInput);
        }
    }

    private void SetSpeed(bool runningState)
    {
        isRunning = runningState;
    }

    private void PlayerMove(Vector2 movement)
    {
        if (rb == null || rb.isKinematic) return;
        Vector3 moveDirection = transform.right * movement.x + transform.forward * movement.y;
        moveDirection.Normalize(); // Đảm bảo di chuyển chéo không bị nhanh hơn
        currentSpeed = isRunning && !isCrouching ? running : walking;
        Vector3 currentVelocity = rb.linearVelocity;
        rb.linearVelocity = new Vector3(moveDirection.x * currentSpeed, currentVelocity.y, moveDirection.z * currentSpeed);
    }
    private void PlayerCrouch()
    {
        if (rb == null || rb.isKinematic) return;
        isCrouching = !isCrouching;
        playerCollider.height = isCrouching ? (1.8f * 1 / 2) : 1.8f;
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
    private void OnPressCtl(InputAction.CallbackContext context) { if (!PauseMenu.BlocksGameplayInput) PlayerCrouch(); }
    private void OnPressShift(InputAction.CallbackContext context)
    {
        SetSpeed(context.ReadValueAsButton());
    }
    private void OnInteract(InputAction.CallbackContext context)
    {
        if (PauseMenu.BlocksGameplayInput) return;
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
    // Escape now opens PauseMenu. The HUD X uses the public ExitInteraction API.
    private void OnExitTable(InputAction.CallbackContext context)
    {
        // Keep Escape as the legacy exit action only when no pause menu is available.
        if (PauseMenu.IsAvailable) return;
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
        if (PauseMenu.BlocksGameplayInput) return;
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
        if (PauseMenu.BlocksGameplayInput) return;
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
        viewTargetSaved = false;
        Physics.SyncTransforms();
        CaptureStandingGeometry();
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
        Vector3 exitPosition = savedPlayerPosition;
        Quaternion exitRotation = savedPlayerRotation;
        float exitPitch = savedLookPitch;
        bool nearby = false;
        // Bật lại các vật cản bình thường TRƯỚC khi thử vị trí đứng.
        if (blockDisplay != null) blockDisplay.SetActive(true);
        Physics.SyncTransforms();
        if (interactionPoseSaved && isActiveAndEnabled)
        {
            if (TryFindNearbyExit(out Vector3 safePosition, out Quaternion safeRotation, out float safePitch))
            {
                exitPosition = safePosition;
                exitRotation = safeRotation;
                exitPitch = safePitch;
                nearby = true;
            }
            else
            {
                // Không bao giờ khóa chế độ tương tác chỉ vì tìm chỗ đứng thất bại.
                // Thử chỗ cũ và vùng gần đó, cuối cùng dùng pose đã lưu lúc vào.
                if (!TryStandingPose(savedPlayerPosition, out exitPosition) &&
                    !FindClearNear(savedPlayerPosition, Vector3.zero, Mathf.Max(2f, nearbyExitRadius), out exitPosition))
                    exitPosition = savedPlayerPosition;
                if (viewTargetSaved)
                {
                    Vector3 f = viewTargetRotation * Vector3.forward;
                    Vector3 horizontal = Vector3.ProjectOnPlane(f, Vector3.up);
                    if (horizontal.sqrMagnitude > 0.0001f) exitRotation = Quaternion.LookRotation(horizontal, Vector3.up);
                    exitPitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg, -80f, 80f);
                    nearby = true;
                }
                Debug.LogWarning("[PlayerController] Dùng vị trí thoát dự phòng.", this);
            }
        }
        try
        {
            if (wasEquipment) RestoreBeakerAtTable2();
        }
        finally
        {
            isOnTable = false;
            isUsingSink = false;
            isOnDisplayRackSide = false;
            ResetStateCamera();
            if (interactionPoseSaved)
            {
                if (rb != null)
                {
                    rb.isKinematic = true;
                    rb.detectCollisions = false;
                    rb.position = exitPosition;
                    rb.rotation = exitRotation;
                }
                transform.SetPositionAndRotation(exitPosition, exitRotation);
                if (cam != null)
                {
                    cam.transform.localPosition = savedCameraLocalPosition;
                    cam.transform.localRotation = nearby ? Quaternion.Euler(exitPitch, 0f, 0f) : savedCameraLocalRotation;
                }
                xRotation = exitPitch;
                // Trigger bồn rửa sẽ cập nhật lại khi collider player hoạt động.
                isAtSink = nearby ? false : savedAtSink;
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
                viewTargetSaved = false;
            }
            else
            {
                if (rb != null && rb.isKinematic) rb.isKinematic = false;
                Debug.LogWarning("[PlayerController] Không có vị trí đứng đã lưu.", this);
            }
            SetStandingCursor();
            exitingInteraction = false;
            Debug.Log("Đã rời bàn pha chế!");
        }
    }

    // Lấy kích thước collider thực tế trước khi tắt va chạm. Dùng hộp bao
    // thận trọng để kiểm tra cả khoảng trống đầu, chân và hai bên người chơi.
    private void CaptureStandingGeometry()
    {
        standingGeometryValid = false;
        if (rb == null) return;
        Bounds bounds = default;
        bool found = false;
        float horizontalRadius = 0f;
        int shapeCount = 0;
        bool roundShape = false;
        foreach (Collider c in GetComponentsInChildren<Collider>())
        {
            if (c == null || !c.enabled || c.isTrigger || c.attachedRigidbody != rb) continue;
            Bounds b = c.bounds;
            shapeCount++;
            if (!found) { bounds = b; found = true; }
            else bounds.Encapsulate(b);
            Vector3 centerOffset = b.center - transform.position;
            float offset = new Vector2(centerOffset.x, centerOffset.z).magnitude;
            bool round = c is SphereCollider || (c is CapsuleCollider capsule && capsule.direction == 1 &&
                Mathf.Abs(Vector3.Dot(c.transform.up, Vector3.up)) > 0.99f);
            roundShape = round && offset < 0.02f;
            float radius = round ? Mathf.Max(b.extents.x, b.extents.z) :
                new Vector2(b.extents.x, b.extents.z).magnitude;
            horizontalRadius = Mathf.Max(horizontalRadius, offset + radius);
        }
        if (!found || bounds.size.y < 0.01f) return;
        standingFootOffset = transform.position.y - bounds.min.y;
        // Hộp vuông theo trục thế giới, đủ rộng cho cả xoay thân khi thoát.
        float half = horizontalRadius;
        standingHalfSize = new Vector3(half + 0.015f, bounds.extents.y, half + 0.015f);
        standingRound = shapeCount == 1 && roundShape;
        standingRadius = half;
        standingFloorY = bounds.min.y;
        if (TryExitFloor(transform.position, out float ground)) standingFloorY = ground;
        standingGeometryValid = true;
    }

    private bool IsExitObstacle(Collider c)
    {
        return c != null && !c.isTrigger && c.attachedRigidbody != rb &&
            !c.transform.IsChildOf(transform) &&
            !Physics.GetIgnoreLayerCollision(gameObject.layer, c.gameObject.layer);
    }

    private bool TryExitFloor(Vector3 horizontal, out float y)
    {
        y = 0f;
        float tolerance = Mathf.Max(0.35f, exitFloorTolerance);
        Vector3 origin = new Vector3(horizontal.x, standingFloorY + tolerance + ExitSkin, horizontal.z);
        float nearest = float.PositiveInfinity;
        foreach (RaycastHit hit in Physics.RaycastAll(origin, Vector3.down, 2f * tolerance + ExitSkin,
                     ~0, QueryTriggerInteraction.Ignore))
        {
            if (!IsExitObstacle(hit.collider) || hit.normal.y < 0.65f || hit.distance >= nearest) continue;
            nearest = hit.distance;
            y = hit.point.y;
        }
        return !float.IsPositiveInfinity(nearest);
    }

    private Vector3 ExitBoxCenter(Vector3 pose)
    {
        return pose + Vector3.up * (standingHalfSize.y - standingFootOffset);
    }

    private bool TryStandingPose(Vector3 horizontal, out Vector3 pose)
    {
        pose = horizontal;
        if (!standingGeometryValid || !TryExitFloor(horizontal, out float ground)) return false;
        pose.y = ground + standingFootOffset + ExitSkin;
        Collider[] hits;
        if (standingRound)
        {
            float r = Mathf.Max(0.01f, standingRadius);
            Vector3 center = ExitBoxCenter(pose);
            float segment = Mathf.Max(0f, standingHalfSize.y - r);
            hits = Physics.OverlapCapsule(center - Vector3.up * segment, center + Vector3.up * segment,
                r, ~0, QueryTriggerInteraction.Ignore);
        }
        else
        {
            hits = Physics.OverlapBox(ExitBoxCenter(pose), standingHalfSize, Quaternion.identity,
                ~0, QueryTriggerInteraction.Ignore);
        }
        foreach (Collider c in hits) if (IsExitObstacle(c)) return false;
        return true;
    }

    private float ExitScore(Vector3 position, Vector3 preferred, Vector3 forward)
    {
        Vector3 d = position - preferred; d.y = 0f;
        // Hướng nhìn chỉ dùng để ưu tiên, không bao giờ là điều kiện từ chối.
        return d.magnitude + Mathf.Max(0f, Vector3.Dot(d, forward)) * 0.6f;
    }

    private bool FindClearNear(Vector3 preferred, Vector3 forward, float radius, out Vector3 position)
    {
        position = preferred;
        if (!standingGeometryValid) return false;
        if (TryStandingPose(preferred, out position)) return true;
        // Tìm trực tiếp điểm đứng gần nhất, không tìm đường nối về điểm vào.
        // Lưới cố định theo tọa độ thế giới, không phụ thuộc góc xoay camera.
        radius = Mathf.Clamp(radius, 0.5f, 8f);
        const float spacing = 0.25f;
        int n = Mathf.CeilToInt(radius / spacing);
        var candidates = new List<Vector3>();
        for (int x = -n; x <= n; x++)
            for (int z = -n; z <= n; z++)
            {
                Vector3 offset = new Vector3(x * spacing, 0f, z * spacing);
                if (offset.sqrMagnitude > 0f && offset.sqrMagnitude <= radius * radius)
                    candidates.Add(preferred + offset);
            }
        candidates.Sort((a, b) => ExitScore(a, preferred, forward).CompareTo(ExitScore(b, preferred, forward)));
        foreach (Vector3 candidate in candidates)
            if (TryStandingPose(candidate, out position)) return true;
        position = preferred;
        return false;
    }

    private bool TryFindNearbyExit(out Vector3 position, out Quaternion rotation, out float pitch)
    {
        position = savedPlayerPosition; rotation = savedPlayerRotation; pitch = savedLookPitch;
        if (!standingGeometryValid || !viewTargetSaved) return false;
        Vector3 forward = viewTargetRotation * Vector3.forward;
        Vector3 flat = Vector3.ProjectOnPlane(forward, Vector3.up);
        if (flat.sqrMagnitude < 0.01f && onEquipment)
            flat = Vector3.ProjectOnPlane(Quaternion.Euler(tableRotation2) * Vector3.forward, Vector3.up);
        if (flat.sqrMagnitude < 0.01f)
            flat = Vector3.ProjectOnPlane(savedPlayerRotation * Vector3.forward, Vector3.up);
        if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
        flat.Normalize();
        rotation = Quaternion.LookRotation(flat, Vector3.up);
        pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg, -80f, 80f);
        Transform marker = isUsingSink ? sinkExitPoint : onEquipment || onCam2 ? equipmentTableExitPoint :
            isOnDisplayRackSide || onDisplay ? rackExitPoint : middleExitPoint;
        if (marker != null && TryStandingPose(marker.position, out position)) return true;
        Vector3 preferred = viewTargetPosition - flat * Mathf.Max(0f, exitBackOffset);
        if (FindClearNear(preferred, flat, nearbyExitRadius, out position)) return true;
        // Máy có thể có góc nhìn sâu trong bàn. Thử góc bàn thiết bị đã có sẵn.
        if (onEquipment)
        {
            Vector3 tableWorld = transform.parent != null ? transform.parent.TransformPoint(tablePosition2) : tablePosition2;
            Vector3 tableForward = Vector3.ProjectOnPlane(Quaternion.Euler(tableRotation2) * Vector3.forward, Vector3.up).normalized;
            if (FindClearNear(tableWorld - tableForward * exitBackOffset, tableForward, nearbyExitRadius, out position)) return true;
        }
        return false;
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
        // Ghi đích của góc nhìn mới, kể cả khi người chơi thoát giữa lúc chuyển camera.
        viewTargetPosition = transform.parent != null ? transform.parent.TransformPoint(targetLocalPos) : targetLocalPos;
        viewTargetRotation = targetRot;
        viewTargetSaved = true;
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
            Vector3 pos2 = new Vector3(-3.6042f, 1.197f, 9.8628f);
            Vector3 rot2 = new Vector3(0, 90, 25f);
            selected.SetPipetPos(pos, rot);
            selected.SetSpoonPos(pos2, rot2);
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
