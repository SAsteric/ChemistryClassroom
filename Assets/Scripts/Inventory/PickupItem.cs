using UnityEngine;

public class PickupItem : MonoBehaviour
{
    [Header("Thông tin vật phẩm")]
    public string itemName; // Tên hiện trên màn hình (vd: Cốc thủy tinh 250ml)
    public Sprite itemIcon; // Ảnh icon 2D trong Inventory

    [Header("Vị trí cầm trên tay (Offset)")]
    // Vì mỗi vật (cốc, bình, ống bơm) có hình dáng khác nhau, 
    // ta cần chỉnh góc độ/vị trí lệch một chút khi nằm trên tay để không bị che mắt
    // Trong PickupItem.cs
    [HideInInspector] public Vector3 originalScale;
    public Vector3 holdPosition = new Vector3(0, 0, 0);
    public Vector3 holdRotation = new Vector3(0, 0, 0);
    private void Awake()
    {
        originalScale = transform.localScale;
    }
}