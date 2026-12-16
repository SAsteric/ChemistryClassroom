using UnityEngine;
using UnityEngine.UI;

// Phần mở rộng của ChemistryHUD hiện có. Không thêm Canvas hay MonoBehaviour mới.
// Không cần tạo lại HUD; nút được tạo một lần trong Root khi vào bồn rửa.
public partial class ChemistryHUD : MonoBehaviour
{
    [Header("Bồn rửa / Rửa cốc")]
    [SerializeField] private bool showSinkWashButton = true;
    [Tooltip("Bỏ trống để tự chọn vòi gần người chơi nhất trong chế độ bồn rửa.")]
    [SerializeField] private LabTapWater sinkTapOverride;
    [Tooltip("Bỏ trống để tự chọn cốc thật đang trong vùng BottleInSink.")]
    [SerializeField] private BeakerController sinkBeakerOverride;
    [SerializeField] private Vector2 sinkWashButtonSize = new Vector2(168f, 64f);
    [SerializeField] private Vector2 sinkWashButtonPosition = new Vector2(-20f, 92f);
    [SerializeField] private Sprite sinkWashButtonSprite;
    [SerializeField] private bool hideLegacySinkWashButtons = true;
    [Tooltip("Nếu nút rửa cũ được gán bằng code thay vì UnityEvent, kéo GameObject của nó vào đây.")]
    [SerializeField] private GameObject[] legacySinkWashControls;

    private RectTransform sinkWashPanel;
    private Button sinkWashButton;
    private Text sinkWashLabel;
    private Text sinkWashStatus;
    private LabTapWater sinkActiveTap;
    private BeakerController sinkActiveBeaker;
    private bool sinkWasOpen;
    private bool sinkWasWashing;
    private float sinkNextScan;
    private float sinkSuccessUntil;

    // Được gọi từ ChemistryHUD.Lifecycle.cs. Chỉ xử lý chức năng rửa cốc.
    private void UpdateSinkControls()
    {
        bool inSink = showSinkWashButton && player != null && player.isUsingSink && !dormant;
        if (!inSink || canvas == null)
        {
            if (sinkWashPanel != null && sinkWashPanel.gameObject.activeSelf)
                sinkWashPanel.gameObject.SetActive(false);
            sinkWasOpen = false;
            sinkWasWashing = false;
            return;
        }

        Transform parent = root != null ? (Transform)root : canvas.transform;
        if (sinkWashPanel == null || sinkWashPanel.parent != parent)
            BuildSinkWashButton(parent);
        if (sinkWashPanel == null) return;

        if (!sinkWasOpen)
        {
            sinkWasOpen = true;
            sinkNextScan = 0f;
            sinkSuccessUntil = 0f;
            if (hideLegacySinkWashButtons) HideOldSinkWashButtons();
        }

        if (Time.unscaledTime >= sinkNextScan)
        {
            sinkNextScan = Time.unscaledTime + 0.25f;
            ResolveSinkWashTargets();
        }

        bool washing = sinkActiveTap != null && sinkActiveTap.IsWashing;
        if (sinkWasWashing && !washing && sinkActiveTap != null && sinkActiveTap.LastWashSucceeded)
            sinkSuccessUntil = Time.unscaledTime + 2f;
        sinkWasWashing = washing;

        bool tapReady = sinkActiveTap != null && sinkActiveTap.isActiveAndEnabled && sinkActiveTap.IsConfigured;
        bool beakerReady = sinkActiveBeaker != null && sinkActiveBeaker.isActiveAndEnabled && sinkActiveBeaker.isAtSinkArea;
        sinkWashButton.interactable = tapReady && beakerReady && !washing;
        SetSinkText(sinkWashLabel, washing ? "ĐANG RỬA..." : "RỬA CỐC");
        SetSinkText(sinkWashStatus, washing ? "Đang làm sạch cốc" :
            !tapReady ? "Chưa tìm thấy vòi nước" :
            !beakerReady ? "Đặt cốc vào bồn rửa" :
            Time.unscaledTime < sinkSuccessUntil ? "Đã rửa cốc" : "");
        if (!sinkWashPanel.gameObject.activeSelf) sinkWashPanel.gameObject.SetActive(true);
    }

    private static void SetSinkText(Text label, string value)
    {
        if (label != null && label.text != value) label.text = value;
    }

