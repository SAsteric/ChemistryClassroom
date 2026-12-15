using TMPro;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class SelectBottle : MonoBehaviour
{   
    private BottleController bottleController;
    private PipetController pipetController;
    private BeakerController beakerController;
    private PlayerController player;
    private InventoryManager inventory;
    private Camera cam;

    private InputSystem_Actions input;

    private bool wasOnTable;   // FIX: edge detection for leaving the table

    [Header("Định lượng dung dịch và nút")]

    [SerializeField] private InputField amountInputField;

    [SerializeField] private GameObject pipet;

    private ClickChangePos click;

    private void Awake()
    {
        if (cam == null)
        {
            cam = Camera.main;
        }
        pipetController = FindAnyObjectByType<PipetController>();
        beakerController = FindAnyObjectByType<BeakerController>();
        player = FindAnyObjectByType<PlayerController>();
        input = new InputSystem_Actions();
        inventory = FindAnyObjectByType<InventoryManager>();
        pipet = GameObject.FindGameObjectWithTag("Pipet");
        click = FindAnyObjectByType<ClickChangePos>();
    }
    private void OnEnable()
    {
        input.Enable();
        input.Player.Attack.performed += OnSelectBottle;
        input.Player.Take.performed += OnGetBottle;
        wasOnTable = player != null && player.isOnTable;
    }
    private void OnDisable()
    {
        // FIX: this line was "+=" - every enable/disable cycle added ANOTHER
        // copy of the handler, so one click could fire the selection several
        // times after a few toggles.
        input.Player.Attack.performed -= OnSelectBottle;
        input.Player.Take.performed -= OnGetBottle;
        input.Disable();
    }

    private void Update()
    {
        // FIX: the old script never cleared its selection. Once a bottle was
        // clicked it stayed "selected" forever - the Take key still picked
        // it up minutes later and the pipet stayed parked on it. Leaving the
        // table now releases the selection.
        if (player == null) return;
        bool onTable = player.isOnTable;
        if (!onTable && wasOnTable && bottleController != null)
        {
            ResetSelectBottle();
            Debug.Log("Đã rời bàn pha chế - bỏ chọn bottle.");
        }
        wasOnTable = onTable;
    }

    // Clicks that land on ANY UI (the HUD, the team's panels) must not
    // raycast through the buttons into the world and select a bottle that
    // sits behind the interface.
    private bool PointerOverUi()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    private void OnSelectBottle(InputAction.CallbackContext context)
    {
        if (player.isOnTable)
            SelectInfront();
    }
    private void OnGetBottle(InputAction.CallbackContext context)
    {
        if (player.isOnTable && bottleController != null)
            PickUp();
    }
    public void OnSuckButtonClicked()
    {
        // FIX: guards - the old code passed a null bottle / a missing pipet
        // straight into PipetController and crashed or silently did nothing.
        if (bottleController == null)
        {
            Debug.Log("Chưa chọn chai để hút!");
            return;
        }
        if (pipetController == null)
            pipetController = FindAnyObjectByType<PipetController>(FindObjectsInactive.Include);
        if (pipetController == null)
        {
            Debug.LogError("Không tìm thấy PipetController!");
            return;
        }

        string inputText = amountInputField != null ? amountInputField.text.Trim() : "";

        float amount;
        if (string.IsNullOrEmpty(inputText))
        {
            // Nếu người chơi để trống ô nhập -> dùng giá trị mặc định của Pipet
            amount = pipetController.defaultSuckAmount;
        }
        else if (!float.TryParse(inputText, out amount) || amount <= 0f)
        {
            Debug.LogError("Dữ liệu nhập vào không phải là số hợp lệ!");
            return;
        }

        ExecuteSuckFromBottle(bottleController, amount);
    }
    public void OnDispenseButtonClicked()
    {
        if (pipetController == null)
            pipetController = FindAnyObjectByType<PipetController>(FindObjectsInactive.Include);
        if (pipetController == null)
        {
            Debug.LogError("Không tìm thấy PipetController!");
            return;
        }
        if (beakerController == null)
            beakerController = FindAnyObjectByType<BeakerController>(FindObjectsInactive.Include);
        if (beakerController == null)
        {
            Debug.LogError("Không tìm thấy BeakerController!");
            return;
        }

        string inputText = amountInputField != null ? amountInputField.text.Trim() : "";

        float amount;
        if (string.IsNullOrEmpty(inputText))
        {
            amount = pipetController.defaultSuckAmount;
        }
        else if (!float.TryParse(inputText, out amount))
        {
            Debug.LogError("Dữ liệu nhập vào không phải là số hợp lệ!");
            return;
        }
        else if (amount <= 0f)
        {
            // 0 hoặc số âm -> dùng giá trị mặc định, giống hành vi cũ
            amount = pipetController.defaultSuckAmount;
        }

        ExecuteDispenseToBeaker(beakerController, amount);
    }

    /// <summary>
    /// Hàm điều phối rút dung dịch từ Bottle truyền sang Pipet
    /// </summary>
    private void ExecuteSuckFromBottle(BottleController bottle, float amount)
    {
        pipetController.SuckFromBottle(bottle, amount);

        if (amountInputField != null)
            amountInputField.text = "";
    }
    /// <summary>
    /// Hàm điều phối bơm dung dịch từ Pipet truyền sang Beaker
    /// </summary>
    private void ExecuteDispenseToBeaker(BeakerController beaker, float amount)
    {
        pipetController.DispenseToBeaker(beaker, amount);

        Debug.Log($"Đã bơm {amount}ml từ ống bơm vào bình pha chế.");

        if (amountInputField != null)
            amountInputField.text = "";
    }
    /// <summary>
    /// Chọn bottle theo hướng chuột
    /// </summary>
    private void SelectInfront()
    {
        if (Mouse.current == null) return;
        if (PointerOverUi()) return;   // FIX: a click on a UI button is not a world click

        Vector2 mousePosition = Mouse.current.position.ReadValue();
        Ray ray = cam.ScreenPointToRay(mousePosition);
        RaycastHit hit;

        if (Physics.Raycast(ray, out hit))
        {
            BottleController bottle = hit.collider.GetComponentInParent<BottleController>();

            if (bottle != null && (bottle.CompareTag("Bottle") || bottle.CompareTag("GasBottle")))
            {
                bottleController = bottle;
                if(bottleController.CompareTag("GasBottle"))
                {
                    player.pipetPlace();
                }
                Debug.Log($"Đã chọn bottle {bottle.name}");

                if (bottle.CompareTag("Bottle"))
                {
                    Vector3 bottlePos = bottle.transform.position;
                    Vector3 pipetPos = new Vector3(bottlePos.x - 0.02f, bottlePos.y + 0.3f, bottlePos.z - 0.02f);
                    Vector3 pipetRotation = new Vector3(0f, -45f, 120f);
                    if (player.isOnDisplayRackSide)
                        SetPipetPos(pipetPos, pipetRotation);
                }
            }
            else
            {
                if (bottleController != null) ResetSelectBottle();
            }
        }
        else
        {
            // FIX: clicked empty space -> release the old selection
            if (bottleController != null) ResetSelectBottle();
        }
    }
    public void SetPipetPos(Vector3 pos, Vector3 rotation) 
    {
        pipet.transform.position = pos;
        pipet.transform.eulerAngles = rotation;
    }
    private void ResetSelectBottle()
    {
        bottleController = null;
    }
    /// <summary>
    /// Nhặt bottle đã chọn
    /// </summary>
    public void PickUp() 
    {
        // FIX: null guard (public method - callers other than OnGetBottle
        // could arrive here without a selection)
        if (bottleController == null)
        {
            Debug.Log("Chưa chọn vật phẩm cần lấy!");
            return;
        }

        if(bottleController.CompareTag("GasBottle"))
        {
            click.hasMiniGas = false;
            click.AirConduct_Normal();
        }

        PickupItem itemToPick = bottleController.GetComponent<PickupItem>();
        if (itemToPick != null) 
        { 
            inventory.AddItem(itemToPick);
            ResetSelectBottle();
            Vector3 pos = new Vector3(-3.55f, 1.197f, 9.8615f);
            Vector3 rot = new Vector3(0, -90, -19.058f);
            SetPipetPos(pos, rot);
            return;
        }
        Debug.Log("Chưa chọn vật phẩm cần lấy!");
    }
    public void ChangePosToTable()
    {
        if (bottleController == null)
            return;
        if (bottleController.gameObject.CompareTag("GasBottle"))
        {
            if (click != null && !click.hasMiniGas)
            {
                click.AirConduct_ReadyPos();
                Vector3 pos = new Vector3(-4.109f, 1.18023f, 10.336f);
                bottleController.transform.position = pos;
                click.hasMiniGas = true;
            }
            else
                Debug.Log("Đã có MiniGas tại điểm ready, vui lòng lấy về trước khi chuyển bình!");
        }
        player.SwitchToCamTable1();
    }
    public void StartPour()
    {
        if(bottleController != null)
            bottleController.StartHoldPour();
    }
    public void StopPour()
    {
        if (bottleController != null)
            bottleController.StopHoldPour();
    }
}
