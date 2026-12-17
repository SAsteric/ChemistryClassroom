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
    private bool PointerOverUi(Vector2 position)
    {
        if (EventSystem.current == null) return false;
        var pointer = new PointerEventData(EventSystem.current) { position = position };
        uiHits.Clear();
        EventSystem.current.RaycastAll(pointer, uiHits);
        foreach (var hit in uiHits)
            if (hit.module is GraphicRaycaster)
            {
                Button b = hit.gameObject.GetComponentInParent<Button>();
                if (b != null && b.isActiveAndEnabled && b.IsInteractable()) return true;
                InputField field = hit.gameObject.GetComponentInParent<InputField>();
                if (field != null && field.isActiveAndEnabled && field.IsInteractable()) return true;
            }
        return false;
    }
    private void OnTouch(InputAction.CallbackContext context)
    {
        if (!CanSelect() || cam == null) return;
        Vector2 position;
        var touch = Touchscreen.current;
        if (touch != null && touch.primaryTouch.press.isPressed)
            position = touch.primaryTouch.position.ReadValue();
        else if (Mouse.current != null)
            position = Mouse.current.position.ReadValue();
        else return;
        TrySelectAtScreenPoint(position);
    }
    // Same entry point for HUD taps and the project's existing Attack binding.
    public bool TrySelectAtScreenPoint(Vector2 position)
    {
        if (!CanSelect() || cam == null || PointerOverUi(position)) return false;
        if (!Physics.Raycast(cam.ScreenPointToRay(position), out var hit, 3f)) return false;
        if (hit.collider.CompareTag("HeatLamp"))
            return SelectHeatLamp(hit.collider.GetComponentInParent<HeatLamp>());
        if (hit.collider.CompareTag("ElectrolysisMachine"))
            return SelectElectrolysis(hit.collider.GetComponentInParent<ElectrolysisVisual>());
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
        BeakerController source = GetComponent<BeakerController>();
        if (source == null) source = FindNearby<BeakerController>();
        if (visual == null || source == null || !source.isActiveAndEnabled ||
            source.IsReactionRunning || visual.IsReactionRunning) return false;
        SelectedElectrolysis = visual;
        SelectedHeatLamp = null;
        SelectedEquipment = EquipmentView.Electrolysis;
        ActiveSelection = this;
        player.SwitchToEquipmentView(MatCamPos2, MatCamRot2);
        source.TransferAllToElectrolysis(visual);
        return true;
    }
    public void MoveBeakerTo(Vector3 pos) { transform.position = pos; }
}
