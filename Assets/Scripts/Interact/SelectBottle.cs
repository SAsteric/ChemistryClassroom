using TMPro;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class SelectBottle : MonoBehaviour
{
    private BottleController bottleController;
    private GameObject pipet;
    private PipetController pipetController;
    private GameObject spoon;
    private PipetController spoonController;
    private BeakerController beakerController;
    private PlayerController player;
    private InventoryManager inventory;
    private Camera cam;
    private InputSystem_Actions input;
    private bool wasOnTable;

    [Header("Định lượng dung dịch và nút")]
    [SerializeField] private InputField amountInputField;
    private ClickChangePos click;

    [Header("Bình khí tại bàn giữa")]
    [SerializeField] private Vector3 gasTablePosition = new Vector3(-4.109f, 1.18023f, 10.336f);

    private PipetController activeToolController;
    private bool isLastSelectedSolid;
    [Header("Vị trí mặc định của Pipet và Spoon")]
    [SerializeField] private Vector3 defaultPipetPos = new Vector3(-3.55f, 1.197f, 9.8615f);
    [SerializeField] private Vector3 defaultPipetRot = new Vector3(0f, -90f, -19.058f);
    [SerializeField] private Vector3 defaultSpoonPos = new Vector3(-3.6042f, 1.1997f, 9.8628f);
    [SerializeField] private Vector3 defaultSpoonRot = new Vector3(0f, 90f, 25f);
    [Tooltip("Khoảng cách tối đa từ vị trí đặt bình khí trước khi coi bình đã rời bàn.")]
    [SerializeField] private float gasStationTolerance = 0.45f;
    private BottleController readyGasBottle;
    private BottleController pouringGasBottle;
    private bool gasStationOccupiedByUs;

    // Giữ danh tính bình thật, không phụ thuộc vào lựa chọn chuột sau đó.
    public BottleController ReadyGasBottle => IsGasAtStation(readyGasBottle) ? readyGasBottle : null;
    public bool IsGasPouring => pouringGasBottle != null;
    public bool IsGasStationAvailable => click != null && !click.hasMiniGas;

    private void Awake()
    {
        if (cam == null) cam = Camera.main;
        beakerController = FindAnyObjectByType<BeakerController>();
        player = FindAnyObjectByType<PlayerController>();
        input = new InputSystem_Actions();
        inventory = FindAnyObjectByType<InventoryManager>();
        pipet = GameObject.FindGameObjectWithTag("Pipet");
        spoon = GameObject.FindGameObjectWithTag("Spoon");
        if (pipet != null)
            pipetController = pipet.GetComponent<PipetController>()
                              ?? pipet.GetComponentInChildren<PipetController>(true);

        if (spoon != null)
            spoonController = spoon.GetComponent<PipetController>()
                              ?? spoon.GetComponentInChildren<PipetController>(true);

        Debug.Log($"[Awake] pipet={pipet} | pipetCtrl={pipetController} | spoon={spoon} | spoonCtrl={spoonController}");
        activeToolController = pipetController;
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
        StopPour();
        input.Player.Attack.performed -= OnSelectBottle;
        input.Player.Take.performed -= OnGetBottle;
        input.Disable();
    }
    private void Update()
    {
        // Giải phóng đúng bình ở trạm khi nó bị nhặt lên, phá hủy hoặc di chuyển.
        if (gasStationOccupiedByUs && !IsGasAtStation(readyGasBottle)) ReleaseGasStation();
        if (pouringGasBottle != null && !CanPumpReadyGas()) StopPour();
        if (player == null) return;
        bool onTable = player.isOnTable;
        if (!onTable && wasOnTable && bottleController != null)
        {
            ResetSelectBottle();
            Debug.Log("Đã rời bàn pha chế - bỏ chọn bottle.");
        }
        wasOnTable = onTable;
    }
    private bool PointerOverUi()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }
    private void OnSelectBottle(InputAction.CallbackContext context)
    {
        if (player != null && player.isOnTable) SelectInfront();
    }
    private void OnGetBottle(InputAction.CallbackContext context)
    {
        if (player != null && player.isOnTable && bottleController != null) PickUp();
    }
    public void OnSuckButtonClicked()
    {
        if (bottleController == null)
        {
            Debug.Log("Chưa chọn chai để hút/múc!");
            return;
        }
        if (bottleController.CompareTag("GasBottle"))
        {
            Debug.Log("Hãy chuyển bình khí đến bàn giữa để bơm khí.");
            return;
        }

        PipetController tool = GetToolForBottle(bottleController);
        if (tool == null)
        {
            Debug.LogError("Không tìm thấy PipetController/SpoonController phù hợp!");
            return;
        }

        string inputText = amountInputField != null ? amountInputField.text.Trim() : "";
        float amount;
        if (string.IsNullOrEmpty(inputText)) amount = tool.defaultSuckAmount;
        else if (!float.TryParse(inputText, out amount) || amount <= 0f)
        {
            Debug.LogError("Dữ liệu nhập vào không phải là số hợp lệ!");
            return;
        }

        activeToolController = tool;
        ExecuteSuckFromBottle(bottleController, tool, amount);
    }
    private PipetController GetToolForBottle(BottleController bottle)
    {
        bool isSolid = bottle != null && bottle.Substance != null && bottle.Substance.isSolid;
        return isSolid ? spoonController : pipetController;
    }
    public void OnDispenseButtonClicked()
    {
        PipetController tool = activeToolController;
        if (tool == null)
        {
            tool = isLastSelectedSolid ? spoonController : pipetController;
        }

        if (tool == null)
        {
            Debug.LogError("Không tìm thấy PipetController/SpoonController!");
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
        if (string.IsNullOrEmpty(inputText)) amount = tool.defaultSuckAmount;
        else if (!float.TryParse(inputText, out amount) || amount <= 0f)
        {
            Debug.LogError("Dữ liệu nhập vào không phải là số hợp lệ!");
            return;
        }

        ExecuteDispenseToBeaker(beakerController, tool, amount);
    }
    private void ExecuteSuckFromBottle(BottleController bottle, PipetController tool, float amount)
    {
        Debug.Log($"[Before Suck] Tool={tool.name} | Bottle={bottle.name} | Sub={bottle.Substance?.DisplayName} | Solid={bottle.Substance?.isSolid} | BottleVol={bottle.CurrentVolume} | ReqAmount={amount}");
        tool.SuckFromBottle(bottle, amount);
        Debug.Log($"[After Suck] Tool={tool.name} | BottleVolNow={bottle.CurrentVolume}");
        if (amountInputField != null) amountInputField.text = "";
    }
    private void ExecuteDispenseToBeaker(BeakerController beaker, PipetController tool, float amount)
    {
        Debug.Log($"[Before Dispense] Tool={tool.name} | Beaker={beaker.name} | ReqAmount={amount}");
        tool.DispenseToBeaker(beaker, amount);
        if (amountInputField != null) amountInputField.text = "";
    }
    private void SelectInfront()
    {
        if (Mouse.current == null || PointerOverUi()) return;
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        Vector2 mousePosition = Mouse.current.position.ReadValue();
        Ray ray = cam.ScreenPointToRay(mousePosition);
        RaycastHit hit;
        if (Physics.Raycast(ray, out hit))
        {
            BottleController bottle = hit.collider.GetComponentInParent<BottleController>();
            if (bottle != null && (bottle.CompareTag("Bottle") || bottle.CompareTag("GasBottle")))
            {
                bottleController = bottle;
                if (bottle.CompareTag("GasBottle")) player.pipetPlace();
                Debug.Log($"Đã chọn bottle {bottle.name}");
                if (bottle.CompareTag("Bottle"))
                {
                    bool isSolid = bottle.Substance != null && bottle.Substance.isSolid;
                    isLastSelectedSolid = isSolid;
                    activeToolController = isSolid ? spoonController : pipetController;

                    Vector3 bottlePos = bottle.transform.position;
                    Vector3 toolPos = new Vector3(bottlePos.x - 0.02f, bottlePos.y + 0.3f, bottlePos.z - 0.02f);
                    Vector3 toolRotation1 = new Vector3(0f, -45f, 120f);
                    Vector3 toolRotation2 = new Vector3(0f, -45f, -60f);

                    if (player.isOnDisplayRackSide)
                    {
                        if (isSolid)
                        {
                            SetPipetPos(defaultPipetPos, defaultPipetRot);
                            SetSpoonPos(toolPos, toolRotation2);
                        }
                        else
                        {
                            SetSpoonPos(defaultSpoonPos, defaultSpoonRot);
                            SetPipetPos(toolPos, toolRotation1);
                        }
                    }
                }
            }
            else if (bottleController != null) ResetSelectBottle();
        }
        else if (bottleController != null) ResetSelectBottle();
    }
    public void SetPipetPos(Vector3 pos, Vector3 rotation)
    {
        if (pipet == null) return;
        pipet.transform.position = pos;
        pipet.transform.eulerAngles = rotation;
    }
    public void SetSpoonPos(Vector3 pos, Vector3 rotation)
    {
        if (spoon == null) return;
        spoon.transform.position = pos;
        spoon.transform.eulerAngles = rotation;
    }
    private void ResetSelectBottle() { bottleController = null; }
    public void PickUp()
    {
        if (bottleController == null)
        {
            Debug.Log("Chưa chọn vật phẩm cần lấy!");
            return;
        }
        BottleController selected = bottleController;
        PickupItem itemToPick = selected.GetComponent<PickupItem>();
        if (itemToPick != null && inventory != null)
        {
            if (selected == pouringGasBottle) StopPour();
            inventory.AddItem(itemToPick);
            // AddItem trả void. Chỉ giải phóng trạm nếu bình thực sự vào túi.
            if (selected.gameObject.activeInHierarchy) return;
            if (selected == readyGasBottle) ReleaseGasStation();
            ResetSelectBottle();
            SetPipetPos(defaultPipetPos, defaultPipetRot);
            SetSpoonPos(defaultSpoonPos, defaultSpoonRot);
            return;
        }
        Debug.Log("Chưa chọn vật phẩm cần lấy!");
    }

    // Giữ chữ ký cũ để các UnityEvent trong scene vẫn hợp lệ.
    public void ChangePosToTable() { TryChangePosToTable(bottleController); }

    // HUD truyền chính xác bình đã chọn, không tìm toàn bộ MiniGas trong scene.
    public bool TryChangePosToTable(BottleController selected)
    {
        if (player == null || !player.isOnTable || !player.isOnDisplayRackSide || player.isUsingSink ||
            selected == null || !selected.isActiveAndEnabled || !selected.CompareTag("GasBottle")) return false;
        if (click == null) click = FindAnyObjectByType<ClickChangePos>();
        if (gasStationOccupiedByUs && !IsGasAtStation(readyGasBottle)) ReleaseGasStation();
        if (click == null || click.hasMiniGas)
        {
            Debug.Log("Đã có MiniGas tại điểm ready, vui lòng lấy về trước khi chuyển bình!");
            return false;
        }
        bottleController = selected;
        click.AirConduct_ReadyPos();
        selected.transform.position = gasTablePosition;
        readyGasBottle = selected;
        gasStationOccupiedByUs = true;
        click.hasMiniGas = true;
        player.SwitchToCamTable1();
        return true;
    }
    private bool IsGasAtStation(BottleController bottle)
    {
        return bottle != null && bottle.isActiveAndEnabled && bottle.CompareTag("GasBottle") &&
            Vector3.Distance(bottle.transform.position, gasTablePosition) <= Mathf.Max(0.01f, gasStationTolerance);
    }
    private void ReleaseGasStation()
    {
        StopPour();
        readyGasBottle = null;
        gasStationOccupiedByUs = false;
        if (click != null)
        {
            click.hasMiniGas = false;
            click.AirConduct_Normal();
        }
    }
    public bool CanPumpReadyGas()
    {
        BottleController bottle = ReadyGasBottle;
        return isActiveAndEnabled && player != null && player.isOnTable && player.onCam1 &&
            !player.isOnDisplayRackSide && !player.isUsingSink && !player.onEquipment &&
            bottle != null && bottle.Substance != null && bottle.CurrentVolume > 0f;
    }
    public void StartPour() { TryStartReadyGasPour(); }
    public bool TryStartReadyGasPour()
    {
        if (pouringGasBottle != null || !CanPumpReadyGas()) return false;
        pouringGasBottle = readyGasBottle;
        pouringGasBottle.StartHoldPour();
        return true;
    }
    public void StopPour()
    {
        // Không dùng bottleController ở đây: người chơi có thể đã chọn chai khác.
        BottleController bottle = pouringGasBottle;
        pouringGasBottle = null;
        if (bottle != null) bottle.StopHoldPour();
    }
}
