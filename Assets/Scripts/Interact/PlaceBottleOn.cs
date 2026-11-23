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
        if(player.isOnTable)
            PlaceBottle();
    }
    /// <summary>
    /// Nhan nut de dat bottle len place rack
    /// </summary>
    public void PlaceBottle()
    {
        // Nếu không tìm thấy inventory hoặc trên tay không cầm đồ thì thoát
        if (inventory == null || inventory.currentEquippedIndex == -1) return;

        for (int i = 0; i < ListPos.Length; i++)
        {
            if (!ListPos[i].isHoldItem)
            {
                inventory.DropCurrentItem(ListPos[i].PlaceItem);
                ListPos[i].isHoldItem = true;
                Debug.Log("Da dat bottle len display rack");
                break;
            }
        }
        
    }
    public void GetCurrentBottle()
    {
        if (cam == null)
            return;

        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
        RaycastHit hit;

        // Nếu tia ngắm trúng một vật gì đó
        if (Physics.Raycast(ray, out hit))
        {
            // Kiểm tra xem vật đó có gắn script PickupItem không
            PickupItem itemToPick = hit.collider.GetComponent<PickupItem>();

            if (itemToPick != null)
            {
                inventory.AddItem(itemToPick);
            }
        }
    }
}
