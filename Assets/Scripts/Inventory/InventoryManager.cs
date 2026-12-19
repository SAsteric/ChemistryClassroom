using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.InputSystem;

public class InventoryManager : MonoBehaviour
{
    [Header("Giao diện UI")]
    public Image[] slotIcons; // Kéo 3 cái ảnh Icon của 3 ô vào đây
    public TextMeshProUGUI itemNameText; // Kéo Text tên vật phẩm trên cùng vào

    [Header("Cánh Tay & Thả Đồ")]
    public Transform playerHand; // Kéo GameObject "CanhTay" vào đây
    public Camera mainCam;       // Kéo Main Camera vào đây
    public float dropForwardDistance = 2f; // Khoảng cách đặt vật phẩm trước mặt

    private PickupItem[] inventory = new PickupItem[3]; // Chứa 3 vật phẩm
    private PickupItem currentEquippedItem = null;
    public int currentEquippedIndex = -1; // Lưu vị trí ô đang cầm

    [Header("References")]
    private PlayerController player;
    private InputSystem_Actions input;

    private void Awake()
    {
        input = new InputSystem_Actions();
    }
    void Start()
    {
        player = FindAnyObjectByType<PlayerController>();
        if(playerHand == null)
        {
            GameObject temp = GameObject.Find("CanhTay");
            playerHand = temp.transform;
            playerHand.gameObject.SetActive(false);
        }
        if (itemNameText != null) itemNameText.text = "";
        foreach (var icon in slotIcons)
        {
            if (icon != null) icon.color = new Color(1, 1, 1, 0);
        }
        if(mainCam == null)
        {
            mainCam = Camera.main;
        }
    }
    private void OnEnable()
    {
        input.Enable();
        input.Player.Drop.performed += OnDropItem;
        input.Player.Slot1.performed += OnEquipItem1;
        input.Player.Slot2.performed += OnEquipItem2;
        input.Player.Slot3.performed += OnEquipItem3;
    }
    private void OnDisable()
    {
        input.Player.Drop.performed -= OnDropItem;
        input.Player.Slot1.performed -= OnEquipItem1;
        input.Player.Slot2.performed -= OnEquipItem2;
        input.Player.Slot3.performed -= OnEquipItem3;
        input.Disable();
    }

    private void OnDropItem(InputAction.CallbackContext context) 
    {
        if (PauseMenu.BlocksGameplayInput) return;
        DropCurrentItem();
    }
    private void OnEquipItem1(InputAction.CallbackContext context)
    {
        if (PauseMenu.BlocksGameplayInput) return;
        EquipItem(0);
    }
    private void OnEquipItem2(InputAction.CallbackContext context)
    {
        if (PauseMenu.BlocksGameplayInput) return;
        EquipItem(1);
    }
    private void OnEquipItem3(InputAction.CallbackContext context)
    {
        if (PauseMenu.BlocksGameplayInput) return;
        EquipItem(2);
    }
    public GameObject GetEquippedGameObject()
    {
        return currentEquippedItem != null ? currentEquippedItem.gameObject : null;
    }
    public void AddItem(PickupItem item)
    {
        for (int i = 0; i < inventory.Length; i++)
        {
            if (inventory[i] == null) // Nếu ô trống
            {
                inventory[i] = item;

                // Hiện Icon trên màn hình
                if (slotIcons[i] != null)
                {
                    slotIcons[i].sprite = item.itemIcon;
                    slotIcons[i].color = Color.white;
                }

                // Ẩn vật phẩm trên bàn đi và đưa vào quản lý
                item.gameObject.SetActive(false);
                item.transform.SetParent(this.transform);

                return;
            }
        }
        Debug.Log("Túi đồ đã đầy 3 ô!");
    }

    public void EquipItem(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= inventory.Length) return;
        if (inventory[slotIndex] == null)
        {
            // Ô trống phải cất vật phẩm đang cầm, không chỉ ẩn cánh tay.
            UnequipCurrent();
            Debug.Log("Hiện không có item nào ở ô vật phẩm này!");
            return;
        }

