using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;

public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    [SerializeField] private UnityEvent onHoldStart;
    [SerializeField] private UnityEvent onHoldEnd;

    private bool isHolding = false;

    public void OnPointerDown(PointerEventData eventData)
    {
        if (isHolding) return;
        isHolding = true;
        onHoldStart?.Invoke();
        Debug.Log("Đang giữ: " + isHolding);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!isHolding) return;
        isHolding = false;
        onHoldEnd?.Invoke();
        Debug.Log("Đang giữ: " + isHolding);
    }

    private void OnDisable()
    {
        // Tránh kẹt trạng thái giữ nút nếu UI bị ẩn giữa chừng
        if (isHolding)
        {
            isHolding = false;
            onHoldEnd?.Invoke();
        }
    }
}