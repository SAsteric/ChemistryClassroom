using UnityEngine;
using UnityEngine.UI;

// Phần mở rộng HUD: dùng đúng TablePanel, SelectBottle và HoldButton hiện có.
// UpdateGasControls được gọi trong LateUpdate của ChemistryHUD.Sink.cs.
public partial class ChemistryHUD : MonoBehaviour
{
    [Header("Bình khí / MiniGas")]
    [SerializeField] private bool showGasControls = true;
    [SerializeField, Min(36f)] private float gasControlHeight = 62f;
    [SerializeField, Min(0f)] private float gasControlGap = 8f;
    [SerializeField] private Sprite gasTransferSprite;
    [SerializeField] private Sprite gasPumpSprite;
    [SerializeField] private bool hideLegacyGasControls = true;
    [Tooltip("Chỉ dùng nếu nút cũ được nối bằng code, không có UnityEvent trong Inspector.")]
    [SerializeField] private GameObject[] legacyGasControls;

    private RectTransform gasControlsRect;
    private Button gasTransferButton;
    private Button gasPumpButton;
    private HoldButton gasHoldButton;
    private Text gasTransferTitle, gasTransferDetail, gasPumpTitle, gasPumpDetail;
    private bool gasLegacyHidden;
    private Button gasBlockedSuck;
    private bool gasPreviousSuckState;
    private BottleController gasHoldingSource;
    private SelectBottle gasHoldingController;
    private float gasStartVolume;

    private static bool IsHudGasBottle(BottleController bottle)
    {
        return bottle != null && bottle.isActiveAndEnabled && bottle.CompareTag("GasBottle");
    }

    private void UpdateGasControls()
    {
        bool inLab = showGasControls && !dormant && player != null && player.isOnTable &&
                     !player.isUsingSink && !player.onEquipment && selectBottle != null &&
                     tablePanelRect != null && tableGroup != null;
        if (!inLab)
        {
            HideGasPanel();
            SetGasSuckBlocked(false);
            return;
        }
        bool atRack = player.isOnDisplayRackSide;
        bool atMiddle = player.onCam1 && !atRack;
        BottleController selected = SelectedBottle();
        bool selectedGas = IsHudGasBottle(selected);
        BottleController ready = selectBottle.ReadyGasBottle;
        bool showTransfer = atRack && selectedGas;
        bool showPump = atMiddle && IsHudGasBottle(ready);

        // Không cho dùng ống bơm chất lỏng để hút trực tiếp từ bình khí.
        // BƠM của pipet vẫn dùng được, kể cả khi đã chọn bình khí.
        SetGasSuckBlocked(selectedGas && (atRack || atMiddle));
        if (hideLegacyGasControls && !gasLegacyHidden)
        {
            HideOldGasButtons();
            gasLegacyHidden = true;
        }
        if (showTransfer && PickupPopupIsOpen) ClosePickupPopup();
        if ((!showTransfer && !showPump) || !tablePanelRect.gameObject.activeInHierarchy)
        {
            HideGasPanel();
            return;
        }
        if (gasControlsRect == null || gasControlsRect.parent != tablePanelRect)
        {
            if (gasControlsRect != null) Destroy(gasControlsRect.gameObject);
            BuildGasPanel();
        }
        if (gasControlsRect == null) return;
        if (!gasControlsRect.gameObject.activeSelf) gasControlsRect.gameObject.SetActive(true);
        // Nút nằm ngay trên mép của ô AmountInput, cùng chiều rộng TablePanel.
        gasControlsRect.anchoredPosition = new Vector2(0f, gasControlGap);
        gasControlsRect.sizeDelta = new Vector2(0f, Mathf.Max(36f, gasControlHeight));
        if (gasTransferButton.gameObject.activeSelf != showTransfer)
            gasTransferButton.gameObject.SetActive(showTransfer);
        if (gasPumpButton.gameObject.activeSelf != showPump)
            gasPumpButton.gameObject.SetActive(showPump);
        if (!showPump && gasHoldingController != null) EndGasHold();
        if (showTransfer)
        {
            bool free = selectBottle.IsGasStationAvailable;
            gasTransferButton.interactable = free;
            SetGasText(gasTransferTitle, free ? "CHUYỂN BÌNH KHÍ" : "ĐÃ CÓ BÌNH TẠI BÀN");
            SetGasText(gasTransferDetail, GasBottleReadout(selected));
        }
        if (showPump)
        {
            bool canPump = selectBottle.CanPumpReadyGas();
            if (gasHoldingController != null && (!canPump || gasHoldingSource != ready || !selectBottle.IsGasPouring))
            {
                gasHoldButton.CancelHold();
                EndGasHold();
            }
            bool holding = gasHoldingController != null && gasHoldingSource == ready;
            gasPumpButton.interactable = canPump;
            SetGasText(gasPumpTitle, holding ? "ĐANG BƠM KHÍ..." : ready.CurrentVolume <= 0f ? "BÌNH KHÍ ĐÃ HẾT" : "GIỮ ĐỂ BƠM KHÍ");
            string detail = GasBottleReadout(ready);
            if (holding) detail += " · Đã bơm: " + Mathf.Max(0f, gasStartVolume - ready.CurrentVolume).ToString("0.0") + " ml";
            SetGasText(gasPumpDetail, detail);
        }
    }

