using UnityEngine;
using UnityEngine.UI;

// Existing HUD only: no equipment panel, no new Canvas, no disabling the old UI.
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

    private void LateUpdate()
    {
        // Keep all three original HUD extension calls and their order.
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
        if (player != null && player.onCam2 && player.isOnTable && !player.onEquipment &&
            !player.isUsingSink && IsTouchDevice && PrimaryPointerPressedThisFrame(out Vector2 tap))
        {
            // Some mobile Attack bindings only include the mouse. Use the same existing selection path.
            BeakerPosOnTable selector = FindAnyObjectByType<BeakerPosOnTable>();
            if (selector != null) selector.TrySelectAtScreenPoint(tap);
        }
        if (conditionPanelRect == null || canvas == null) return;
        Transform old = conditionPanelRect.Find("BtnElectrolysis");
        if (old == null) return;
        Button power = old.GetComponent<Button>();
        if (power == null) return;
        if (existingElectricButton != power)
        {
            if (existingElectricButton != null) existingElectricButton.onClick.RemoveListener(OnExistingMachinePowerClicked);
            existingElectricButton = power;
            // Preserve the original button and art. Only change what its existing click does.
            power.onClick.RemoveListener(OnConditionElectrolysisClicked);
            power.onClick.RemoveListener(OnExistingMachinePowerClicked);
            power.onClick.AddListener(OnExistingMachinePowerClicked);
        }
        ElectrolysisVisual visual = SelectedMachine();
        bool show = showCollectProducts && !dormant && visual != null && root != null;
        if (show)
        {
            if (sampleCollectionRow == null || sampleCollectionRow.parent != root)
            {
                if (sampleCollectionRow != null) Destroy(sampleCollectionRow.gameObject);
                sampleCollectionRow = (RectTransform)new GameObject("SampleCollectionRow", typeof(RectTransform)).transform;
                sampleCollectionRow.SetParent(root, false);
                sampleCollectionRow.anchorMin = sampleCollectionRow.anchorMax = new Vector2(1f, 0f);
                sampleCollectionRow.pivot = new Vector2(1f, 0f);
                float size = Mathf.Clamp(actionButtonSize, 40f, 160f);
                float gap = Mathf.Max(6f, actionButtonGap);
                sampleCollectionRow.sizeDelta = new Vector2(size * 2f + gap, size);
                // Exactly the rack extraction panel's bottom-right anchor and offset.
                sampleCollectionRow.anchoredPosition = tablePanelRect != null ? tablePanelRect.anchoredPosition : new Vector2(-20f, 92f);
                collectSolidRect = BuildSampleCollectionButton(sampleCollectionRow, "BtnCollectSolid", "THU RẮN", 0, OnCollectSolidClicked, out collectSolidButton);
                collectGasRect = BuildSampleCollectionButton(sampleCollectionRow, "BtnCollectGas", "THU KHÍ", 1, OnCollectGasClicked, out collectGasButton);
            }
            sampleCollectionRow.gameObject.SetActive(true);
        }
        if (sampleCollectionRow != null) sampleCollectionRow.gameObject.SetActive(show);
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

    // Same text-only rounded action-button style as the original HÚT / BƠM
    // buttons in BuildSquareActionButton. Do not call that helper here:
    // it assigns the original pourButtonImage and wires OnPourClicked.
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
        if (SelectedMachine() == null)
        {
            // Original behavior everywhere except the electrolysis close-up.
            OnConditionElectrolysisClicked();
            return;
        }
        ElectrolysisController controller = FindAnyObjectByType<ElectrolysisController>();
        if (controller == null) { ShowTextToast("Chưa tìm thấy bộ điều khiển điện phân."); return; }
        if (!controller.IsElectrolysisOn)
        {
            ElectrolysisVisual machine = SelectedMachine();
            if (machine != null) machine.ConfigureModeForCurrentFeed();
        }
        controller.TurnElectricApplication();
        ShowTextToast(controller.IsElectrolysisOn ? "Đã bật điện phân" : "Đã tắt điện phân");
        if (audio != null) PlaySound(audio.ButtonClick, "condition");
    }

    private static float SampleAmount(string tag)
    {
        GameObject obj = GameObject.FindWithTag(tag);
        SampleReceive sample = obj != null ? obj.GetComponent<SampleReceive>() : null;
        return sample != null ? sample.currentVolumeMl : 0f;
    }

    private void OnCollectSolidClicked()
    {
        ElectrolysisVisual visual = SelectedMachine();
        if (visual == null || visual.IsReactionRunning) return;
        float before = SampleAmount("SampleDish");
        visual.AddSolidToSample();
        ShowTextToast(SampleAmount("SampleDish") > before + .0001f
            ? "Đã thu chất rắn." : "Không thu được chất rắn. Kiểm tra khay mẫu.");
        if (audio != null) PlaySound(audio.ButtonClick, "collect-solid");
    }

    private void OnCollectGasClicked()
    {
        ElectrolysisVisual visual = SelectedMachine();
        if (visual == null || visual.IsReactionRunning) return;
        float before = SampleAmount("SampleGasBottle");
        visual.AddGasToSample();
        ShowTextToast(SampleAmount("SampleGasBottle") > before + .0001f
            ? "Đã thu khí." : "Không thu được khí. Kiểm tra bình mẫu khí.");
        if (audio != null) PlaySound(audio.ButtonClick, "collect-gas");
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
        img.color = Color.clear; // invisible hit area, not a visible button background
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
        // The visible glyph remains E in both open and closed states, on PC and mobile.
        cabinetPromptRect.gameObject.SetActive(true);
        bool locked = !IsTouchDevice && Cursor.lockState == CursorLockMode.Locked;
        cabinetButton.enabled = !locked;
        // The existing PlayerController already handles E on a tagged door. Only fall back if it did not.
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
}
