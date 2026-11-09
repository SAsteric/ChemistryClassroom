using UnityEngine;
using UnityEngine.UI;
using TMPro;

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
    private int currentEquippedIndex = -1; // Lưu vị trí ô đang cầm


    void Start()
    {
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

    void Update()
    {
        // 1. Bấm số 1, 2, 3 để cầm vật phẩm ra tay
        if (Input.GetKeyDown(KeyCode.Alpha1)) EquipItem(0);
        if (Input.GetKeyDown(KeyCode.Alpha2)) EquipItem(1);
        if (Input.GetKeyDown(KeyCode.Alpha3)) EquipItem(2);

        // 2. Bấm phím Q (hoặc chuột phải) để đặt vật phẩm xuống trước mặt
        if (Input.GetKeyDown(KeyCode.Q) && currentEquippedItem != null)
        {
            DropCurrentItem();
        }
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
        if (inventory[slotIndex] == null) 
        {
            playerHand.gameObject.SetActive(false);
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

        playerHand.gameObject.SetActive(true);
        currentEquippedItem = inventory[slotIndex];
        currentEquippedIndex = slotIndex;

        currentEquippedItem.transform.SetParent(playerHand);
        currentEquippedItem.transform.localPosition = currentEquippedItem.holdPosition;
        currentEquippedItem.transform.localEulerAngles = currentEquippedItem.holdRotation;
        currentEquippedItem.gameObject.SetActive(true);

        // --- CẬP NHẬT: Tắt Collider và Tắt Vật lý (Trọng lực) khi cầm trên tay ---
        Collider itemCollider = currentEquippedItem.GetComponent<Collider>();
        if (itemCollider != null) itemCollider.enabled = false;

        Rigidbody itemRb = currentEquippedItem.GetComponent<Rigidbody>();
        if (itemRb != null) itemRb.isKinematic = true; // isKinematic = true nghĩa là vô hiệu hóa lực kéo vật lý

        if (itemNameText != null) itemNameText.text = currentEquippedItem.itemName;
    }

    // Hàm cất đồ khi bấm lại phím số
    void UnequipCurrent()
    {
        if (currentEquippedItem != null)
        {
            playerHand.gameObject.SetActive(false);
            currentEquippedItem.gameObject.SetActive(false);
            currentEquippedItem.transform.SetParent(this.transform);
            currentEquippedItem = null;
            currentEquippedIndex = -1;
            if (itemNameText != null) itemNameText.text = "";
        }
    }

    public void DropCurrentItem()
    {
        if (currentEquippedItem == null) return;

        playerHand.gameObject.SetActive(false);

        currentEquippedItem.transform.SetParent(null);

        // Vị trí rớt sẽ lùi ra trước mặt một chút (như ném nhẹ ra mặt bàn)
        Vector3 dropPosition = mainCam.transform.position + mainCam.transform.forward * dropForwardDistance;
        currentEquippedItem.transform.position = dropPosition;
        currentEquippedItem.transform.rotation = Quaternion.identity;

        // --- CẬP NHẬT: Bật lại Collider và Bật Vật lý để nó rơi xuống ---
        Collider itemCollider = currentEquippedItem.GetComponent<Collider>();
        if (itemCollider != null) itemCollider.enabled = true;

        Rigidbody itemRb = currentEquippedItem.GetComponent<Rigidbody>();
        if (itemRb != null) itemRb.isKinematic = false; // Bật lại vật lý để rớt xuống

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

        Debug.Log("Đã thả vật phẩm xuống!");
    }
}