    private void BuildGasPanel()
    {
        if (uiFont == null) uiFont = GetUiFont();
        if (uiFont == null) return;
        GameObject go = new GameObject("GasControls", typeof(RectTransform));
        gasControlsRect = (RectTransform)go.transform;
        gasControlsRect.SetParent(tablePanelRect, false);
        gasControlsRect.anchorMin = new Vector2(0f, 1f);
        gasControlsRect.anchorMax = new Vector2(1f, 1f);
        gasControlsRect.pivot = new Vector2(0.5f, 0f);
        gasControlsRect.anchoredPosition = new Vector2(0f, gasControlGap);
        gasControlsRect.sizeDelta = new Vector2(0f, Mathf.Max(36f, gasControlHeight));
        gasTransferButton = MakeGasButton("BtnMoveGas", gasTransferSprite, new Color(0.16f, 0.34f, 0.52f, 0.95f),
            "CHUYỂN BÌNH KHÍ", out gasTransferTitle, out gasTransferDetail);
        gasTransferButton.onClick.AddListener(OnMoveGasClicked);
        gasPumpButton = MakeGasButton("BtnHoldGas", gasPumpSprite, new Color(0.18f, 0.42f, 0.24f, 0.95f),
            "GIỮ ĐỂ BƠM KHÍ", out gasPumpTitle, out gasPumpDetail);
        // Button chỉ cung cấp hình ảnh và trạng thái tương tác; không dùng onClick để bơm.
        gasHoldButton = gasPumpButton.gameObject.AddComponent<HoldButton>();
        gasHoldButton.Bind(BeginGasHold, EndGasHold, CanHudHoldGas);
        gasTransferButton.gameObject.SetActive(false);
        gasPumpButton.gameObject.SetActive(false);
        go.SetActive(false);
    }

    private Button MakeGasButton(string objectName, Sprite customSprite, Color color, string label,
        out Text title, out Text detail)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(gasControlsRect, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        Image bg = go.GetComponent<Image>();
        ApplySprite(bg, customSprite, RoundedSprite(12), color);
        bg.raycastTarget = true;
        Button btn = go.GetComponent<Button>();
        btn.targetGraphic = bg;
        btn.transition = Selectable.Transition.ColorTint;
        Navigation nav = btn.navigation;
        nav.mode = Navigation.Mode.None;
        btn.navigation = nav;
        title = MakeText(rt, label, 20, Color.white, TextAnchor.MiddleCenter);
        detail = MakeText(rt, "", 14, new Color(0.86f, 0.93f, 1f), TextAnchor.MiddleCenter);
        if (title != null)
        {
            title.rectTransform.anchorMin = new Vector2(0f, 0.44f);
            title.rectTransform.anchorMax = Vector2.one;
            title.rectTransform.offsetMin = new Vector2(8f, 0f);
            title.rectTransform.offsetMax = new Vector2(-8f, -4f);
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 12;
            title.resizeTextMaxSize = 20;
        }
        if (detail != null)
        {
            detail.rectTransform.anchorMin = Vector2.zero;
            detail.rectTransform.anchorMax = new Vector2(1f, 0.44f);
            detail.rectTransform.offsetMin = new Vector2(8f, 4f);
            detail.rectTransform.offsetMax = new Vector2(-8f, 0f);
            detail.resizeTextForBestFit = true;
            detail.resizeTextMinSize = 10;
            detail.resizeTextMaxSize = 14;
            detail.fontStyle = FontStyle.Normal;
        }
        return btn;
    }

