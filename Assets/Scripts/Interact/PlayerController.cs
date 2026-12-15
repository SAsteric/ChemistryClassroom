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

    //Lưu trạng thái camera
    public bool onCam1 = false;
    public bool onCam2 = false;
    private bool onDisplay = false;
    // True while the camera is zoomed onto a table machine (heatlamp /
    // electrolysis machine) through BeakerPosOnTable. Set via
    // SwitchToEquipmentView so the LEFT arrow knows to go back to cam2.
    public bool onEquipment = false;
    public bool isAtSink = false;
    public bool isUsingSink = false;
    [SerializeField] private GameObject pipet;

    [Header("Cấu hình chuyển Camera")]
    public float camMoveDuration = 0.5f;
    private Coroutine moveCamCoroutine;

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

        blockDisplay.SetActive(true);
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
    }

    private void Update()
    {
        Vector2 lookInput = input.Player.Look.ReadValue<Vector2>();

        if (!isOnTable && !isUsingSink && !onEquipment)
        {
            ProcessLook(lookInput);
        }
    }

    private void FixedUpdate()
    {
        if (!isOnTable && !isUsingSink && !onEquipment)
        {
            Vector2 moveInput = input.Player.Move.ReadValue<Vector2>();
            PlayerMove(moveInput);
        }
    }

    private void PlayerMove(Vector2 movement)
    {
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
    private void OnExitTable(InputAction.CallbackContext context)
    {
        isUsingSink = false;
        onEquipment = false;
        ExitTableMode();
    }
    private void OnSwitchSideLeft(InputAction.CallbackContext context)
    {
        // Zoomed onto the heatlamp / electrolysis machine: go back to the
        // table that holds both machines (cam2), not the middle table.
        if (onEquipment)
            SwitchToCamTable2();
        else if (onCam1)
            SwitchToCamDisplayStand();
        else if (onCam2)
            SwitchToCamTable1();
    }
    private void OnSwitchSideRight(InputAction.CallbackContext context)
    {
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
    private void EnterTableMode()
    {
        isOnTable = true;
        rb.isKinematic = true;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        blockDisplay.SetActive(false);

        Debug.Log("Đã vào bàn pha chế!");
    }
    private void EnterSinkView()
    {
        isUsingSink = true;
        if (rb != null)
            rb.isKinematic = true;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (blockDisplay != null)
            blockDisplay.SetActive(false);

        SwitchToSink();
    }
    private void ExitTableMode()
    {
        isOnTable = false;
        rb.isKinematic = false;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        blockDisplay.SetActive(true);

        Debug.Log("Đã rời bàn pha chế!");
    }

    public void SwitchToCamTable1()
    {
        isOnDisplayRackSide = false;
        ResetStateCamera();
        onCam1 = true;

        StartMoveCamera(tablePosition1, tableRotation1);
        BeakerPos.MoveBeakerTo(BeakerPos.MatPos1);
        pipetPlace();
    }

    public void SwitchToCamTable2()
    {
        isOnDisplayRackSide = false;
        ResetStateCamera();
        onCam2 = true;
        BeakerController beaker = FindAnyObjectByType<BeakerController>();
        ElectrolysisVisual visual = FindAnyObjectByType<ElectrolysisVisual>();
        visual.AddAllToBeaker(beaker);

        StartMoveCamera(tablePosition2, tableRotation2);
        BeakerPos.MoveBeakerTo(BeakerPos.MatPos2);
    }

    public void SwitchToCamDisplayStand()
    {
        isOnDisplayRackSide = true;
        ResetStateCamera();
        onDisplay = true;

        StartMoveCamera(displayPosition, displayRotation);
    }

    // Zoom onto one of the table machines (heatlamp / electrolysis machine).
    // Same as the other Switch methods but marks the state as onEquipment,
    // so OnSwitchSideLeft (and the HUD left arrow) returns to cam2 - the
    // table the machines sit on - instead of the middle table (table1).
    public void SwitchToEquipmentView(Vector3 targetLocalPos, Vector3 targetEulerRot)
    {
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

    public void StartMoveCamera(Vector3 targetLocalPos, Vector3 targetEulerRot)
    {
        if (moveCamCoroutine != null)
        {
            StopCoroutine(moveCamCoroutine);
        }
        moveCamCoroutine = StartCoroutine(MoveCameraRoutine(targetLocalPos, Quaternion.Euler(targetEulerRot)));
    }

    private System.Collections.IEnumerator MoveCameraRoutine(Vector3 targetLocalPos, Quaternion targetRot)
    {
        Vector3 startLocalPos = this.gameObject.transform.localPosition;
        Quaternion startRot = cam.transform.rotation;

        float elapsedTime = 0f;

        while (elapsedTime < camMoveDuration)
        {
            elapsedTime += Time.deltaTime;
            float t = elapsedTime / camMoveDuration;

            t = t * t * (3f - 2f * t);

            this.gameObject.transform.localPosition = Vector3.Lerp(startLocalPos, targetLocalPos, t);
            cam.transform.rotation = Quaternion.Slerp(startRot, targetRot, t);

            yield return null;
        }

        this.gameObject.transform.localPosition = targetLocalPos;
        cam.transform.rotation = targetRot;
        moveCamCoroutine = null;
    }
    private void ResetStateCamera()
    {
        onCam1 = false; onCam2 = false; onDisplay = false; onEquipment = false;
    }
    private void pipetPlace()
    {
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