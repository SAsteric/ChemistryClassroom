using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class SelectBottle : MonoBehaviour
{
    private BottleController bottleController;
    private GameObject pipet;
    [SerializeField] private PipetController pipetController;
    private GameObject spoon;
    [SerializeField] private PipetController spoonController;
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
    private readonly List<RaycastResult> uiHits = new List<RaycastResult>();

    public BottleController ReadyGasBottle => IsGasAtStation(readyGasBottle) ? readyGasBottle : null;
    public bool IsGasPouring => pouringGasBottle != null;
    public bool IsGasStationAvailable => click != null && !click.hasMiniGas;
    public BottleController SelectedBottle => bottleController;

    private void Awake()
    {
        input = new InputSystem_Actions();
        player = FindAnyObjectByType<PlayerController>();
        cam = player != null && player.cam != null ? player.cam : Camera.main;
        beakerController = FindAnyObjectByType<BeakerController>();
        inventory = FindAnyObjectByType<InventoryManager>();
        ResolveToolReferences();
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
        if (gasStationOccupiedByUs && !IsGasAtStation(readyGasBottle)) ReleaseGasStation();
        if (pouringGasBottle != null && !CanPumpReadyGas()) StopPour();
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (player == null) return;
        bool onTable = player.isOnTable;
        if (!onTable && wasOnTable && bottleController != null)
        {
            ResetSelectBottle();
            Debug.Log("Đã rời bàn pha chế - bỏ chọn bottle.");
        }
        wasOnTable = onTable;
    }

    // The saved Map scene names and tags the two tools Pipet and Spoon.
    // Prefer assigned references, then tags, then the exact existing object names.
    // Reading GameObject.tag is safe even if a local TagManager is missing a tag;
    // CompareTag("Spoon") throws in that case and used to interrupt both actions.
    private static int ToolMatch(PipetController tool, string expected)
    {
        int score = 0;
        for (Transform t = tool.transform; t != null; t = t.parent)
        {
            if (string.Equals(t.gameObject.tag, expected, System.StringComparison.Ordinal))
                return 2;
            if (string.Equals(t.name, expected, System.StringComparison.OrdinalIgnoreCase))
                score = 1;
        }
        return score;
    }
    private void ResolveToolReferences()
    {
        if (pipetController == null || spoonController == null)
        {
            PipetController bestPipet = null, bestSpoon = null;
            int pipetScore = 0, spoonScore = 0;
            foreach (PipetController tool in FindObjectsByType<PipetController>(FindObjectsInactive.Include))
            {
                if (tool == null || tool.gameObject.scene != gameObject.scene) continue;
                int p = ToolMatch(tool, "Pipet"), s = ToolMatch(tool, "Spoon");
                if (p > pipetScore && p > s && tool != spoonController)
                { bestPipet = tool; pipetScore = p; }
                if (s > spoonScore && s > p && tool != pipetController)
                { bestSpoon = tool; spoonScore = s; }
            }
            if (pipetController == null) pipetController = bestPipet;
            if (spoonController == null) spoonController = bestSpoon;
        }
        pipet = pipetController != null ? pipetController.gameObject : null;
        spoon = spoonController != null ? spoonController.gameObject : null;
    }
    public PipetController GetToolForBottle(BottleController bottle)
    {
        ResolveToolReferences();
        if (bottle == null || bottle.Substance == null) return null;
        return bottle.Substance.isSolid ? spoonController : pipetController;
    }
    public PipetController GetDispenseTool()
    {
        ResolveToolReferences();
        if (activeToolController != null && activeToolController.heldVolumeMl > 0f) return activeToolController;
        PipetController preferred = isLastSelectedSolid ? spoonController : pipetController;
        PipetController other = isLastSelectedSolid ? pipetController : spoonController;
        if (preferred != null && preferred.heldVolumeMl > 0f) return preferred;
        if (other != null && other.heldVolumeMl > 0f) return other;
        return preferred != null ? preferred : other;
    }
    public float DefaultAmountFor(BottleController bottle, bool dispense)
    {
        PipetController tool = dispense ? GetDispenseTool() : GetToolForBottle(bottle);
        return tool != null ? Mathf.Max(0.001f, tool.defaultSuckAmount) : 1f;
    }
    private bool PointerOverUi(Vector2 position)
    {
        EventSystem es = EventSystem.current;
        if (es == null) return false;
        var pointer = new PointerEventData(es) { position = position };
        uiHits.Clear();
        es.RaycastAll(pointer, uiHits);
        foreach (RaycastResult hit in uiHits)
            if (hit.module is GraphicRaycaster) return true;
        return false;
    }
    private void OnSelectBottle(InputAction.CallbackContext context)
    {
        if (PauseMenu.BlocksGameplayInput) return;
        if (player != null && player.isOnTable && !player.isUsingSink && !player.onEquipment) SelectInfront();
    }
    private void OnGetBottle(InputAction.CallbackContext context)
    {
        if (PauseMenu.BlocksGameplayInput) return;
        if (player != null && player.isOnTable && bottleController != null) PickUp();
    }
    private bool ReadAmount(float fallback, out float amount)
    {
        string value = amountInputField != null ? amountInputField.text.Trim() : "";
        if (string.IsNullOrEmpty(value)) { amount = fallback; return true; }
        return float.TryParse(value, out amount) && amount > 0f && !float.IsNaN(amount) && !float.IsInfinity(amount);
    }

    // Legacy UnityEvent entry points are retained. The HUD uses the same typed transfer methods.
    public void OnSuckButtonClicked()
    {
        if (!ReadAmount(DefaultAmountFor(bottleController, false), out float amount))
        { Debug.LogWarning("Dữ liệu nhập vào không phải là số hợp lệ!", this); return; }
        if (TryExtract(bottleController, amount, out string message))
        { if (amountInputField != null) amountInputField.text = ""; }
        else Debug.LogWarning(message, this);
    }
    public void OnDispenseButtonClicked()
    {
        if (!ReadAmount(DefaultAmountFor(null, true), out float amount))
        { Debug.LogWarning("Dữ liệu nhập vào không phải là số hợp lệ!", this); return; }
        if (TryDispense(amount, out string message))
        { if (amountInputField != null) amountInputField.text = ""; }
        else Debug.LogWarning(message, this);
    }
    public bool TryExtract(BottleController bottle, float amount, out string message)
    {
        if (bottle == null || !bottle.isActiveAndEnabled)
        { message = "Chưa chọn chai để hút/múc!"; return false; }
        if (bottle.Substance == null)
        { message = "Chai chưa được gán Substance Data!"; return false; }
        if (bottle.gameObject.tag == "GasBottle" || bottle.Substance.isGas)
        { message = "Hãy chuyển bình khí đến bàn giữa để bơm khí."; return false; }
        PipetController tool = GetToolForBottle(bottle);
        if (tool == null)
        { message = bottle.Substance.isSolid ? "Không tìm thấy Spoon (PipetController)!" : "Không tìm thấy Pipet (PipetController)!"; return false; }
        bottleController = bottle;
        isLastSelectedSolid = bottle.Substance.isSolid;
        if (!tool.TrySuckFromBottle(bottle, amount, out float transferred, out message)) return false;
        activeToolController = tool;
        message = $"Đã hút/múc {transferred:0.##} ml {bottle.Substance.DisplayName}.";
        return true;
    }
    public bool TryDispense(float amount, out string message)
    {
        PipetController tool = GetDispenseTool();
        if (tool == null)
        { message = "Không tìm thấy PipetController/SpoonController!"; return false; }
        if (beakerController == null || !beakerController.isActiveAndEnabled)
            beakerController = FindAnyObjectByType<BeakerController>();
        if (beakerController == null)
        { message = "Đặt cốc pha chế lên bàn trước!"; return false; }
        if (!tool.TryDispenseToBeaker(beakerController, amount, out float transferred, out message)) return false;
        activeToolController = tool;
        message = $"Đã thêm {transferred:0.##} ml vào cốc bằng {(tool == spoonController ? "Spoon" : "Pipet")}.";
        return true;
    }

    // Shared selection route: pointer, HUD and keyboard all refer to the same bottle.
    public void Select(BottleController bottle)
    {
        bottleController = bottle;
        if (bottle == null) return;
        if (bottle.gameObject.tag == "GasBottle")
        { if (player != null) player.pipetPlace(); return; }
        if (bottle.Substance == null) return;
        isLastSelectedSolid = bottle.Substance.isSolid;
        if (player == null || !player.isOnDisplayRackSide) return;
        ResolveToolReferences();
        Vector3 p = bottle.transform.position;
        Vector3 toolPos = new Vector3(p.x - 0.02f, p.y + 0.3f, p.z - 0.02f);
        if (isLastSelectedSolid)
        {
            SetPipetPos(defaultPipetPos, defaultPipetRot);
            SetSpoonPos(toolPos, new Vector3(0f, -45f, -60f));
        }
        else
        {
            SetSpoonPos(defaultSpoonPos, defaultSpoonRot);
            SetPipetPos(toolPos, new Vector3(0f, -45f, 120f));
        }
    }
    private void SelectInfront()
    {
        cam = player != null && player.cam != null ? player.cam : Camera.main;
        if (cam == null) return;
        Vector2 position;
        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
            position = Touchscreen.current.primaryTouch.position.ReadValue();
        else if (Mouse.current != null) position = Mouse.current.position.ReadValue();
        else return;
        if (PointerOverUi(position)) return;
        if (Physics.Raycast(cam.ScreenPointToRay(position), out RaycastHit hit))
        {
            BottleController bottle = hit.collider.GetComponentInParent<BottleController>();
            if (bottle != null && (bottle.gameObject.tag == "Bottle" || bottle.gameObject.tag == "GasBottle"))
            { Select(bottle); return; }
        }
        ResetSelectBottle();
    }
    public void SetPipetPos(Vector3 pos, Vector3 rotation)
    {
        ResolveToolReferences();
        if (pipet == null) return;
        pipet.transform.SetPositionAndRotation(pos, Quaternion.Euler(rotation));
    }
    public void SetSpoonPos(Vector3 pos, Vector3 rotation)
    {
        ResolveToolReferences();
        if (spoon == null) return;
        spoon.transform.SetPositionAndRotation(pos, Quaternion.Euler(rotation));
    }
    public void ResetToolPosition(PipetController tool)
    {
        ResolveToolReferences();
        if (tool == spoonController) SetSpoonPos(defaultSpoonPos, defaultSpoonRot);
        else if (tool == pipetController) SetPipetPos(defaultPipetPos, defaultPipetRot);
    }
    private void ResetSelectBottle() { bottleController = null; }
    public void PickUp()
    {
        if (bottleController == null)
        { Debug.Log("Chưa chọn vật phẩm cần lấy!"); return; }
        BottleController selected = bottleController;
        PickupItem itemToPick = selected.GetComponent<PickupItem>();
        if (inventory == null) inventory = FindAnyObjectByType<InventoryManager>();
        if (itemToPick != null && inventory != null)
        {
            if (selected == pouringGasBottle) StopPour();
            inventory.AddItem(itemToPick);
            if (selected.gameObject.activeInHierarchy) return;
            if (selected == readyGasBottle) ReleaseGasStation();
            ResetSelectBottle();
            SetPipetPos(defaultPipetPos, defaultPipetRot);
            SetSpoonPos(defaultSpoonPos, defaultSpoonRot);
            return;
        }
        Debug.Log("Chưa chọn vật phẩm cần lấy!");
    }

    // Existing gas station behavior retained.
    public void ChangePosToTable() { TryChangePosToTable(bottleController); }
    public bool TryChangePosToTable(BottleController selected)
    {
        if (player == null || !player.isOnTable || !player.isOnDisplayRackSide || player.isUsingSink ||
            selected == null || !selected.isActiveAndEnabled || selected.gameObject.tag != "GasBottle") return false;
        if (click == null) click = FindAnyObjectByType<ClickChangePos>();
        if (gasStationOccupiedByUs && !IsGasAtStation(readyGasBottle)) ReleaseGasStation();
        if (click == null || click.hasMiniGas)
        { Debug.Log("Đã có MiniGas tại điểm ready, vui lòng lấy về trước khi chuyển bình!"); return false; }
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
        return bottle != null && bottle.isActiveAndEnabled && bottle.gameObject.tag == "GasBottle" &&
            Vector3.Distance(bottle.transform.position, gasTablePosition) <= Mathf.Max(0.01f, gasStationTolerance);
    }
    private void ReleaseGasStation()
    {
        StopPour();
        readyGasBottle = null;
        gasStationOccupiedByUs = false;
        if (click != null) { click.hasMiniGas = false; click.AirConduct_Normal(); }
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
        BottleController bottle = pouringGasBottle;
        pouringGasBottle = null;
        if (bottle != null) bottle.StopHoldPour();
    }
}
