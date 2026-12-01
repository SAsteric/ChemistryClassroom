using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Dịch chuyển PF_Beaker_Liquid_Demo sang bàn đèn cồn (Spirit_Lamp_Stand + Heat Lamp).
///
/// Chỉ kích hoạt khi camera ĐANG NHÌN về phía bàn đó, gồm 2 trường hợp:
///  1. Camera người chơi được xoay hết sang phải, hướng thẳng tới bàn, HOẶC
///  2. Camera đang được "đặt vào bàn" (chế độ camera bàn / isOnTable).
///
/// Cách kiểm tra: đo góc giữa hướng nhìn của camera và vector từ camera tới
/// điểm giữa bàn (tableFocusPoint). Nếu góc nhỏ hơn ngưỡng (và giữ đủ lâu)
/// thì beaker được chuyển tới transportTarget (điểm đặt trên giá đỡ đèn cồn).
/// Hoạt động với mọi loại camera (camera thường, Cinemachine, camera bàn)
/// vì chỉ đọc hướng nhìn của Camera.main.
/// </summary>
public class BeakerTableTransporter : MonoBehaviour
{
    [Header("Đối tượng cần di chuyển")]
    [Tooltip("Kéo PF_Beaker_Liquid_Demo vào đây. Bỏ trống = tự tìm BeakerController trong scene")]
    [SerializeField] private Transform beaker;

    [Header("Bàn đèn cồn (Spirit_Lamp_Stand + Heat Lamp)")]
    [Tooltip("Empty Object đặt tại điểm beaker sẽ đứng trên giá đỡ đèn cồn (nhấc lên khỏi mặt giá 1 chút)")]
    [SerializeField] private Transform transportTarget;

    [Tooltip("Empty Object đặt giữa bàn đèn cồn - đại diện cho 'bàn mà camera phải nhìn vào'")]
    [SerializeField] private Transform tableFocusPoint;

    [Header("Camera kiểm tra hướng nhìn")]
    [Tooltip("Camera dùng để đo hướng nhìn. Bỏ trống = Camera.main (tự đúng với cả Cinemachine)")]
    [SerializeField] private Camera viewCamera;

    [Header("Điều kiện kích hoạt")]
    [Tooltip("Góc lệch tối đa giữa hướng camera và hướng tới bàn (độ). 20-30 là hợp lý")]
    [SerializeField] private float viewAngleThreshold = 25f;

    [Tooltip("Khoảng cách tối đa từ camera tới bàn (m). 0 = không giới hạn")]
    [SerializeField] private float maxDistance = 0f;

    [Tooltip("Phải giữ hướng nhìn liên tục bao nhiêu giây mới kích hoạt - tránh quét camera lỡ tay")]
    [SerializeField] private float holdTime = 0.3f;

    [Tooltip("Bật = beaker quay về chỗ cũ khi camera nhìn đi chỗ khác")]
    [SerializeField] private bool returnWhenLookAway = false;

    [Tooltip("Bật = không tự chuyển khi beaker đang được cầm trên tay / nằm trong túi đồ")]
    [SerializeField] private bool skipWhenHeld = true;

    [Header("Hiệu ứng di chuyển (tùy chọn)")]
    [Tooltip("Thời gian bay tới bàn (giây). 0 = dịch chuyển tức thời")]
    [SerializeField] private float moveDuration = 0f;

    [Tooltip("Độ cao vồng lên khi bay (m) - chỉ dùng khi moveDuration > 0")]
    [SerializeField] private float arcHeight = 0.3f;

    [Header("Sự kiện (tùy chọn)")]
    [Tooltip("Gọi sau khi beaker tới bàn - có thể gắn HeatLamp.TurnLight, âm thanh, VFX...")]
    public UnityEvent onTransported;
    [Tooltip("Gọi sau khi beaker quay về chỗ cũ")]
    public UnityEvent onReturned;

