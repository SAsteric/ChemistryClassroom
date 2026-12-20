using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Equipment, navigation, gas and sink controls.
public partial class ChemistryHUD : MonoBehaviour
{
    [Header("Tương tác thiết bị và tủ")]
    [SerializeField] private bool showCollectProducts = true;
    [SerializeField] private bool showCabinetIndicator = true;
    [SerializeField, Min(0.5f)] private float cabinetInteractDistance = 3f;
    [SerializeField] private Vector2 cabinetIndicatorSize = new Vector2(48f, 48f);

    private Button existingElectricButton, collectSolidButton, collectGasButton, cabinetButton;
    private RectTransform collectSolidRect, collectGasRect, cabinetPromptRect, sampleCollectionRow;
    private Text cabinetPromptText;
    private DoorOpen cabinetTarget;
    private DoorOpen[] cachedCabinets = System.Array.Empty<DoorOpen>();
    private float nextCabinetScan;
    private Button emptyGasButton, emptyDishButton;
    private SampleReceive[] sampleContainers;
    private float nextSampleScan;
    private SampleReceive shownGas, shownDish;

    private void CacheSamples()
    {
        if (sampleContainers != null && Time.unscaledTime < nextSampleScan) return;
        sampleContainers = FindObjectsByType<SampleReceive>(FindObjectsInactive.Include);
        nextSampleScan = Time.unscaledTime + 1f;
    }

    // Never use a global first-match lookup for a destructive action.
    private SampleReceive TableSample(bool gas)
    {
        CacheSamples();
        SampleReceive found = null;
        foreach (SampleReceive s in sampleContainers)
        {
            if (s == null || s.gameObject.scene != gameObject.scene || !s.isActiveAndEnabled ||
                !s.CompareTag(gas ? "SampleGasBottle" : "SampleDish") || !s.AtSampleSpot) continue;
            var item = s.GetComponentInParent<PickupItem>();
            if (item == null || InInventory(item)) continue;
            if (found != null) return null;
            found = s;
        }
        return found;
    }

    private SampleReceive BasinDish()
    {
        if (!SinkMode || sinkZone == null) return null;
        SampleReceive empty = null;
        foreach (var item in sinkItems)
        {
            if (!item || !item.gameObject.activeInHierarchy || InInventory(item)) continue;
            var dish = item.GetComponentInChildren<SampleReceive>();
            if (!dish || !dish.isActiveAndEnabled || !dish.CompareTag("SampleDish")) continue;
            if (dish.HasSample) return dish;
            empty = dish;
        }
        return empty;
    }

    private void EmptyReturnedGas()
    {
        var machine = SelectedMachine();
        if (PauseMenu.BlocksGameplayInput || !machine || machine.IsReactionRunning) return;
        var gas = TableSample(true);
        if (!gas || gas != shownGas || !gas.HasSample) return;
        gas.ClearSample();
        emptyGasButton.interactable = false;
        ShowTextToast("Đã làm trống bình khí.");
    }

    private void EmptyDishInSink()
    {
        if (PauseMenu.BlocksGameplayInput || !SinkMode || SinkBusy) return;
        ResolveSinkWashTargets();
        Physics.SyncTransforms();
        ScanSinkItems();
        var dish = BasinDish();
        if (!dish || dish != shownDish || !dish.HasSample || !IsContainerInSink(dish, sinkZone))
        {
            ShowTextToast("Đặt khay có mẫu vào bồn rửa.");
            return;
        }
        // This clears a sample only. The beaker wash still requires a working tap.
        dish.ClearSample();
        emptyDishButton.interactable = false;
        sinkNextScan = 0f;
        ShowTextToast("Đã làm sạch khay mẫu.");
    }

    private void LateUpdate()
    {
        if (PauseMenu.BlocksGameplayInput) return;
        // Preserve the original HUD extension calls and their order.
        try { UpdateExitInteractionButton(); }
        finally
        {
            try { UpdateGasControls(); }
            finally { UpdateSinkControls(); }
        }
        UpdateExistingEquipmentButtons();
        UpdateCabinetPrompt();
    }

    private ElectrolysisVisual SelectedMachine()
    {
        if (player == null || !player.onEquipment || player.isUsingSink) return null;
        BeakerPosOnTable selection = BeakerPosOnTable.ActiveSelection;
        if (selection == null || selection.SelectedEquipment != BeakerPosOnTable.EquipmentView.Electrolysis)
            return null;
        return selection.SelectedElectrolysis;
    }

