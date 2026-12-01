using TMPro;
using Unity.VisualScripting;
using UnityEngine;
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

    [Header("Định lượng dung dịch và nút")]

    [SerializeField] private InputField amountInputField;

    [SerializeField] private GameObject pipet;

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
    }
    private void OnEnable()
    {
        input.Enable();
        input.Player.Attack.performed += OnSelectBottle;
        input.Player.Take.performed += OnGetBottle;
    }
    private void OnDisable()
    {
        input.Player.Attack.performed += OnSelectBottle;
        input.Player.Take.performed -= OnGetBottle;
        input.Disable();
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
        string inputText = amountInputField != null ? amountInputField.text.Trim() : "";

        // Nếu người chơi để trống ô nhập -> dùng giá trị mặc định
        if (string.IsNullOrEmpty(inputText))
        {
            ExecuteSuckFromBottle(bottleController, pipetController.defaultSuckAmount);
        }
        if (inputText != null)
        {
            float.TryParse(inputText, out float amount);
            if (amount > 0)
            {
                ExecuteSuckFromBottle(bottleController, amount);
            }
        }
        else
        {
            Debug.LogError("Dữ liệu nhập vào không phải là số hợp lệ!");
        }
    }
    public void OnDispenseButtonClicked()
    {
        string inputText = amountInputField.text.Trim();
        if (float.TryParse(inputText, out float amount))
        {
            if (amount > 0)
            {
                if (amountInputField != null)
                    ExecuteDispenseToBeaker(beakerController, amount);
            }
            else if (amount == 0)
            {
                if (amountInputField != null)
                    ExecuteDispenseToBeaker(beakerController, pipetController.defaultSuckAmount);
            }
        }
        else
        {
            Debug.LogError("Dữ liệu nhập vào không phải là số hợp lệ!");
        }
    }

    /// <summary>
    /// Hàm điều phối rút dung dịch từ Bottle truyền sang Pipet
    /// </summary>
    private void ExecuteSuckFromBottle(BottleController bottle, float amount)
    {
        pipetController.SuckFromBottle(bottle, amount);

        Debug.Log($"Đã hút {amount}ml từ bình vào ống bơm.");
        if (amountInputField != null)
            amountInputField.text = "";
    }
    /// <summary>
    /// Hàm điều phối bơm dung dịch từ Pipet truyền sang Beaker
    /// </summary>
    private void ExecuteDispenseToBeaker(BeakerController beakerController, float amount)
    {
        pipetController.DispenseToBeaker(beakerController, amount);

        Debug.Log($"Đã bơm {amount}ml từ ống bơm vào bình pha chế.");

        amountInputField.text = "";
    }
    /// <summary>
    /// Chọn bottle theo hướng chuột
    /// </summary>
    private void SelectInfront()
    {
        if (Mouse.current == null) return;

        Vector2 mousePosition = Mouse.current.position.ReadValue();
        Ray ray = cam.ScreenPointToRay(mousePosition);
        RaycastHit hit;

        if (Physics.Raycast(ray, out hit))
        {
            BottleController bottle = hit.collider.GetComponentInParent<BottleController>();

            if (bottle != null)
            {
                bottleController = bottle;
                Debug.Log($"Đã chọn bottle {bottle.name}");
                Vector3 bottlePos = bottle.transform.position;
                Vector3 pipetPos = new Vector3(bottlePos.x - 0.02f,bottlePos.y + 0.3f,bottlePos.z - 0.02f);
                Vector3 pipetRotation = new Vector3(0f, -45f, 120f);
                if(player.isOnDisplayRackSide)
                    SetPipetPos(pipetPos, pipetRotation);
            }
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
        PickupItem itemToPick = bottleController.GetComponent<PickupItem>();
        if (itemToPick != null) 
        { 
            inventory.AddItem(itemToPick);
            ResetSelectBottle();
            return;
        }
        Debug.Log("Chưa chọn vật phẩm cần lấy!");
    }
}