    // ----- Nội bộ -----
    private Transform originalParent;
    private Vector3 originalPosition;
    private Quaternion originalRotation;
    private bool homeCaptured = false;
    private float lookTimer = 0f;
    private bool isMoving = false;
    private InventoryManager inventory;

    /// <summary>True nếu beaker đang nằm tại điểm đặt trên bàn đèn cồn.</summary>
    public bool IsAtTargetPoint => IsAtTarget();

    private void Start()
    {
        // Tự tìm beaker nếu chưa gán (cùng kiểu code với ConditionController / StirStick)
        if (beaker == null)
        {
            BeakerController bc = FindAnyObjectByType<BeakerController>();
            if (bc != null) beaker = bc.transform;
        }

        // Nếu chưa có điểm nhìn riêng thì lấy luôn điểm đặt làm điểm nhìn
        if (tableFocusPoint == null) tableFocusPoint = transportTarget;


        CaptureHome();
    }

    private void Update()
    {
        if (beaker == null || transportTarget == null || tableFocusPoint == null || isMoving) return;

        Camera cam = viewCamera != null ? viewCamera : Camera.main;
        if (cam == null) return;

        Vector3 toTable = tableFocusPoint.position - cam.transform.position;

        // Camera đứng ngay tại điểm giữa bàn (camera bàn) => coi như đang nhìn
        bool looking;
        if (toTable.sqrMagnitude < 0.0001f)
        {
            looking = true;
        }
        else
        {
            bool withinDistance = maxDistance <= 0f || toTable.sqrMagnitude <= maxDistance * maxDistance;
            bool facingTable = Vector3.Angle(cam.transform.forward, toTable) <= viewAngleThreshold;
            looking = facingTable && withinDistance;
        }

        if (looking)
        {
            // Đang cầm beaker trên tay / trong túi => không tự chuyển
            if (skipWhenHeld && IsHeld())
            {
                lookTimer = 0f;
                return;
            }

            lookTimer += Time.deltaTime;

            if (lookTimer >= holdTime && !IsAtTarget())
            {
                Transport();
            }
        }
        else
        {
            lookTimer = 0f;

            if (returnWhenLookAway && IsAtTarget())
            {
                ReturnToOriginal();
            }
        }
    }

    /// <summary>
    /// Chuyển beaker tới điểm đặt trên bàn đèn cồn.
    /// Có thể gọi tay từ code/UI (ví dụ gọi ngay khi camera bật chế độ bàn).
    /// </summary>
    [ContextMenu("Transport Now")]
    public void Transport()
    {
        if (beaker == null || transportTarget == null || isMoving) return;

        CaptureHome();

        if (moveDuration > 0f)
        {
            StartCoroutine(MoveRoutine(transportTarget, transportTarget.position, transportTarget.rotation, true));
        }
        else
        {
            PlaceBeaker(transportTarget);
            onTransported?.Invoke();
        }
    }

    /// <summary>
    /// Đưa beaker quay về vị trí ban đầu (nơi nó đứng lúc mới vào scene).
    /// </summary>
    [ContextMenu("Return To Original")]
    public void ReturnToOriginal()
    {
        if (beaker == null || isMoving || !homeCaptured) return;

        if (moveDuration > 0f)
        {
            StartCoroutine(MoveRoutine(originalParent, originalPosition, originalRotation, false));
        }
        else
        {
            RestoreBeaker();
            onReturned?.Invoke();
        }
    }

    // ----- Logic di chuyển -----

    private void PlaceBeaker(Transform target)
    {
        ResetPhysics();

        // Làm con của điểm đặt (giữ nguyên scale thế giới) rồi căn đúng vị trí
        beaker.SetParent(target, true);
        beaker.position = target.position;
        beaker.rotation = target.rotation;
    }

    private void RestoreBeaker()
    {
        ResetPhysics();

        beaker.SetParent(originalParent, true);
        beaker.position = originalPosition;
        beaker.rotation = originalRotation;
    }