    private void UpdateExistingEquipmentButtons()
    {
        // Preserve the existing mobile fallback. Selection itself is guarded
        // against double processing by BeakerPosOnTable.CanSelect().
        if (player != null && player.onCam2 && player.isOnTable && !player.onEquipment &&
            !player.isUsingSink && IsTouchDevice && PrimaryPointerPressedThisFrame(out Vector2 tap))
        {
            BeakerPosOnTable selector = FindAnyObjectByType<BeakerPosOnTable>();
            if (selector != null) selector.TrySelectAtScreenPoint(tap);
        }
        if (conditionPanelRect == null || canvas == null) return;
        Transform old = conditionPanelRect.Find("BtnElectrolysis");
        Button power = old != null ? old.GetComponent<Button>() : null;
        if (power != null && existingElectricButton != power)
        {
            if (existingElectricButton != null)
                existingElectricButton.onClick.RemoveListener(OnExistingMachinePowerClicked);
            existingElectricButton = power;
            // Idempotent binding, including the persistent scene listener.
            WireConditionControl("BtnElectrolysis", OnExistingMachinePowerClicked);
        }

        ElectrolysisVisual visual = SelectedMachine();
        bool show = showCollectProducts && !dormant && visual != null && root != null;
        if (show && (sampleCollectionRow == null || sampleCollectionRow.parent != root))
        {
            if (sampleCollectionRow != null) Destroy(sampleCollectionRow.gameObject);
            sampleCollectionRow = (RectTransform)new GameObject("SampleCollectionRow", typeof(RectTransform)).transform;
            sampleCollectionRow.SetParent(root, false);
            sampleCollectionRow.anchorMin = sampleCollectionRow.anchorMax = new Vector2(1f, 0f);
            sampleCollectionRow.pivot = new Vector2(1f, 0f);
            float size = Mathf.Clamp(actionButtonSize, 40f, 160f);
            float gap = Mathf.Max(6f, actionButtonGap);
            sampleCollectionRow.sizeDelta = new Vector2(size * 2f + gap, size);
            sampleCollectionRow.anchoredPosition = tablePanelRect != null ? tablePanelRect.anchoredPosition : new Vector2(-20f, 92f);
            collectSolidRect = BuildSampleCollectionButton(sampleCollectionRow, "BtnCollectSolid", "THU RẮN", 0, OnCollectSolidClicked, out collectSolidButton);
            collectGasRect = BuildSampleCollectionButton(sampleCollectionRow, "BtnCollectGas", "THU KHÍ", 1, OnCollectGasClicked, out collectGasButton);
            RectTransform clear = BuildSampleCollectionButton(sampleCollectionRow,
                "BtnEmptyGas", "XẢ KHÍ", 0, EmptyReturnedGas, out emptyGasButton);
            if (clear != null)
            {
                clear.sizeDelta = new Vector2(sampleCollectionRow.sizeDelta.x, Mathf.Max(44f, size * .65f));
                clear.anchoredPosition = new Vector2(0f, size + gap);
                emptyGasButton.image.color = new Color(.56f, .24f, .13f, .97f);
            }
        }
        if (sampleCollectionRow != null) sampleCollectionRow.gameObject.SetActive(show);
        shownGas = show ? TableSample(true) : null;
        if (emptyGasButton != null)
            emptyGasButton.interactable = show && !visual.IsReactionRunning &&
                shownGas != null && shownGas.HasSample;
        if (collectSolidRect != null)
        {
            collectSolidRect.gameObject.SetActive(show);
            collectSolidButton.interactable = show && !visual.IsReactionRunning;
        }
        if (collectGasRect != null)
        {
            collectGasRect.gameObject.SetActive(show);
            collectGasButton.interactable = show && !visual.IsReactionRunning;
        }
    }

    // Match the original HÚT / BƠM action-button style.
    private RectTransform BuildSampleCollectionButton(RectTransform existing,
        string objectName, string caption, int column,
        UnityEngine.Events.UnityAction action, out Button button)
    {
        button = null;
        if (uiFont == null) uiFont = GetUiFont();
        if (uiFont == null) return null;
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(existing, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
        float size = Mathf.Clamp(actionButtonSize, 40f, 160f);
        rt.sizeDelta = new Vector2(size, size);
        rt.anchoredPosition = new Vector2((size + Mathf.Max(6f, actionButtonGap)) * column, 0f);
        Image bg = go.GetComponent<Image>();
        bg.sprite = RoundedSprite(12);
        bg.type = Image.Type.Sliced;
        bg.color = new Color(.18f, .42f, .24f, .95f);
        bg.raycastTarget = true;
        int fontSize = Mathf.Clamp(Mathf.RoundToInt(size * .28f), 14, 34);
        Text label = MakeText(rt, caption, fontSize, Color.white, TextAnchor.MiddleCenter);
        if (label != null)
        {
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 10;
            label.resizeTextMaxSize = fontSize;
            label.rectTransform.offsetMin = new Vector2(4f, 4f);
            label.rectTransform.offsetMax = new Vector2(-4f, -4f);
        }
        button = go.GetComponent<Button>();
        button.targetGraphic = bg;
        button.transition = Selectable.Transition.ColorTint;
        button.onClick.AddListener(action);
        return rt;
    }

    private void OnExistingMachinePowerClicked()
    {
        ElectrolysisVisual machine = SelectedMachine();
        ElectrolysisController controller = machine != null
            ? ElectrolysisController.ForVisual(machine)
            : FindAnyObjectByType<ElectrolysisController>();
        ClearBottleSelection();
        ClearBeakerSelection();
        if (controller == null)
        {
            ShowTextToast("Chưa tìm thấy bộ điều khiển điện phân.");
            return;
        }
        // The controller configures the feed and updates the condition once.
        if (!controller.SetPower(!controller.IsElectrolysisOn))
        {
            ShowTextToast("Không thể bật máy điện phân.");
            return;
        }
        ShowTextToast(controller.IsElectrolysisOn ? "Đã bật điện phân" : "Đã tắt điện phân");
        if (audio != null) PlaySound(audio.ButtonClick, "condition");
    }

    private void OnCollectSolidClicked() { CollectMachineProduct(false); }

    private void OnCollectGasClicked() { CollectMachineProduct(true);}

    private void CollectMachineProduct(bool gas)
    {
        Debug.Log("[Electrolysis HUD] Collection clicked: " + (gas ? "gas" : "solid"), this);
        ElectrolysisVisual visual = SelectedMachine();
        if (visual == null)
        {
            Debug.LogWarning("[Electrolysis HUD] No selected electrolysis machine.", this);
            ShowTextToast("Chưa chọn máy điện phân.");
            return;
        }
        bool success = visual.TryCollectProduct(gas, out string message);
        ShowTextToast(message);
        if (success && audio != null) PlaySound(audio.ButtonClick, gas ? "collect-gas" : "collect-solid");
    }

    private bool CanUseCabinetPrompt()
    {
        return showCabinetIndicator && !dormant && player != null && !player.isOnTable &&
            !player.isUsingSink && !player.onEquipment && !player.isAtSink;
    }

    private bool CabinetVisible(DoorOpen door, Camera cam, out Vector3 screen, out float score)
    {
        screen = Vector3.zero; score = float.PositiveInfinity;
        if (door == null || !door.isActiveAndEnabled || door.gameObject.scene != gameObject.scene) return false;
        Vector3 center = door.InteractionCenter;
        Vector3 delta = center - cam.transform.position;
        float distance = delta.magnitude;
        if (distance < .01f || distance > cabinetInteractDistance) return false;
        Vector3 vp = cam.WorldToViewportPoint(center);
        if (vp.z <= 0f || vp.x < .03f || vp.x > .97f || vp.y < .06f || vp.y > .94f) return false;
        if (Physics.Raycast(cam.transform.position, delta.normalized, out RaycastHit hit,
            Mathf.Max(0f, distance - .03f), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.GetComponentInParent<DoorOpen>() != door &&
                !door.transform.IsChildOf(hit.collider.transform)) return false;
        }
        screen = cam.WorldToScreenPoint(center);
        score = new Vector2(vp.x-.5f,vp.y-.5f).sqrMagnitude * 12f + distance*.08f;
        return true;
    }

    private void BuildCabinetPrompt()
    {
        if (uiFont == null) uiFont = GetUiFont();
        if (uiFont == null || root == null) return;
        GameObject go = new GameObject("CabinetIndicator", typeof(RectTransform), typeof(Image), typeof(Button));
        cabinetPromptRect = (RectTransform)go.transform;
        cabinetPromptRect.SetParent(root, false);
        cabinetPromptRect.anchorMin = cabinetPromptRect.anchorMax = cabinetPromptRect.pivot = new Vector2(.5f,.5f);
        cabinetPromptRect.sizeDelta = new Vector2(Mathf.Clamp(cabinetIndicatorSize.x, 36f, 60f), Mathf.Clamp(cabinetIndicatorSize.y, 36f, 60f));
        Image img = go.GetComponent<Image>();
        img.color = Color.clear;
        img.raycastTarget = true;
        cabinetButton = go.GetComponent<Button>(); cabinetButton.targetGraphic = img;
        cabinetButton.transition = Selectable.Transition.None;
        cabinetPromptText = MakeText(go.transform,"E",26,new Color(1f,1f,1f,.8f),TextAnchor.MiddleCenter);
        if (cabinetPromptText != null)
        {
            cabinetPromptText.raycastTarget = false;
            Outline outline = cabinetPromptText.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f,0f,0f,.65f);
            outline.effectDistance = new Vector2(1f,-1f);
        }
        cabinetButton.onClick.AddListener(OnCabinetPromptClicked);
    }

