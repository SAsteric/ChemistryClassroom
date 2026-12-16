using Newtonsoft.Json.Bson;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class BeakerPosOnTable : MonoBehaviour
{
    private PlayerController player;
    private Camera cam;
    private InputSystem_Actions input;
    private Coroutine moveRoutine;
    private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
    [Header("Position setting")]
    public Vector3 MatCamPos1;
    public Vector3 MatCamRot1;
    public Vector3 MatCamPos2;
    public Vector3 MatCamRot2;
    public Vector3 HeatPos;
    public Vector3 MatPos1;
    public Vector3 MatPos2;
    private void Awake()
    {
        input = new InputSystem_Actions();
    }
    void Start()
    {
        player = FindAnyObjectByType<PlayerController>();
        cam = player != null && player.cam != null ? player.cam : Camera.main;
    }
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
    // Raycast UI tại chính vị trí nhấn: không dựa vào cache của EventSystem
    // từ frame trước trong callback Input System. Nút X không được đồng
    // thời mở máy ở phía sau nút.
    private bool PointerOverUi(Vector2 screenPosition)
    {
        EventSystem es = EventSystem.current;
        if (es == null) return false;
        PointerEventData pointer = new PointerEventData(es) { position = screenPosition };
        uiHits.Clear();
        es.RaycastAll(pointer, uiHits);
        foreach (RaycastResult hit in uiHits)
            if (hit.module is GraphicRaycaster) return true;
        return false;
    }
    private void OnTouch(InputAction.CallbackContext context)
    {
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (player != null && player.isOnTable && !player.onEquipment && !player.isUsingSink)
            IsTouchOn();
    }
    private void IsTouchOn()
    {
        cam = player != null && player.cam != null ? player.cam : Camera.main;
        if (cam == null || player == null || !player.isOnTable || player.onEquipment || Mouse.current == null)
            return;
        Vector2 screenPosition = Mouse.current.position.ReadValue();
        if (PointerOverUi(screenPosition)) return;

        Ray ray = cam.ScreenPointToRay(screenPosition);
        if (Physics.Raycast(ray, out RaycastHit hit, 3f))
        {
            if (hit.collider.CompareTag("HeatLamp"))
            {
                player.SwitchToEquipmentView(MatCamPos1, MatCamRot1);
                MoveBeakerTo(HeatPos);
            }
            else if (hit.collider.CompareTag("ElectrolysisMachine"))
            {
                ElectrolysisVisual visual = FindAnyObjectByType<ElectrolysisVisual>();
                BeakerController beaker = GetComponent<BeakerController>();
                if (beaker == null) beaker = FindAnyObjectByType<BeakerController>();
                if (visual == null || beaker == null) return;
                player.SwitchToEquipmentView(MatCamPos2, MatCamRot2);
                beaker.TransferAllToElectrolysis(visual);
            }
        }
    }
    public void MoveBeakerTo(Vector3 pos)
    {
        this.gameObject.transform.position = pos;
    }
}