        if (currentEquippedItem == inventory[slotIndex])
        {
            UnequipCurrent();
            return;
        }

        if (currentEquippedItem != null)
        {
            currentEquippedItem.gameObject.SetActive(false);
            currentEquippedItem.transform.SetParent(this.transform);
        }
        if (!player.isOnTable)
        {
            playerHand.gameObject.SetActive(true);
        }
        currentEquippedItem = inventory[slotIndex];
        currentEquippedIndex = slotIndex;

        currentEquippedItem.transform.SetParent(playerHand);
        currentEquippedItem.transform.localScale = currentEquippedItem.originalScale;
        currentEquippedItem.transform.localPosition = currentEquippedItem.holdPosition;
        currentEquippedItem.transform.localEulerAngles = currentEquippedItem.holdRotation;
        currentEquippedItem.gameObject.SetActive(true);

        // --- CẬP NHẬT: Tắt Collider và Tắt Vật lý (Trọng lực) khi cầm trên tay ---
        Collider itemCollider = currentEquippedItem.GetComponent<Collider>();
        if (itemCollider != null) itemCollider.enabled = false;

        Rigidbody itemRb = currentEquippedItem.GetComponent<Rigidbody>();
        if(itemRb == null)
            itemRb = currentEquippedItem.GetComponentInChildren<Rigidbody>();
        if (itemRb != null) itemRb.isKinematic = true; // isKinematic = true nghĩa là vô hiệu hóa lực kéo vật lý

        if (itemNameText != null) itemNameText.text = currentEquippedItem.itemName;

        Debug.Log("Đã cầm vật phẩm trên tay");
    }

    // Cất đồ khi bấm lại phím số hoặc chọn ô trống.
    public void UnequipCurrent()
    {
        if (playerHand != null) playerHand.gameObject.SetActive(false);
        if (currentEquippedItem != null)
        {
            currentEquippedItem.gameObject.SetActive(false);
            currentEquippedItem.transform.SetParent(this.transform);
        }
        // Luôn xóa trạng thái chọn, kể cả khi vật phẩm đã mất tham chiếu.
        currentEquippedItem = null;
        currentEquippedIndex = -1;
        if (itemNameText != null) itemNameText.text = "";
    }

    public void DropCurrentItem()
    {
        if (currentEquippedItem == null) return;
        Vector3 dropPosition = mainCam.transform.position + mainCam.transform.forward * dropForwardDistance;
        DropCurrentItem(dropPosition);
    }

    public void DropCurrentItem(Vector3 placePos)
    {
        if (currentEquippedItem == null) return;

        BottleController bottle = currentEquippedItem.GetComponent<BottleController>();

        playerHand.gameObject.SetActive(false);
        currentEquippedItem.transform.SetParent(null);
        currentEquippedItem.transform.localScale = currentEquippedItem.originalScale;
        currentEquippedItem.transform.position = placePos;
        currentEquippedItem.transform.rotation = Quaternion.identity;

        Collider itemCollider = currentEquippedItem.GetComponent<Collider>();
        if (itemCollider != null) itemCollider.enabled = true;

        Rigidbody itemRb = currentEquippedItem.GetComponent<Rigidbody>();
        if (itemRb != null) itemRb.isKinematic = false;

        currentEquippedItem.gameObject.SetActive(true);

        inventory[currentEquippedIndex] = null;
        if (slotIcons[currentEquippedIndex] != null)
        {
            slotIcons[currentEquippedIndex].sprite = null;
            var tempColor = slotIcons[currentEquippedIndex].color;
            tempColor.a = 0f;
            slotIcons[currentEquippedIndex].color = tempColor;
        }

        currentEquippedItem = null;
        currentEquippedIndex = -1;
        if (itemNameText != null) itemNameText.text = "";

        if (bottle != null)
        {
            Debug.Log("Đã cập nhật màu cho bình sau khi đặt xuống");
            bottle.UpdateVisuals();
        }

        Debug.Log("Đã thả vật phẩm xuống!");
    }
}
