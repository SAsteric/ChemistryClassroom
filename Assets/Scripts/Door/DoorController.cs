using System.Collections;
using UnityEngine;

public class DoorController : MonoBehaviour
{
    [Header("Cấu hình xoay cửa")]
    [SerializeField] private float openAngle = 90f;   // Góc mở cửa (thay đổi thành -90 nếu xoay ngược chiều)
    [SerializeField] private float openSpeed = 2f;    // Tốc độ mở cửa

    [Header("Trạng thái")]
    [SerializeField] private bool openOnTouch = true; // Cho phép mở khi chạm

    private bool isOpen = false;
    private bool isAnimating = false;
    private Quaternion closedRotation;
    private Quaternion openRotation;

    private void Start()
    {
        // Lưu lại góc ban đầu làm góc đóng
        closedRotation = transform.localRotation;
        // Tính toán góc mở bằng cách xoay quanh trục Y
        openRotation = closedRotation * Quaternion.Euler(0, openAngle, 0);
    }

    private void OnTriggerEnter(Collider other)
    {
        // Kiểm tra nếu vật thể chạm vào có Tag là Player
        if (openOnTouch && other.CompareTag("Player") && !isOpen && !isAnimating)
        {
            StartCoroutine(AnimateDoor(openRotation));
            isOpen = true;
        }
    }

    private IEnumerator AnimateDoor(Quaternion targetRotation)
    {
        isAnimating = true;
        Quaternion startRotation = transform.localRotation;
        float time = 0;

        while (time < 1)
        {
            transform.localRotation = Quaternion.Slerp(startRotation, targetRotation, time);
            time += Time.deltaTime * openSpeed;
            yield return null;
        }

        transform.localRotation = targetRotation;
        isAnimating = false;
    }

    // Hàm gọi công khai nếu muốn mở/đóng bằng nút nhấn hoặc raycast
    public void ToggleDoor()
    {
        if (isAnimating) return;

        if (isOpen)
        {
            StartCoroutine(AnimateDoor(closedRotation));
            isOpen = false;
        }
        else
        {
            StartCoroutine(AnimateDoor(openRotation));
            isOpen = true;
        }
    }
}