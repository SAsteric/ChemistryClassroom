using NUnit.Framework;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[System.Serializable] // Bắt buộc để hiện trên Inspector
public class PosOnTable
{
    public Vector3 PlaceItem;
    public bool isHoldItem;
}
public class PlaceBottleOn : MonoBehaviour
{
    [Header("Vi tri dat Bottle")]
    public PosOnTable[] ListPos = new PosOnTable[8];

    [Header("Cấu hình kiểm tra")]
    public LayerMask bottleLayer;
    public float checkRadius = 0.08f;

    [Header("References")]
    private InventoryManager inventory;
    private InputSystem_Actions input;
    private Camera cam;
    private PlayerController player;
    private void Awake()
    {
        player = FindAnyObjectByType<PlayerController>();
        inventory = FindAnyObjectByType<InventoryManager>();
        input = new InputSystem_Actions();
        cam = Camera.main;
    }
    private void OnEnable()
    {
        input.Enable();
        input.Player.Interact.performed += OnPlaceBottle; 
    }

    private void OnDisable()
    {
        input.Player.Interact.performed -= OnPlaceBottle;
        input.Disable();
    }
    private void OnPlaceBottle(InputAction.CallbackContext context)
    {
        if (PauseMenu.BlocksGameplayInput) return;
        if (player.isOnTable && player.isOnDisplayRackSide)
        {
            ResetSlot(); // Cập nhật lại trạng thái các ô trống trước khi đặt
            PlaceBottle();
        }
    }
    /// <summary>
    /// Nhấn nút để đặt bottle lên place rack nếu vật phẩm đang cầm có tag Bottle hoặc GasBottle
    /// </summary>
    public void PlaceBottle()
    {
        if (inventory == null || inventory.currentEquippedIndex == -1) return;

        GameObject equippedObj = inventory.GetEquippedGameObject();
        if (equippedObj == null || (!equippedObj.CompareTag("Bottle") && !equippedObj.CompareTag("GasBottle")))
        {
            Debug.Log("Chỉ có thể đặt vật phẩm có tag Bottle hoặc GasBottle lên display rack!");
            return;
        }

        for (int i = 0; i < ListPos.Length; i++)
        {
            if (!ListPos[i].isHoldItem)
            {
                inventory.DropCurrentItem(ListPos[i].PlaceItem);
                ListPos[i].isHoldItem = true;
                Debug.Log("Đã đặt bottle lên display rack");
                break;
            }
        }
    }
    private bool HasAllowedBottleTag(GameObject target)
    {
        if (target == null) return false;
        return target.CompareTag("Bottle") || target.CompareTag("GasBottle");
    }
    /// <summary>
    /// Kiểm tra toàn bộ 8 vị trí, nếu vị trí nào không còn chai thì mở khóa (isHoldItem = false)
    /// </summary>
    public void ResetSlot()
    {
        for (int i = 0; i < ListPos.Length; i++)
        {
            if (ListPos[i].isHoldItem)
            {
                // Kiểm tra xem tại tọa độ PlaceItem có Collider nào thuộc bottleLayer không
                bool hasBottle = Physics.CheckSphere(ListPos[i].PlaceItem, checkRadius, bottleLayer);

                if (!hasBottle)
                {
                    ListPos[i].isHoldItem = false;
                }
            }
        }
    }
}
