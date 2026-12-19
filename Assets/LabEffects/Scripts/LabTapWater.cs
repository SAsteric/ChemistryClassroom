using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

public sealed class LabTapWater : MonoBehaviour
{
    // Giữ nguyên các trường đã được gán trong prefab/scene của nhóm.
    [SerializeField] private Transform handle;
    [SerializeField] private Collider handleTarget;
    [SerializeField] private GameObject water;
    [SerializeField] private Vector3 localAxis = Vector3.right;

    [Header("Rửa cốc")]
    [Tooltip("Tắt để chỉ dùng nút RỬA CỐC. Bật nếu vẫn muốn nhấn trực tiếp vào tay vặn.")]
    [SerializeField] private bool allowManualHandle = false;
    [Min(0f)] [SerializeField] private float waterLeadIn = 0.15f;
    [Min(0f)] [SerializeField] private float waterAfterRinse = 0.15f;
    [Tooltip("Thời gian nâng và hạ cốc dự phòng nếu trường pourRoutine bị đổi tên.")]
    [Min(0f)] [SerializeField] private float fallbackLiftTime = 0.5f;

    private Quaternion closedRotation;
    private bool open;
    private float angle;
    private LabSinkWaterVisual sinkVisual;
    private BeakerController beaker;
    private Coroutine washRoutine;

    // API BeakerController hiện tại không công khai trạng thái hoạt ảnh đổ cốc.
    // Đọc đúng coroutine gốc, không sửa BeakerController hay dữ liệu hóa chất.
    private static readonly FieldInfo PourRoutineField = typeof(BeakerController).GetField(
        "pourRoutine", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    public bool IsOpen => open;
    public bool IsWashing => washRoutine != null;
    public bool LastWashSucceeded { get; private set; }
    public bool IsConfigured => water != null;

    private void Awake()
    {
        beaker = FindAnyObjectByType<BeakerController>();
        if (handle != null) closedRotation = handle.localRotation;
        if (water != null)
        {
            water.SetActive(false);
            sinkVisual = LabSinkWaterVisual.Create(water.transform);
        }
    }

    private void Update()
    {
        if (PauseMenu.BlocksGameplayInput) return;
        // Giữ đường tương tác cũ dưới dạng tùy chọn; không cho ngắt chu trình rửa.
        var mouse = Mouse.current;
        if (allowManualHandle && !IsWashing && handleTarget != null && mouse != null &&
            mouse.leftButton.wasPressedThisFrame &&
            (Cursor.lockState == CursorLockMode.Locked || EventSystem.current == null ||
             !EventSystem.current.IsPointerOverGameObject()))
        {
            var camera = Camera.main;
            if (camera != null)
            {
                var ray = Cursor.lockState == CursorLockMode.Locked
                    ? camera.ViewportPointToRay(new Vector3(.5f, .5f, 0))
                    : camera.ScreenPointToRay(mouse.position.ReadValue());
                if (Physics.Raycast(ray, out var hit, 3f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && hit.collider == handleTarget)
                    Toggle();
            }
        }
        sinkVisual?.Tick(open, Time.deltaTime);
        angle = Mathf.MoveTowards(angle, open ? 90f : 0f, 540f * Time.deltaTime);
        if (handle != null)
            handle.localRotation = closedRotation * Quaternion.AngleAxis(angle, localAxis);
    }

    // API cũ vẫn tồn tại cho các UnityEvent đã lưu trong scene.
    public void Toggle()
    {
        if (IsWashing) return;
        if (beaker == null || !beaker.isAtSinkArea)
        {
            if (beaker != null) beaker.isCleaning = false;
            beaker = null;
            foreach (var candidate in FindObjectsByType<BeakerController>())
            {
                if (candidate != null && candidate.isAtSinkArea && candidate.isActiveAndEnabled)
                {
                    beaker = candidate;
                    break;
                }
            }
        }
        SetOpen(!open);
    }

    private void SetOpen(bool value)
    {
        open = value && water != null;
        if (water != null && water.activeSelf != open) water.SetActive(open);
        if (beaker != null) beaker.isCleaning = open;
    }

    public bool TryWash(BeakerController target)
    {
        if (!isActiveAndEnabled || !IsConfigured || IsWashing || target == null ||
            !target.isActiveAndEnabled || !target.isAtSinkArea || IsPouring(target))
            return false;

        if (beaker != null && beaker != target) beaker.isCleaning = false;
        beaker = target;
        LastWashSucceeded = false;
        SetOpen(true);  // hiệu ứng nước và isCleaning luôn đồng bộ
        washRoutine = StartCoroutine(WashRoutine(target));
        return true;
    }

    private static bool IsPouring(BeakerController target)
    {
        return target != null && PourRoutineField != null &&
            PourRoutineField.GetValue(target) != null;
    }

    private IEnumerator WashRoutine(BeakerController target)
    {
        // Luôn nhường một frame để washRoutine được gán trước khi kết thúc.
        yield return null;
        if (waterLeadIn > 0f) yield return new WaitForSeconds(waterLeadIn);

        if (target == null || !target.isActiveAndEnabled || !target.isAtSinkArea || IsPouring(target))
        {
            FinishWash(false);
            yield break;
        }

        // Dùng đúng thao tác rửa hiện có của nhóm, gồm nghiêng cốc, đổ và xóa dung dịch.
        // Không gọi ClearBeaker trực tiếp; logic reset bằng chứng nhiệm vụ vẫn giữ nguyên.
        target.PourHorizontalTilt();

        bool success = true;
        if (PourRoutineField != null)
        {
            // Nếu PourHorizontalTilt không khởi động hoạt ảnh, không báo thành công.
            success = IsPouring(target);
            while (target != null && target.isActiveAndEnabled && IsPouring(target))
                yield return null;
            success = success && target != null && target.isActiveAndEnabled;
        }
        else
        {
            float duration = Mathf.Max(0f, target.tiltDuration) + Mathf.Max(0f, target.holdDuration)
                + Mathf.Max(0f, target.returnDuration) + Mathf.Max(0f, fallbackLiftTime);
            yield return new WaitForSeconds(duration);
            success = target != null && target.isActiveAndEnabled;
        }

        if (waterAfterRinse > 0f) yield return new WaitForSeconds(waterAfterRinse);
        FinishWash(success);
    }

    private void FinishWash(bool success)
    {
        SetOpen(false);
        LastWashSucceeded = success;
        washRoutine = null;
    }

    private void OnDisable()
    {
        if (washRoutine != null)
        {
            StopCoroutine(washRoutine);
            washRoutine = null;
            LastWashSucceeded = false;
        }
        SetOpen(false);
    }

    private void OnDestroy() => sinkVisual?.Dispose();
}
