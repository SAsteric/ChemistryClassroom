using UnityEngine;

public class PlayerInteract : MonoBehaviour
{
    public float interactRange = 3f; // Khoảng cách với tới
    public InventoryManager inventoryManager; // Kéo object InventorySystem vào đây

    private Camera cam;

    void Start()
    {
        cam = GetComponent<Camera>();
    }

    void Update()
    {
        // Bấm chuột trái để nhặt đồ
        if (Input.GetMouseButtonDown(0))
        {
            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
            RaycastHit hit;

            // Nếu tia ngắm trúng một vật gì đó
            if (Physics.Raycast(ray, out hit, interactRange))
            {
                // Kiểm tra xem vật đó có gắn script PickupItem không
                PickupItem itemToPick = hit.collider.GetComponent<PickupItem>();

                if (itemToPick != null)
                {
                    inventoryManager.AddItem(itemToPick);
                }
            }
        }
    }
}