    private void UpdateCabinetPrompt()
    {
        if (!CanUseCabinetPrompt() || canvas == null || root == null)
        {
            cabinetTarget = null;
            if (cabinetPromptRect != null) cabinetPromptRect.gameObject.SetActive(false);
            return;
        }
        Camera cam = player.cam != null ? player.cam : Camera.main;
        if (cam == null) return;
        if (Time.unscaledTime >= nextCabinetScan)
        {
            cachedCabinets = FindObjectsByType<DoorOpen>();
            nextCabinetScan = Time.unscaledTime + .3f;
        }
        DoorOpen best = null;
        Vector3 screen = Vector3.zero;
        float score = float.PositiveInfinity;
        // Do not compete with the original E-to-enter-table route.
        if (Physics.Raycast(cam.ViewportPointToRay(new Vector3(.5f,.5f,0f)),out RaycastHit aimedHit,
            cabinetInteractDistance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
        {
            if (aimedHit.collider.CompareTag("TableSide1") || aimedHit.collider.CompareTag("TableSide2"))
            {
                cabinetTarget = null;
                if (cabinetPromptRect != null) cabinetPromptRect.gameObject.SetActive(false);
                return;
            }
            DoorOpen aimed = aimedHit.collider.GetComponentInParent<DoorOpen>();
            if (CabinetVisible(aimed,cam,out Vector3 sp,out _)) { best = aimed; screen = sp; }
        }
        if (best == null)
            foreach (DoorOpen door in cachedCabinets)
                if (CabinetVisible(door,cam,out Vector3 sp,out float s) && s < score)
                { best = door; screen = sp; score = s; }
        cabinetTarget = best;
        if (best == null)
        {
            if (cabinetPromptRect != null) cabinetPromptRect.gameObject.SetActive(false);
            return;
        }
        if (cabinetPromptRect == null) BuildCabinetPrompt();
        if (cabinetPromptRect == null) return;
        Camera uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root,screen,uiCam,out Vector2 local))
        { cabinetPromptRect.gameObject.SetActive(false); return; }
        cabinetPromptRect.anchoredPosition = local - root.rect.center;
        cabinetPromptRect.gameObject.SetActive(true);
        bool locked = !IsTouchDevice && Cursor.lockState == CursorLockMode.Locked;
        cabinetButton.enabled = !locked;
        if (!IsTouchDevice && CabinetKeyPressed())
        {
            bool handled = false;
            foreach (DoorOpen door in cachedCabinets)
                if (door != null && door.LastInteractionFrame == Time.frameCount) { handled = true; break; }
            if (!handled) OnCabinetPromptClicked();
        }
        if (locked && PrimaryPointerPressedThisFrame(out _) &&
            RectTransformUtility.RectangleContainsScreenPoint(cabinetPromptRect,new Vector2(Screen.width*.5f,Screen.height*.5f),uiCam))
            OnCabinetPromptClicked();
    }