    private void BuildSinkWashButton(Transform parent)
    {
        if (uiFont == null) uiFont = GetUiFont();
        if (uiFont == null) return;
        GameObject go = new GameObject("SinkWashPanel", typeof(RectTransform));
        sinkWashPanel = (RectTransform)go.transform;
        sinkWashPanel.SetParent(parent, false);
        sinkWashPanel.anchorMin = sinkWashPanel.anchorMax = new Vector2(1f, 0f);
        sinkWashPanel.pivot = new Vector2(1f, 0f);
        sinkWashPanel.anchoredPosition = sinkWashButtonPosition;
        sinkWashPanel.sizeDelta = new Vector2(Mathf.Max(100f, sinkWashButtonSize.x),
            Mathf.Max(40f, sinkWashButtonSize.y));

        GameObject btnGo = new GameObject("BtnWashBeaker", typeof(RectTransform), typeof(Image), typeof(Button));
        RectTransform btnRect = (RectTransform)btnGo.transform;
        btnRect.SetParent(sinkWashPanel, false);
        btnRect.anchorMin = Vector2.zero;
        btnRect.anchorMax = Vector2.one;
        btnRect.offsetMin = btnRect.offsetMax = Vector2.zero;
        Image bg = btnGo.GetComponent<Image>();
        ApplySprite(bg, sinkWashButtonSprite, RoundedSprite(12), new Color(0.16f, 0.34f, 0.52f, 0.95f));
        bg.raycastTarget = true;
        sinkWashButton = btnGo.GetComponent<Button>();
        sinkWashButton.targetGraphic = bg;
        sinkWashButton.transition = Selectable.Transition.ColorTint;
        sinkWashButton.onClick.AddListener(OnSinkWashClicked);
        sinkWashLabel = MakeText(btnRect, "RỬA CỐC", 20, Color.white, TextAnchor.MiddleCenter);
        if (sinkWashLabel != null)
        {
            sinkWashLabel.resizeTextForBestFit = true;
            sinkWashLabel.resizeTextMinSize = 12;
            sinkWashLabel.resizeTextMaxSize = 20;
            sinkWashLabel.rectTransform.offsetMin = new Vector2(8f, 4f);
            sinkWashLabel.rectTransform.offsetMax = new Vector2(-8f, -4f);
        }
        sinkWashStatus = MakeText(sinkWashPanel, "", 16, new Color(0.92f, 0.96f, 1f), TextAnchor.MiddleRight);
        if (sinkWashStatus != null)
        {
            RectTransform t = sinkWashStatus.rectTransform;
            t.anchorMin = t.anchorMax = new Vector2(1f, 1f);
            t.pivot = new Vector2(1f, 0f);
            t.anchoredPosition = new Vector2(0f, 5f);
            t.sizeDelta = new Vector2(Mathf.Max(220f, sinkWashPanel.sizeDelta.x), 28f);
            Outline outline = sinkWashStatus.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(1f, -1f);
        }
        go.SetActive(false);
    }

    private void ResolveSinkWashTargets()
    {
        // Không đổi đối tượng đang thực hiện chu trình rửa.
        if (sinkActiveTap != null && sinkActiveTap.IsWashing) return;
        sinkActiveTap = sinkTapOverride;
        if (sinkActiveTap == null)
        {
            Vector3 position = player.cam != null ? player.cam.transform.position : player.transform.position;
            float closest = float.PositiveInfinity;
            foreach (LabTapWater tap in FindObjectsByType<LabTapWater>())
            {
                if (tap == null || !tap.isActiveAndEnabled || !tap.IsConfigured) continue;
                float distance = (tap.transform.position - position).sqrMagnitude;
                if (distance >= closest) continue;
                closest = distance;
                sinkActiveTap = tap;
            }
        }

        sinkActiveBeaker = sinkBeakerOverride;
        if (sinkActiveBeaker == null && sinkActiveTap != null)
        {
            float closest = float.PositiveInfinity;
            foreach (BeakerController candidate in FindObjectsByType<BeakerController>())
            {
                if (candidate == null || !candidate.isActiveAndEnabled || !candidate.isAtSinkArea) continue;
                float distance = (candidate.transform.position - sinkActiveTap.transform.position).sqrMagnitude;
                if (distance >= closest) continue;
                closest = distance;
                sinkActiveBeaker = candidate;
            }
        }
    }

    private void OnSinkWashClicked()
    {
        // Kiểm tra lại ngay tại thời điểm nhấn, không dùng kết quả tìm cũ.
        if (!isActiveAndEnabled || player == null || !player.isUsingSink || !showSinkWashButton) return;
        ResolveSinkWashTargets();
        if (sinkActiveTap == null || sinkActiveBeaker == null || !sinkActiveBeaker.isAtSinkArea)
        {
            ShowTextToast("Đặt cốc vào bồn rửa trước!");
            return;
        }
        if (!sinkActiveTap.TryWash(sinkActiveBeaker))
        {
            if (!sinkActiveTap.IsWashing) ShowTextToast("Chưa thể rửa cốc lúc này.");
            return;
        }
        sinkWasWashing = true;
        sinkSuccessUntil = 0f;
        sinkWashButton.interactable = false;
        SetSinkText(sinkWashLabel, "ĐANG RỬA...");
        if (audio != null) PlaySound(audio.ButtonClick, "wash");
    }

    private void HideOldSinkWashButtons()
    {
        // Chỉ ẩn nút được nối đúng hàm rửa cốc/tay vặn cũ trong Inspector.
        // Không xóa GameObject, không đụng đến Collider/vòi nước thực tế.
        foreach (Button btn in FindObjectsByType<Button>(FindObjectsInactive.Include))
        {
            if (btn == null || btn == sinkWashButton || btn.gameObject.scene != gameObject.scene) continue;
            for (int i = 0; i < btn.onClick.GetPersistentEventCount(); i++)
            {
                Object target = btn.onClick.GetPersistentTarget(i);
                string method = btn.onClick.GetPersistentMethodName(i);
                if ((target is BeakerController && method == "PourHorizontalTilt") ||
                    (target is LabTapWater && method == "Toggle"))
                {
                    // CanvasGroup giữ nút ẩn ngay cả khi script khác SetActive(true).
                    CanvasGroup group = btn.GetComponent<CanvasGroup>();
                    if (group == null) group = btn.gameObject.AddComponent<CanvasGroup>();
                    group.alpha = 0f;
                    group.interactable = false;
                    group.blocksRaycasts = false;
                    btn.gameObject.SetActive(false);
                    break;
                }
            }
        }
        if (legacySinkWashControls == null) return;
        foreach (GameObject old in legacySinkWashControls)
            if (old != null && old != gameObject && !sinkWashPanel.IsChildOf(old.transform))
                old.SetActive(false);
    }
}