    private void OnMoveGasClicked()
    {
        // Đọc lựa chọn HUD tại thời điểm nhấn, không dùng FindObjectsByType<MiniGas>.
        BottleController selected = SelectedBottle();
        if (!showGasControls || !isActiveAndEnabled || player == null || !player.isOnTable ||
            !player.isOnDisplayRackSide || player.isUsingSink || !IsHudGasBottle(selected) || selectBottle == null) return;
        if (!selectBottle.TryChangePosToTable(selected))
        {
            ShowTextToast("Chưa thể chuyển bình khí. Kiểm tra vị trí tại bàn giữa.");
            return;
        }
        ClosePickupPopup();
        ShowTextToast("Đã chuyển bình khí đến bàn giữa.");
        if (audio != null) PlaySound(audio.ButtonClick, "gas-transfer");
    }
    private bool CanHudHoldGas()
    {
        return showGasControls && isActiveAndEnabled && gasPumpButton != null &&
            gasPumpButton.gameObject.activeInHierarchy && gasPumpButton.interactable &&
            tableGroup != null && tableGroup.interactable && selectBottle != null && selectBottle.CanPumpReadyGas();
    }
    private void BeginGasHold()
    {
        if (!CanHudHoldGas() || gasHoldingController != null) return;
        BottleController source = selectBottle.ReadyGasBottle;
        if (!IsHudGasBottle(source) || !selectBottle.TryStartReadyGasPour()) return;
        gasHoldingController = selectBottle;
        gasHoldingSource = source;
        gasStartVolume = source.CurrentVolume;
    }
    private void EndGasHold()
    {
        SelectBottle controller = gasHoldingController;
        gasHoldingController = null;
        gasHoldingSource = null;
        if (controller != null) controller.StopPour();
    }
    private void HideGasPanel()
    {
        if (gasHoldButton != null) gasHoldButton.CancelHold();
        EndGasHold();
        if (gasControlsRect != null && gasControlsRect.gameObject.activeSelf)
            gasControlsRect.gameObject.SetActive(false);
    }
    private void SetGasSuckBlocked(bool blocked)
    {
        Button suck = suckRect != null ? suckRect.GetComponent<Button>() : null;
        if (gasBlockedSuck != null && (!blocked || gasBlockedSuck != suck))
        {
            gasBlockedSuck.interactable = gasPreviousSuckState;
            gasBlockedSuck = null;
        }
        if (blocked && suck != null)
        {
            if (gasBlockedSuck == null)
            {
                gasBlockedSuck = suck;
                gasPreviousSuckState = suck.interactable;
            }
            suck.interactable = false;
        }
    }
    private static string GasBottleReadout(BottleController bottle)
    {
        if (bottle == null) return "";
        SubstanceData sub = bottle.Substance;
        string name = sub != null && !string.IsNullOrEmpty(sub.Formula) ? sub.Formula : "Bình khí";
        return name + " · Còn: " + Mathf.Max(0f, bottle.CurrentVolume).ToString("0.0") + " ml";
    }
    private static void SetGasText(Text target, string value)
    {
        if (target != null && target.text != value) target.text = value;
    }
    private void HideOldGasButtons()
    {
        // Chỉ ẩn nút cũ nối tới đúng chức năng khí, không ẩn các panel khác.
        foreach (Button btn in FindObjectsByType<Button>(FindObjectsInactive.Include))
        {
            if (btn == null || btn.gameObject.scene != gameObject.scene) continue;
            for (int i = 0; i < btn.onClick.GetPersistentEventCount(); i++)
            {
                if (btn.onClick.GetPersistentTarget(i) is SelectBottle &&
                    btn.onClick.GetPersistentMethodName(i) == "ChangePosToTable")
                {
                    HideLegacyGasObject(btn.gameObject);
                    break;
                }
            }
        }
        foreach (HoldButton hold in FindObjectsByType<HoldButton>(FindObjectsInactive.Include))
            if (hold != null && hold.gameObject.scene == gameObject.scene && hold.HasLegacyGasEvent())
                HideLegacyGasObject(hold.gameObject);
        if (legacyGasControls == null) return;
        foreach (GameObject old in legacyGasControls)
            if (old != null && old != gameObject && canvas != null && !canvas.transform.IsChildOf(old.transform))
                HideLegacyGasObject(old);
    }
    private static void HideLegacyGasObject(GameObject old)
    {
        CanvasGroup cg = old.GetComponent<CanvasGroup>();
        if (cg == null) cg = old.AddComponent<CanvasGroup>();
        cg.alpha = 0f;
        cg.blocksRaycasts = false;
        cg.interactable = false;
        old.SetActive(false);
    }
}