    private static bool CabinetKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.eKey.wasPressedThisFrame) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.E)) return true;
#endif
        return false;
    }

    private void OnCabinetPromptClicked()
    {
        if (!CanUseCabinetPrompt() || cabinetTarget == null) return;
        Camera cam = player.cam != null ? player.cam : Camera.main;
        if (cam == null || !CabinetVisible(cabinetTarget,cam,out _,out _)) return;
        if (cabinetTarget.LastInteractionFrame == Time.frameCount) return;
        cabinetTarget.Toggle();
        if (audio != null) PlaySound(audio.ButtonClick, "cabinet");
    }


    // ---- Navigation ----

    [Header("Thoát khỏi bàn pha chế / bồn rửa")]
    [SerializeField] private bool showExitInteractionButton = true;
    [SerializeField] private Vector2 exitInteractionButtonSize = new Vector2(44f, 44f);
    [SerializeField] private Vector2 exitInteractionButtonPosition = new Vector2(-16f, -16f);
    [SerializeField] private Sprite exitInteractionButtonSprite;
    private RectTransform exitInteractionRect;
    private Button exitInteractionButton;

    // Pause is a different action; allow the independent overlay to keep its
    // shortcut beside the actual X rectangle (including custom Inspector size).
    internal RectTransform VisibleExitInteractionRect =>
        exitInteractionRect != null && CanExitInteraction() && exitInteractionRect.gameObject.activeInHierarchy
            ? exitInteractionRect : null;


    private bool CanExitInteraction()
    {
        return showExitInteractionButton && player != null &&
            (player.isOnTable || player.isUsingSink || player.onEquipment);
    }

    // Nút nằm trực tiếp trong HUDCanvas, ngoài Root/MainHud và CanvasGroup ẩn của chúng.
    // Tạo ngay khi Canvas có sẵn, dù người chơi chưa vào bàn; khi không dùng thì ẩn.
    private void UpdateExitInteractionButton()
    {
        if (canvas == null) return;
        if (exitInteractionRect == null || exitInteractionRect.parent != canvas.transform || exitInteractionButton == null)
            BuildExitInteractionButton();
        if (exitInteractionRect == null || exitInteractionButton == null) return;
        PositionExitInteractionButton();
        bool visible = CanExitInteraction();
        if (exitInteractionRect.gameObject.activeSelf != visible)
            exitInteractionRect.gameObject.SetActive(visible);
        if (visible && exitInteractionRect.GetSiblingIndex() != canvas.transform.childCount - 1)
            exitInteractionRect.SetAsLastSibling();
        exitInteractionButton.interactable = visible;
    }

    [ContextMenu("Tạo / xem trước nút thoát X")]
    private void PreviewExitInteractionButton()
    {
        if (canvas == null) { Debug.LogWarning("[ChemistryHUD] Hãy tạo HUDCanvas trước.", this); return; }
        BuildExitInteractionButton();
        if (exitInteractionRect == null) return;
        PositionExitInteractionButton();
        exitInteractionRect.SetAsLastSibling();
        exitInteractionRect.gameObject.SetActive(!Application.isPlaying || CanExitInteraction());
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.EditorUtility.SetDirty(exitInteractionRect.gameObject);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
            UnityEditor.Selection.activeGameObject = exitInteractionRect.gameObject;
        }
