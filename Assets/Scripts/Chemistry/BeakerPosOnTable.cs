using Newtonsoft.Json.Bson;
using System.Collections;
using System.Threading;
using UnityEngine;
using UnityEngine.InputSystem;

public class BeakerPosOnTable : MonoBehaviour
{
    private PlayerController player;
    private Camera cam;
    private InputSystem_Actions input;
    private Coroutine moveRoutine;
    [Header("Position setting")]
    public Vector3 MatCamPos1;// vi tri cua beaker tren heatlamp
    public Vector3 MatCamRot1;// vi tri cua beaker tren heatlamp
    public Vector3 MatCamPos2;// vi tri cua beaker tren electrolysisMachine
    public Vector3 MatCamRot2;// vi tri cua beaker tren electrolysisMachine
    public Vector3 HeatPos;// vi tri cua beaker tren heatlamp
    public Vector3 MatPos1;// vi tri cua beaker tren mat
    public Vector3 MatPos2;// vi tri cua beaker tren mat
    private void Awake()
    {
        input = new InputSystem_Actions();
    }
    void Start()
    {
        player = FindAnyObjectByType<PlayerController>();
        cam = Camera.main;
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
    // Update is called once per frame
    void Update()
    {
        
    }
    private void OnTouch(InputAction.CallbackContext context)
    {
        if(player.isOnTable)
            IsTouchOn();
    }
    private void IsTouchOn()
    {
        if (cam == null)
            cam = Camera.main;

        if (cam == null || player == null || !player.isOnTable) { 
        Debug.Log("Thieu");
        return; }

        Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
        if (Physics.Raycast(ray, out RaycastHit hit, 3f))
        {
            if (hit.collider.CompareTag("HeatLamp"))
            {
                // SwitchToEquipmentView (not StartMoveCamera) so the camera
                // state flags update: the LEFT arrow then returns to cam2.
                player.SwitchToEquipmentView(MatCamPos1, MatCamRot1);
                MoveBeakerTo(HeatPos);
            }
            else if (hit.collider.CompareTag("ElectrolysisMachine"))
            {
                player.SwitchToEquipmentView(MatCamPos2, MatCamRot2);
                ElectrolysisVisual visual = FindAnyObjectByType<ElectrolysisVisual>();
                BeakerController beaker = FindAnyObjectByType<BeakerController>();
                beaker.TransferAllToElectrolysis(visual);
            }
        }
    }
    public void MoveBeakerTo(Vector3 pos)
    {
        this.gameObject.transform.position = pos;
    }
}