    private void ResetPhysics()
    {
        Rigidbody rb = beaker.GetComponent<Rigidbody>();
        if (rb == null) return;

        rb.angularVelocity = Vector3.zero;
#if UNITY_6000_0_OR_NEWER
        rb.linearVelocity = Vector3.zero;
#else
        rb.velocity = Vector3.zero;
#endif
    }

    private IEnumerator MoveRoutine(Transform destParent, Vector3 destPos, Quaternion destRot, bool forward)
    {
        isMoving = true;

        Vector3 startPos = beaker.position;
        Quaternion startRot = beaker.rotation;

        // Tắt vật lý trong lúc bay, nhớ trạng thái cũ để trả lại khi hạ cánh
        Rigidbody rb = beaker.GetComponent<Rigidbody>();
        bool wasKinematic = rb != null && rb.isKinematic;
        if (rb != null)
        {
            rb.isKinematic = true;
            rb.angularVelocity = Vector3.zero;
#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = Vector3.zero;
#else
            rb.velocity = Vector3.zero;
#endif
        }

        // Bay tự do (thoát khỏi hierarchy cũ để không bị scale lệch)
        beaker.SetParent(null, true);

        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / Mathf.Max(0.01f, moveDuration);
            float e = Mathf.SmoothStep(0f, 1f, t);

            Vector3 p = Vector3.Lerp(startPos, destPos, e);
            p.y += Mathf.Sin(e * Mathf.PI) * arcHeight; // vồng lên rồi hạ xuống

            beaker.position = p;
            beaker.rotation = Quaternion.Slerp(startRot, destRot, e);
            yield return null;
        }

        // Hạ cánh: gán làm con của điểm đến, căn đúng vị trí
        beaker.SetParent(destParent, true);
        beaker.position = destPos;
        beaker.rotation = destRot;

        if (rb != null) rb.isKinematic = wasKinematic;

        isMoving = false;

        if (forward) onTransported?.Invoke();
        else onReturned?.Invoke();
    }

    // ----- Helpers -----

    private bool IsAtTarget()
    {
        return beaker != null && transportTarget != null &&
               (beaker.position - transportTarget.position).sqrMagnitude < 0.01f;
    }

    /// <summary>
    /// Beaker đang được cầm trên tay hay nằm trong túi đồ?
    /// (Kiểm tra theo cùng cách InventoryManager gắn item vào playerHand)
    /// </summary>
    private bool IsHeld()
    {
        if (inventory == null) inventory = FindAnyObjectByType<InventoryManager>();
        if (inventory == null || beaker == null) return false;

        if (inventory.playerHand != null && beaker.IsChildOf(inventory.playerHand)) return true;
        return beaker.IsChildOf(inventory.transform);
    }

    /// <summary>Ghi lại vị trí gốc của beaker để còn đường quay về.</summary>
    private void CaptureHome()
    {
        if (homeCaptured || beaker == null) return;
        if (skipWhenHeld && IsHeld()) return; // đang cầm trên tay, đợi bỏ xuống rồi ghi

        originalParent = beaker.parent;
        originalPosition = beaker.position;
        originalRotation = beaker.rotation;
        homeCaptured = true;
    }

    // ----- Gizmos: nhìn thấy 2 điểm ngay trong Scene view -----

    private void OnDrawGizmosSelected()
    {
        if (tableFocusPoint != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(tableFocusPoint.position, 0.25f);
#if UNITY_EDITOR
            UnityEditor.Handles.Label(tableFocusPoint.position + Vector3.up * 0.35f, "Diem camera phai nhin");
#endif
        }

        if (transportTarget != null)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawSphere(transportTarget.position, 0.08f);
#if UNITY_EDITOR
            UnityEditor.Handles.Label(transportTarget.position + Vector3.up * 0.35f, "Beaker dap xuong day");
#endif
        }

        if (tableFocusPoint != null && transportTarget != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawLine(tableFocusPoint.position, transportTarget.position);
        }
    }
}