#endif
    }

    private void BuildExitInteractionButton()
    {
        if (canvas == null) return;
        // Tận dụng nút được tạo trong Editor, không sinh bản sao khi Play.
        Transform existing = canvas.transform.Find("BtnExitInteraction");
        Transform oldRootButton = root != null ? root.Find("BtnExitInteraction") : null;
        if (existing == null) existing = oldRootButton;
        else if (oldRootButton != null && oldRootButton != existing) oldRootButton.gameObject.SetActive(false);
        GameObject go = existing != null ? existing.gameObject : null;
        if (go == null)
        {
            go = new GameObject("BtnExitInteraction", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(canvas.transform, false);
#if UNITY_EDITOR
            if (!Application.isPlaying) UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Create exit button");
#endif
        }
        go.transform.SetParent(canvas.transform, false);
        exitInteractionRect = go.GetComponent<RectTransform>();
        foreach (Text oldLabel in go.GetComponentsInChildren<Text>(true))
            if (oldLabel.gameObject != go) oldLabel.gameObject.SetActive(false);
        Image bg = go.GetComponent<Image>();
        if (bg == null) bg = go.AddComponent<Image>();
        ApplySprite(bg, exitInteractionButtonSprite, RoundedSprite(10), new Color(0.14f, 0.18f, 0.22f, 0.98f));
        bg.raycastTarget = true;
        exitInteractionButton = go.GetComponent<Button>();
        if (exitInteractionButton == null) exitInteractionButton = go.AddComponent<Button>();
        exitInteractionButton.targetGraphic = bg;
        exitInteractionButton.transition = Selectable.Transition.ColorTint;
        Navigation nav = exitInteractionButton.navigation;
        nav.mode = Navigation.Mode.None;
        exitInteractionButton.navigation = nav;
        exitInteractionButton.onClick.RemoveListener(OnExitInteractionClicked);
        exitInteractionButton.onClick.AddListener(OnExitInteractionClicked);
        // Hai nét chéo tạo dấu X, không phụ thuộc font hoặc TextMeshPro.
        BuildExitStroke("XStrokeA", 45f);
        BuildExitStroke("XStrokeB", -45f);
        PositionExitInteractionButton();
        exitInteractionRect.SetAsLastSibling();
    }

    private void BuildExitStroke(string childName, float angle)
    {
        Transform child = exitInteractionRect.Find(childName);
        GameObject go = child != null ? child.gameObject : new GameObject(childName, typeof(RectTransform), typeof(Image));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(exitInteractionRect, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(24f, 3f);
        rt.localRotation = Quaternion.Euler(0f, 0f, angle);
        rt.localScale = Vector3.one;
        Image img = go.GetComponent<Image>();
        if (img == null) img = go.AddComponent<Image>();
        img.sprite = null;
        img.color = Color.white;
        img.raycastTarget = false;
    }

    private void PositionExitInteractionButton()
    {
        if (exitInteractionRect == null) return;
        // Neo vào góc phải của safe area để không nằm ngoài màn hình trên điện thoại.
        Rect safe = Screen.safeArea;
        Vector2 corner = new Vector2(safe.xMax / Mathf.Max(1, Screen.width), safe.yMax / Mathf.Max(1, Screen.height));
        exitInteractionRect.anchorMin = exitInteractionRect.anchorMax = corner;
        exitInteractionRect.pivot = Vector2.one;
        exitInteractionRect.anchoredPosition = exitInteractionButtonPosition;
        exitInteractionRect.sizeDelta = new Vector2(Mathf.Max(32f, exitInteractionButtonSize.x),
            Mathf.Max(32f, exitInteractionButtonSize.y));
        exitInteractionRect.localScale = Vector3.one;
    }

    private void OnExitInteractionClicked()
    {
        if (!isActiveAndEnabled || !CanExitInteraction() || PauseMenu.BlocksGameplayInput) return;
        // Các hệ thống khác tự kết thúc khi trạng thái tương tác thay đổi.
        try
        {
            player.ExitInteraction();
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex, this);
            ShowTextToast("Không thể rời bàn lúc này.");
            return;
        }
        if (exitInteractionRect != null) exitInteractionRect.gameObject.SetActive(false);
        if (audio != null) PlaySound(audio.ButtonClick, "exit-table");
    }


    // ---- Gas ----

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


    // ---- Sink ----

    // Existing inspector fields are retained for compatibility.
    [Header("Bồn rửa / Rửa dụng cụ")]
    [SerializeField] private bool showSinkWashButton = true;
    [SerializeField] private LabTapWater sinkTapOverride;
    [SerializeField] private BeakerController sinkBeakerOverride;
    [SerializeField] private Vector2 sinkWashButtonSize = new Vector2(168f, 64f);
    [SerializeField] private Vector2 sinkWashButtonPosition = new Vector2(-20f, 92f);
    [SerializeField] private Sprite sinkWashButtonSprite;
    [SerializeField] private bool hideLegacySinkWashButtons = true;
    [SerializeField] private GameObject[] legacySinkWashControls;
    [Tooltip("Bỏ trống để tự tìm vùng trigger BottleInSink gần vòi nước.")]
    [SerializeField] private Collider sinkZoneOverride;
    [Tooltip("Khoảng cách tối thiểu giữa các dụng cụ khi đặt xuống (m).")]
    [SerializeField, Min(.05f)] private float sinkItemSpacing = .10f;

    private RectTransform sinkWashPanel;
    private Button sinkDropAll, sinkWashButton, sinkPickupAll;
    private Text sinkWashLabel;
    private LabTapWater sinkActiveTap;
    private Collider sinkZone;
    private bool sinkWasOpen, sinkBatchWashing, sinkAwaitingWash;
    private float sinkNextScan;
    private readonly List<PickupItem> sinkItems = new List<PickupItem>();
    private readonly Queue<Component> sinkWashQueue = new Queue<Component>();
    private int sinkWashedCount, sinkSkippedCount;

    private bool SinkMode => showSinkWashButton && player != null && player.isUsingSink && !dormant;
    private bool SinkBusy => sinkBatchWashing || (sinkActiveTap != null && sinkActiveTap.IsWashing);
    private void UpdateSinkControls()
    {
        // Complete an in-progress rinse even if the player exits the view;
        // cancel the remaining queue rather than washing unattended items.
        if (!SinkMode || canvas == null)
        {
            if (sinkWashPanel != null) sinkWashPanel.gameObject.SetActive(false);
            sinkWasOpen = false;
            sinkWashQueue.Clear();
            sinkBatchWashing = false;
            sinkAwaitingWash = false;
            return;
        }
        Transform parent = root != null ? (Transform)root : canvas.transform;
        if (sinkWashPanel == null || sinkWashPanel.parent != parent) BuildSinkWashButton(parent);
        if (sinkWashPanel == null) return;
        if (!sinkWasOpen)
        {
            sinkWasOpen = true;
            sinkNextScan = 0f;
            if (hideLegacySinkWashButtons) HideOldSinkWashButtons();
        }
        if (Time.unscaledTime >= sinkNextScan)
        {
            sinkNextScan = Time.unscaledTime + .2f;
            if (!SinkBusy) ResolveSinkWashTargets();
            ScanSinkItems();
        }
        TickSinkBatch();
        int carried = CountCarriedSinkItems();
        int washable = 0;
        foreach (PickupItem item in sinkItems) if (WashableItem(item) != null) washable++;
        // The existing scene also supports stationary beakers in the sink.
        foreach (BeakerController candidate in FindObjectsByType<BeakerController>())
            if (candidate != null && candidate.gameObject.scene == gameObject.scene &&
                candidate.isAtSinkArea && candidate.GetComponentInParent<PickupItem>() == null &&
                IsContainerInSink(candidate,sinkZone)) washable++;
        bool ready = sinkZone != null;
        bool busy = SinkBusy;
        if (busy && PickupPopupIsOpen) ClosePickupPopup();
        sinkDropAll.interactable = ready && !busy && carried > 0;
        shownDish = ready ? BasinDish() : null;
        if (emptyDishButton != null)
            emptyDishButton.interactable = !busy && shownDish != null && shownDish.HasSample;
        sinkWashButton.interactable = ready && !busy && sinkActiveTap != null &&
            sinkActiveTap.IsConfigured && washable > 0;
        sinkPickupAll.interactable = ready && !busy && sinkItems.Count > 0 && InventoryHasSpace();
        sinkWashLabel.text = busy ? "ĐANG RỬA..." : "RỬA TẤT CẢ";
        // No inventory/sink counters and no extra status box.
        // Only the original button labels remain; errors use the existing toast.
        if (!sinkWashPanel.gameObject.activeSelf) sinkWashPanel.gameObject.SetActive(true);
    }
    private void BuildSinkWashButton(Transform parent)
    {
        if (uiFont == null) uiFont = GetUiFont();
        if (uiFont == null) return;
        if (sinkWashPanel != null) Destroy(sinkWashPanel.gameObject);
        // Preserve the old SinkWashPanel anchor, exact size and wash-button sprite.
        GameObject go = new GameObject("SinkWashPanel", typeof(RectTransform));
        sinkWashPanel = (RectTransform)go.transform;
        sinkWashPanel.SetParent(parent, false);
        sinkWashPanel.anchorMin = sinkWashPanel.anchorMax = new Vector2(1f, 0f);
        sinkWashPanel.pivot = new Vector2(1f, 0f);
        sinkWashPanel.anchoredPosition = sinkWashButtonPosition;
        sinkWashPanel.sizeDelta = new Vector2(Mathf.Max(100f, sinkWashButtonSize.x),
            Mathf.Max(40f, sinkWashButtonSize.y));
        sinkWashButton = CreateSinkButton("BtnWashBeaker", "RỬA TẤT CẢ", 0f, OnSinkWashClicked, out sinkWashLabel);
        // Two new buttons use the same sprite and colors as the existing wash button.
        sinkDropAll = CreateSinkButton("BtnDropSinkAll", "ĐẶT TẤT CẢ", 0f, OnSinkDropAll, out _);
        sinkPickupAll = CreateSinkButton("BtnPickupSinkAll", "NHẶT TẤT CẢ", 0f, OnSinkPickupAll, out _);
        // A compact two-column row immediately above the original wash button.
        RectTransform drop = (RectTransform)sinkDropAll.transform;
        RectTransform pickup = (RectTransform)sinkPickupAll.transform;
        float h = sinkWashPanel.sizeDelta.y;
        drop.anchorMin = new Vector2(0f,1f); drop.anchorMax = new Vector2(.5f,1f);
        drop.offsetMin = new Vector2(0f,6f); drop.offsetMax = new Vector2(-3f,6f+h);
        pickup.anchorMin = new Vector2(.5f,1f); pickup.anchorMax = new Vector2(1f,1f);
        pickup.offsetMin = new Vector2(3f,6f); pickup.offsetMax = new Vector2(0f,6f+h);
        emptyDishButton = CreateSinkButton("BtnEmptyDish", "RỬA KHAY", 0f, EmptyDishInSink, out _);
        RectTransform dishRect = (RectTransform)emptyDishButton.transform;
        dishRect.anchorMin = new Vector2(0f, 1f);
        dishRect.anchorMax = new Vector2(1f, 1f);
        dishRect.offsetMin = new Vector2(0f, h + 12f);
        dishRect.offsetMax = new Vector2(0f, 2f * h + 12f);
        emptyDishButton.image.color = new Color(.055f, .39f, .41f, .97f);
        go.SetActive(false);
    }
    private Button CreateSinkButton(string name, string label, float x,
        UnityEngine.Events.UnityAction action, out Text text)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(sinkWashPanel,false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(x,0f); rt.offsetMax = new Vector2(x,0f);
        Image bg = go.GetComponent<Image>();
        ApplySprite(bg,sinkWashButtonSprite,RoundedSprite(12),new Color(.16f,.34f,.52f,.95f));
        bg.raycastTarget = true;
        Button button = go.GetComponent<Button>();
        button.targetGraphic = bg;
        button.transition = Selectable.Transition.ColorTint;
        button.onClick.AddListener(action);
        text = MakeText(rt,label,20,Color.white,TextAnchor.MiddleCenter);
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 10; text.resizeTextMaxSize = 20;
        text.rectTransform.offsetMin = new Vector2(8f,4f);
        text.rectTransform.offsetMax = new Vector2(-8f,-4f);
        return button;
    }
    private void ResolveSinkWashTargets()
    {
        if (player == null || SinkBusy) return;
        Vector3 pos = player.cam != null ? player.cam.transform.position : player.transform.position;
        sinkActiveTap = sinkTapOverride;
        if (sinkActiveTap == null)
        {
            float best = float.PositiveInfinity;
            foreach (LabTapWater tap in FindObjectsByType<LabTapWater>())
            {
                if (tap == null || tap.gameObject.scene != gameObject.scene || !tap.isActiveAndEnabled || !tap.IsConfigured) continue;
                float d = (tap.transform.position - pos).sqrMagnitude;
                if (d < best) { best = d; sinkActiveTap = tap; }
            }
        }
        sinkZone = sinkZoneOverride;
        if (sinkZone == null)
        {
            Vector3 target = sinkActiveTap != null ? sinkActiveTap.transform.position : pos;
            float best = float.PositiveInfinity;
            foreach (GameObject go in GameObject.FindGameObjectsWithTag("BottleInSink"))
            {
                if (go.scene != gameObject.scene) continue;
                foreach (Collider zone in go.GetComponentsInChildren<Collider>())
                {
                    if (!zone.enabled || !zone.isTrigger) continue;
                    float d = (zone.bounds.center - target).sqrMagnitude;
                    if (d < best) { best = d; sinkZone = zone; }
                }
            }
        }
    }
    private static bool IsContainerInSink(Component target, Collider zone)
    {
        if (target == null || zone == null || !zone.enabled || !target.gameObject.activeInHierarchy) return false;
        PickupItem item = target.GetComponentInParent<PickupItem>();
        Transform holder = item != null ? item.transform : target.transform;
        foreach (Collider c in holder.GetComponentsInChildren<Collider>())
        {
            if (!c.enabled || c.isTrigger || !c.bounds.Intersects(zone.bounds)) continue;
            // Exact overlap for the convex trigger and pickup colliders in Map.
            if (Physics.ComputePenetration(zone,zone.transform.position,zone.transform.rotation,
                c,c.transform.position,c.transform.rotation,out _,out _)) return true;
        }
        return false;
    }
    private static Component WashableItem(PickupItem item)
    {
        if (item == null) return null;
        var bk = item.GetComponentInChildren<BeakerController>(true);
        if (bk != null) return bk;
        var sample = item.GetComponentInChildren<SampleReceive>(true);
        return sample != null && (sample.CompareTag("SampleDish") || sample.CompareTag("SampleGasBottle")) ? sample : null;
    }
    private bool InInventory(PickupItem item)
    {
        PickupItem[] slots = InventorySlots();
        if (slots == null || item == null) return false;
        foreach (var slot in slots) if (slot == item) return true;
        return false;
    }
    private int CountCarriedSinkItems()
    {
        int count = 0;
        var slots = InventorySlots();
        if (slots != null) foreach (var item in slots) if (WashableItem(item) != null) count++;
        return count;
    }
    private void ScanSinkItems()
    {
        sinkItems.Clear();
        if (sinkZone == null) return;
        foreach (PickupItem item in FindObjectsByType<PickupItem>())
        {
            if (item == null || item.gameObject.scene != gameObject.scene || InInventory(item)) continue;
            Component target = WashableItem(item);
            if (target != null && IsContainerInSink(target, sinkZone)) sinkItems.Add(item);
        }
    }
    private bool TryFindSinkDropPoint(List<Vector3> occupied, out Vector3 point)
    {
        point = Vector3.zero;
        if (sinkZone == null) return false;
        Bounds b = sinkZone.bounds;
        // First try the true center of BottleInSink, then symmetric offsets.
        // Never start at the corner of the 3x3 grid.
        Vector3 center = b.center;
        float dx = Mathf.Min(sinkItemSpacing, b.extents.x * .55f);
        float dz = Mathf.Min(sinkItemSpacing, b.extents.z * .55f);
        var offsets = new[] { Vector2.zero, new Vector2(-dx,0), new Vector2(dx,0),
            new Vector2(0,-dz), new Vector2(0,dz), new Vector2(-dx,-dz),
            new Vector2(dx,dz), new Vector2(-dx,dz), new Vector2(dx,-dz) };
        foreach (Vector2 offset in offsets)
        {
            Vector3 p = center + new Vector3(offset.x,0f,offset.y);
            if ((sinkZone.ClosestPoint(p)-p).sqrMagnitude > .0001f) continue;
            bool free = true;
            foreach (Vector3 previous in occupied)
            {
                Vector2 delta = new Vector2(p.x-previous.x,p.z-previous.z);
                if (delta.sqrMagnitude < sinkItemSpacing*sinkItemSpacing*.90f) { free=false; break; }
            }
            if (!free) continue;
            p.y = b.max.y + .04f; // drop just above the basin trigger, let gravity settle it
            point = p;
            return true;
        }
        return false;
    }
    private void OnSinkDropAll()
    {
        if (!SinkMode || SinkBusy || inventory == null) return;
        ResolveSinkWashTargets();
        ScanSinkItems();
        if (sinkZone == null) { ShowTextToast("Chưa tìm thấy vùng bồn rửa."); return; }
        var occupied = new List<Vector3>();
        foreach (PickupItem item in sinkItems) occupied.Add(item.transform.position);
        PickupItem[] slots = InventorySlots();
        if (slots == null) return;
        int dropped = 0;
        for (int i = 0; i < slots.Length; i++)
        {
            PickupItem item = slots[i];
            if (WashableItem(item) == null) continue;
            if (!TryFindSinkDropPoint(occupied, out Vector3 pos)) break;
            // Use the existing inventory API so slot icons, hand and pickup state
            // are updated normally, instead of mutating the private slot array.
            if (inventory.currentEquippedIndex != i || inventory.GetEquippedGameObject() != item.gameObject)
                inventory.EquipItem(i);
            if (inventory.GetEquippedGameObject() != item.gameObject) continue;
            inventory.DropCurrentItem(pos);
            if (InInventory(item)) continue;
            Rigidbody body = item.GetComponent<Rigidbody>();
            if (body == null) body = item.GetComponentInChildren<Rigidbody>();
            // Account for an off-center mesh/pivot so the actual container sits at
            // the chosen basin point, rather than its transform origin doing so.
            Physics.SyncTransforms();
            Bounds bounds = new Bounds(item.transform.position, Vector3.zero);
            bool found = false;
            foreach (Collider c in item.GetComponentsInChildren<Collider>())
            {
                if (c == null || !c.enabled || c.isTrigger) continue;
                if (!found) { bounds = c.bounds; found = true; } else bounds.Encapsulate(c.bounds);
            }
            if (found)
            {
                Vector3 shift = new Vector3(pos.x-bounds.center.x, pos.y-bounds.min.y, pos.z-bounds.center.z);
                item.transform.position += shift;
            }
            if (body != null)
            {
                body.isKinematic = false;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
            occupied.Add(pos);
            dropped++;
        }
        if (dropped == 0) ShowTextToast("Bồn không còn chỗ trống.");
        sinkNextScan = 0f;
        ClearBottleSelection(); ClearBeakerSelection();
        ClosePickupPopup();
        if (audio != null) PlaySound(audio.ButtonClick,"sink-drop");
    }
    private void OnSinkWashClicked()
    {
        if (!SinkMode || SinkBusy) return;
        ResolveSinkWashTargets(); ScanSinkItems();
        if (sinkActiveTap == null || sinkZone == null || !sinkActiveTap.IsConfigured) return;
        sinkWashQueue.Clear();
        var unique = new HashSet<Component>();
        foreach (PickupItem item in sinkItems)
        {
            Component target = WashableItem(item);
            if (target != null && unique.Add(target)) sinkWashQueue.Enqueue(target);
        }
        if (sinkBeakerOverride != null && sinkBeakerOverride.isAtSinkArea &&
            !InInventory(sinkBeakerOverride.GetComponentInParent<PickupItem>()) &&
            IsContainerInSink(sinkBeakerOverride,sinkZone) && unique.Add(sinkBeakerOverride))
            sinkWashQueue.Enqueue(sinkBeakerOverride);
        // Keep the original support for a beaker not owned by the inventory.
        foreach (BeakerController candidate in FindObjectsByType<BeakerController>())
            if (candidate != null && candidate.gameObject.scene == gameObject.scene && candidate.isAtSinkArea &&
                !InInventory(candidate.GetComponentInParent<PickupItem>()) &&
                IsContainerInSink(candidate,sinkZone) && unique.Add(candidate)) sinkWashQueue.Enqueue(candidate);
        if (sinkWashQueue.Count == 0) { ShowTextToast("Đặt cốc hoặc khay mẫu vào bồn trước."); return; }
        sinkWashedCount = sinkSkippedCount = 0;
        sinkAwaitingWash = false;
        sinkBatchWashing = true;
        ClosePickupPopup();
        if (audio != null) PlaySound(audio.ButtonClick,"sink-wash");
        TickSinkBatch();
    }
    private void TickSinkBatch()
    {
        if (!sinkBatchWashing) return;
        if (sinkActiveTap == null || !sinkActiveTap.isActiveAndEnabled)
        { sinkWashQueue.Clear(); sinkBatchWashing = sinkAwaitingWash = false; ShowTextToast("Vòi nước không khả dụng."); return; }
        if (sinkActiveTap.IsWashing) return;
        if (sinkAwaitingWash)
        {
            if (sinkActiveTap.LastWashSucceeded) sinkWashedCount++; else sinkSkippedCount++;
            sinkAwaitingWash = false;
        }
        while (sinkWashQueue.Count > 0)
        {
            Component target = sinkWashQueue.Dequeue();
            if (target == null || !IsContainerInSink(target, sinkZone)) { sinkSkippedCount++; continue; }
            if (target is SampleReceive dish)
            {
                dish.ClearSample();
                sinkWashedCount++;
                continue;
            }
            if (target is BeakerController bk && sinkActiveTap.TryWash(bk))
            { sinkAwaitingWash = true; return; }
            sinkSkippedCount++;
        }
        sinkBatchWashing = false;
        if (sinkSkippedCount > 0) ShowTextToast("Một số dụng cụ chưa được rửa.");
        sinkNextScan = 0f;
    }
    private void OnSinkPickupAll()
    {
        if (!SinkMode || SinkBusy || inventory == null) return;
        ResolveSinkWashTargets(); ScanSinkItems();
        int taken = 0;
        foreach (PickupItem item in sinkItems.ToArray())
        {
            if (item == null || !InventoryHasSpace()) break;
            if (InInventory(item)) continue;
            inventory.AddItem(item);
            if (InInventory(item)) taken++;
        }
        if (taken == 0) ShowTextToast("Túi đồ đã đầy hoặc không có dụng cụ.");
        ClosePickupPopup(); ClearBottleSelection(); ClearBeakerSelection();
        sinkNextScan = 0f;
        if (audio != null) PlaySound(audio.ButtonClick,"sink-pickup");
    }
    private void HideOldSinkWashButtons()
    {
        foreach (Button btn in FindObjectsByType<Button>(FindObjectsInactive.Include))
        {
            if (btn == null || btn.transform.IsChildOf(sinkWashPanel) || btn.gameObject.scene != gameObject.scene) continue;
            for (int i = 0; i < btn.onClick.GetPersistentEventCount(); i++)
            {
                Object target = btn.onClick.GetPersistentTarget(i);
                string method = btn.onClick.GetPersistentMethodName(i);
                if ((target is BeakerController && method == "PourHorizontalTilt") ||
                    (target is LabTapWater && method == "Toggle"))
                { CanvasGroup group = btn.GetComponent<CanvasGroup>();
                    if (group == null) group = btn.gameObject.AddComponent<CanvasGroup>();
                    group.alpha = 0f; group.interactable = false; group.blocksRaycasts = false;
                    btn.gameObject.SetActive(false); break; }
            }
        }
        if (legacySinkWashControls != null)
            foreach (GameObject old in legacySinkWashControls)
                if (old != null && old != gameObject && !sinkWashPanel.IsChildOf(old.transform)) old.SetActive(false);
    }
}
