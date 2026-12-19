using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class BeakerPosOnTable : MonoBehaviour
{
    public enum EquipmentView { None, HeatLamp, Electrolysis }
    public static BeakerPosOnTable ActiveSelection { get; private set; }
    public EquipmentView SelectedEquipment { get; private set; }
    public ElectrolysisVisual SelectedElectrolysis { get; private set; }
    public HeatLamp SelectedHeatLamp { get; private set; }

    private PlayerController player;
    private Camera cam;
    private InputSystem_Actions input;
    private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
    [Header("Position setting")]
    public Vector3 MatCamPos1;
    public Vector3 MatCamRot1;
    public Vector3 MatCamPos2;
    public Vector3 MatCamRot2;
    public Vector3 HeatPos;
    public Vector3 MatPos1;
    public Vector3 MatPos2;
    [SerializeField, Min(0.1f)] private float equipmentClickDistance = 3f;

    private void Awake() { input = new InputSystem_Actions(); }
    private void Start() { ResolvePlayer(); }
    private void OnEnable()
    {
        input.Enable();
        input.Player.Attack.performed += OnTouch;
    }
    private void OnDisable()
    {
        input.Player.Attack.performed -= OnTouch;
        input.Disable();
        ClearSelection();
    }
    private void OnDestroy()
    {
        if (ActiveSelection == this) ActiveSelection = null;
        input?.Dispose();
    }
    private void ResolvePlayer()
    {
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        cam = player != null && player.cam != null ? player.cam : Camera.main;
    }
    private bool CanSelect()
    {
        ResolvePlayer();
        return player != null && player.isOnTable && player.onCam2 &&
               !player.onEquipment && !player.isUsingSink;
    }
    private void ClearSelection()
    {
        if (ActiveSelection == this) ActiveSelection = null;
        SelectedEquipment = EquipmentView.None;
        SelectedElectrolysis = null;
        SelectedHeatLamp = null;
    }
    private void Update()
    {
        if (PauseMenu.BlocksGameplayInput) return;
        if (ActiveSelection == this && (player == null || !player.onEquipment))
        {
            // PlayerController has already restored the beaker on exit.
            // Stop the old machine display as well as its reaction.
            ElectrolysisController controller = ElectrolysisController.ForVisual(SelectedElectrolysis);
            if (controller != null) controller.SetPower(false);
            ClearSelection();
        }
        // Pointer fallback for bindings that do not map Attack on every device.
        // A successful selection immediately sets onEquipment, so the action
        // callback and this polling route cannot select twice.
        if (!CanSelect()) return;
        Touchscreen touch = Touchscreen.current;
        if (touch != null && touch.primaryTouch.press.wasPressedThisFrame)
        {
            TrySelectAtScreenPoint(touch.primaryTouch.position.ReadValue());
            return;
        }
        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            TrySelectAtScreenPoint(mouse.position.ReadValue());
    }
    private bool PointerOverUi(Vector2 position)
    {
        if (EventSystem.current == null) return false;
        var pointer = new PointerEventData(EventSystem.current) { position = position };
        uiHits.Clear();
        EventSystem.current.RaycastAll(pointer, uiHits);
        foreach (var hit in uiHits)
        {
            if (!(hit.module is GraphicRaycaster)) continue;
            // Disabled controls also occupy UI space; do not click through them.
            Selectable selectable = hit.gameObject.GetComponentInParent<Selectable>();
            if (selectable != null && selectable.gameObject.activeInHierarchy) return true;
        }
        return false;
    }
    private void OnTouch(InputAction.CallbackContext context)
    {
        if (PauseMenu.BlocksGameplayInput) return;
        if (!CanSelect() || cam == null) return;
        // Only pointer actions have a meaningful screen position here.
        if (context.control != null && !(context.control.device is Pointer)) return;
        Touchscreen touch = Touchscreen.current;
        if (touch != null && touch.primaryTouch.press.isPressed)
            TrySelectAtScreenPoint(touch.primaryTouch.position.ReadValue());
        else if (Mouse.current != null)
            TrySelectAtScreenPoint(Mouse.current.position.ReadValue());
    }
    private static Transform TaggedAncestor(Transform start, string tag)
    {
        for (Transform t = start; t != null; t = t.parent)
            if (t.CompareTag(tag)) return t;
        return null;
    }
    // Same entry point for HUD taps and the project's existing Attack binding.
    public bool TrySelectAtScreenPoint(Vector2 position)
    {
        if (!CanSelect() || cam == null || PointerOverUi(position)) return false;
        // Machine mesh colliders in Map.unity are solid. Ignore table/area triggers.
        if (!Physics.Raycast(cam.ScreenPointToRay(position), out RaycastHit hit,
            equipmentClickDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
        Collider collider = hit.collider;
        if (collider == null) return false;

        ElectrolysisVisual visual = collider.GetComponentInParent<ElectrolysisVisual>();
        ElectrolysisController controller = collider.GetComponentInParent<ElectrolysisController>();
        Transform electricRoot = TaggedAncestor(collider.transform, "ElectrolysisMachine");
        if (visual != null || controller != null || electricRoot != null)
        {
            if (visual == null && controller != null) visual = controller.MachineVisual;
            if (visual == null && electricRoot != null)
            {
                // The clicked mesh and Electrolysis VFX may be sibling children.
                for (Transform t = electricRoot; t != null && t.CompareTag("ElectrolysisMachine"); t = t.parent)
                {
                    visual = t.GetComponentInChildren<ElectrolysisVisual>(true);
                    if (visual != null) break;
                }
            }
            if (visual == null)
            {
                Debug.LogWarning("[Equipment] Không tìm thấy ElectrolysisVisual của máy đã chọn.", collider);
                return false;
            }
            return SelectElectrolysis(visual);
        }

        HeatLamp lamp = collider.GetComponentInParent<HeatLamp>();
        Transform heatRoot = TaggedAncestor(collider.transform, "HeatLamp");
        if (lamp != null || heatRoot != null)
        {
            if (lamp == null && heatRoot != null) lamp = heatRoot.GetComponentInChildren<HeatLamp>(true);
            return SelectHeatLamp(lamp);
        }
        return false;
    }
    private T FindNearby<T>() where T : Component
    {
        T best = null;
        float distance = float.PositiveInfinity;
        foreach (T item in FindObjectsByType<T>())
        {
            if (item == null || item.gameObject.scene != gameObject.scene) continue;
            float d = (item.transform.position - transform.position).sqrMagnitude;
            if (d < distance) { distance = d; best = item; }
        }
        return best;
    }
    public bool SelectHeatLamp(HeatLamp lamp = null)
    {
        if (!CanSelect()) return false;
        if (lamp == null) lamp = FindNearby<HeatLamp>();
        if (lamp == null) return false;
        SelectedHeatLamp = lamp;
        SelectedElectrolysis = null;
        SelectedEquipment = EquipmentView.HeatLamp;
        ActiveSelection = this;
        player.SwitchToEquipmentView(MatCamPos1, MatCamRot1);
        MoveBeakerTo(HeatPos);
        return true;
    }
    public bool SelectElectrolysis(ElectrolysisVisual visual = null)
    {
        if (!CanSelect()) return false;
        if (visual == null) visual = FindNearby<ElectrolysisVisual>();
        if (visual == null || !visual.isActiveAndEnabled) return false;
        BeakerController source = GetComponent<BeakerController>();
        if (source == null) source = FindNearby<BeakerController>();
        // An empty beaker is not a reason to prevent inspection of a machine.
        bool hasFeed = source != null && source.Contents.Count > 0;
        if (hasFeed && (!source.isActiveAndEnabled || source.IsReactionRunning || visual.IsReactionRunning))
        {
            Debug.LogWarning("[Electrolysis] Hãy chờ phản ứng kết thúc trước khi chuyển dung dịch.", this);
            return false;
        }
        SelectedElectrolysis = visual;
        SelectedHeatLamp = null;
        SelectedEquipment = EquipmentView.Electrolysis;
        ActiveSelection = this;
        player.SwitchToEquipmentView(MatCamPos2, MatCamRot2);
        if (hasFeed)
        {
            source.TransferAllToElectrolysis(visual);
            ElectrolysisController controller = ElectrolysisController.ForVisual(visual);
            if (controller != null) controller.RefreshAfterFeed();
        }
        return true;
    }
    public void MoveBeakerTo(Vector3 pos) { transform.position = pos; }
}
