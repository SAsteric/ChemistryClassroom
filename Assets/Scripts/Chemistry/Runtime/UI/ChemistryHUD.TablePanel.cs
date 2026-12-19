using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

public partial class ChemistryHUD : MonoBehaviour
{
    #region Table panel (extract-liquid UI at the lab table)

    private bool TablePanelIsOpen
    {
        get { return tableGroup != null && tableGroup.alpha > 0.5f; }
    }

    private void UpdateTablePanel(bool shown)
    {
        if (tableGroup == null) return;
        tableGroup.alpha = Mathf.MoveTowards(tableGroup.alpha, shown ? 1f : 0f, Time.unscaledDeltaTime * 8f);
        bool on = tableGroup.alpha > 0.5f;
        tableGroup.interactable = on;
        tableGroup.blocksRaycasts = on;

        if (on) UpdateTablePanelTexts();
        if (on) SyncOutlineToSelection();

        if (hudSelection != null && !hudSelection.gameObject.activeInHierarchy)
            ClearBottleSelection();
        if (hudBeakerSelection != null && !hudBeakerSelection.gameObject.activeInHierarchy)
            ClearBeakerSelection();

        if (!shown && (hudSelection != null || outlinedBottle != null ||
                       hudBeakerSelection != null || outlinedBeaker != null))
        {
            if (selectBottle != null) selectBottle.Select(null);
            hudSelection = null;
            OutlineBottle(outlinedBottle, false);
            hudBeakerSelection = null;
            OutlineBeaker(outlinedBeaker, false);
        }
    }

    private void UpdateTablePanelTexts()
    {
        EnsureTakeButton();
        SyncAmountsToTheirPipet();
        PrefillEmptyField(amountInput);

        bool canTake = hudSelection != null && hudSelection.GetComponent<PickupItem>() != null;
        if (takeRect != null && takeRect.gameObject.activeSelf != canTake)
            takeRect.gameObject.SetActive(canTake);

        bool canPlace = player != null && player.isOnTable && player.isOnDisplayRackSide;
        if (placeRect != null && placeRect.gameObject.activeSelf != canPlace)
            placeRect.gameObject.SetActive(canPlace);
    }

    private SelectBottle ResolveExtractionController()
    {
        if (selectBottle == null) selectBottle = FindAnyObjectByType<SelectBottle>();
        return selectBottle;
    }
    private float DefaultExtractionAmount(bool dispense)
    {
        SelectBottle controller = ResolveExtractionController();
        if (controller == null) return 1f;
        return controller.DefaultAmountFor(hudSelection, dispense || hudSelection == null);
    }
    private void PrefillEmptyField(InputField field)
    {
        if (field == null) return;
        float theirDefault = DefaultExtractionAmount(false);
        string hint = Mathf.RoundToInt(theirDefault) + " ml";
        Text ph = field.placeholder as Text;
        if (ph != null && ph.text != hint) ph.text = hint;
    }

    private void TryTapSelectBottle(Vector2 screenPos)
    {
        if (viewCam == null) return;
        if (PointerIsOverAnyUi(screenPos)) return;
        Ray ray = viewCam.ScreenPointToRay(screenPos);
        if (!Physics.Raycast(ray, out RaycastHit hit))
        {
            ClearBottleSelection();
            ClearBeakerSelection();
            return;
        }
        BottleController bottle = hit.collider.GetComponentInParent<BottleController>();
        if (bottle != null)
        {
            ClearBeakerSelection();
            if (SelectBottleThrough(bottle)) return;
            hudSelection = bottle;
            OutlineBottle(bottle, true);
            return;
        }
        BeakerController beakerHit = hit.collider.GetComponentInParent<BeakerController>();
        if (beakerHit != null)
        {
            ClearBottleSelection();
            SelectBeaker(beakerHit);
            return;
        }
        ClearBottleSelection();
        ClearBeakerSelection();
    }

    private void TryTapPickupItem(Vector2 screenPos)
    {
        if (inventory == null || viewCam == null) return;
        if (PointerIsOverAnyUi(screenPos)) return;
        Ray ray = viewCam.ScreenPointToRay(screenPos);
        if (!Physics.Raycast(ray, out RaycastHit hit, PickupTapRange)) return;
        PickupItem item = hit.collider != null ? hit.collider.GetComponentInParent<PickupItem>() : null;
        if (item == null) return;
        if (!InventoryHasSpace())
        {
            ShowTextToast("Túi đồ đã đầy!");
            if (audio != null) PlaySound(audio.ButtonClick, "pickup-full");
            return;
        }
        OpenPickupPopup(item, hit.point);
    }

    private bool PointerIsOverAnyUi(Vector2 screenPos)
    {
        if (EventSystem.current == null) return false;
        PointerEventData ped = currentPointerData ?? new PointerEventData(EventSystem.current);
        currentPointerData = ped;
        ped.position = screenPos;
        ped.pointerDrag = null;
        ped.pointerEnter = null;
        uiRaycastList.Clear();
        EventSystem.current.RaycastAll(ped, uiRaycastList);
        for (int i = 0; i < uiRaycastList.Count; i++)
            if (uiRaycastList[i].module is GraphicRaycaster) return true;
        return false;
    }
    private PointerEventData currentPointerData;
    private readonly List<RaycastResult> uiRaycastList = new List<RaycastResult>();

    private void OpenPickupPopup(PickupItem item, Vector3 worldPos)
    {
        if (pickupPopupRect == null || popupGroup == null) return;
        pendingPickup = item;
        if (popupTitle != null)
        {
            string n = !string.IsNullOrEmpty(item.itemName) ? item.itemName : "Vật phẩm";
            if (popupTitle.text != n) popupTitle.text = n;
        }
        Vector2 sp = RectTransformUtility.WorldToScreenPoint(viewCam, worldPos);
        RectTransform cr = root != null ? root : pickupPopupRect.parent as RectTransform;
        if (cr != null)
        {
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(cr, sp, viewCam, out local);
            Vector2 half = pickupPopupRect.sizeDelta * 0.5f;
            Vector2 clamped = new Vector2(
                Mathf.Clamp(local.x, cr.rect.xMin + half.x + 8f, cr.rect.xMax - half.x - 8f),
                Mathf.Clamp(local.y, cr.rect.yMin + half.y + 8f, cr.rect.yMax - half.y - 8f));
            pickupPopupRect.anchoredPosition = clamped;
        }
        popupGroup.alpha = 1f;
        popupGroup.interactable = true;
        popupGroup.blocksRaycasts = true;
        if (audio != null) PlaySound(audio.ButtonClick, "popup");
    }

    private void ClosePickupPopup()
    {
        if (popupGroup == null) return;
        popupGroup.alpha = 0f;
        popupGroup.interactable = false;
        popupGroup.blocksRaycasts = false;
        pendingPickup = null;
    }

    public void OnPickupConfirmClicked()
    {
        if (pendingPickup == null) { ClosePickupPopup(); return; }
        if (!InventoryHasSpace())
        {
            ShowTextToast("Túi đồ đã đầy!");
            return;
        }
        inventory.AddItem(pendingPickup);
        if (audio != null) PlaySound(audio.NewItemFound, "pickup");
        ClosePickupPopup();
        ClearBottleSelection();
        ClearBeakerSelection();
    }

    public void OnPickupCancelClicked() { ClosePickupPopup(); }
    private PickupItem pendingPickup;
    private bool PickupPopupIsOpen
    {
        get { return popupGroup != null && popupGroup.alpha > 0.5f; }
    }

    private bool InventoryHasSpace()
    {
        if (inventory == null) return false;
        FieldInfo f = GetInventoryArray();
        if (f != null)
        {
            if (f.GetValue(inventory) is PickupItem[] arr)
                for (int i = 0; i < arr.Length; i++)
                    if (arr[i] == null) return true;
            return false;
        }
        return true;
    }
    private FieldInfo invArrayField;
    private float PickupTapRange
    {
        get { return interact != null ? interact.interactRange * 1.5f : 4.5f; }
    }
    private FieldInfo GetInventoryArray()
    {
        if (invArrayField != null || inventory == null) return invArrayField;
        invArrayField = typeof(InventoryManager).GetField("inventory", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return invArrayField;
    }

    // The shared amount field is unchanged; defaults and transfer use the actual selected tool.
    private void SyncAmountsToTheirPipet()
    {
        SelectBottle controller = ResolveExtractionController();
        if (controller != null)
        {
            // Keep the existing HUD readout tied to the selected or loaded tool.
            PipetController displayTool = hudSelection != null
                ? controller.GetToolForBottle(hudSelection) : controller.GetDispenseTool();
            if (displayTool != null) pipet = displayTool;
        }
        suckAmountMl = ParseField(amountInput, DefaultExtractionAmount(false));
        pourAmountMl = ParseField(amountInput, DefaultExtractionAmount(true));
    }
    private static float ParseField(InputField field, float fallback)
    {
        if (field == null) return fallback;
        if (float.TryParse(field.text.Trim(), out float v) && v > 0f && !float.IsNaN(v) && !float.IsInfinity(v)) return v;
        return fallback;
    }
    private bool ValidExtractionInput()
    {
        if (amountInput == null || string.IsNullOrWhiteSpace(amountInput.text)) return true;
        if (float.TryParse(amountInput.text.Trim(), out float v) && v > 0f && !float.IsNaN(v) && !float.IsInfinity(v)) return true;
        ShowTextToast("Lượng hóa chất không hợp lệ!");
        return false;
    }
    private int lastExtractionClickFrame = -1, lastDispenseClickFrame = -1;
    public void OnSuckClicked()
    {
        if (lastExtractionClickFrame == Time.frameCount) return;
        lastExtractionClickFrame = Time.frameCount;
        if (!ValidExtractionInput()) return;
        SelectBottle controller = ResolveExtractionController();
        if (controller == null) { ShowTextToast("Không tìm thấy SelectBottle!"); return; }
        BottleController sel = SelectedBottle();
        if (sel == null) sel = controller.SelectedBottle;
        if (sel == null || !sel.isActiveAndEnabled) { ShowTextToast("Chưa chọn chai! Tap vào một chai trước."); return; }
        hudSelection = sel;
        SyncAmountsToTheirPipet();
        if (!controller.TryExtract(sel, suckAmountMl, out string message))
        {
            ShowTextToast(message);
            Debug.LogWarning(message, this);
            return;
        }
        ClearAmountField();
        if (audio != null) PlaySound(audio.PlayLiqidSound, "suck");
    }
    private void ClearAmountField()
    {
        if (amountInput != null) amountInput.text = "";
    }
    public void OnPourClicked()
    {
        if (lastDispenseClickFrame == Time.frameCount) return;
        lastDispenseClickFrame = Time.frameCount;
        if (!ValidExtractionInput()) return;
        SelectBottle controller = ResolveExtractionController();
        if (controller == null) { ShowTextToast("Không tìm thấy SelectBottle!"); return; }
        SyncAmountsToTheirPipet();
        // Do not check the arbitrary pipet reference: SelectBottle owns the active tool.
        if (!controller.TryDispense(pourAmountMl, out string message))
        {
            ShowTextToast(message);
            Debug.LogWarning(message, this);
            return;
        }
        ClearAmountField();
        if (audio != null) PlaySound(audio.PlayLiqidSound, "pour");
    }

    public void OnTakeBottleClicked()
    {
        BottleController sel = SelectedBottle();
        if (sel == null)
        {
            ShowTextToast("Chưa chọn chai! Tap vào một chai trước.");
            if (audio != null) PlaySound(audio.ButtonClick, "take");
            return;
        }
        PickupItem item = sel.GetComponent<PickupItem>();
        if (item == null)
        {
            ShowTextToast("Chai này không thể nhặt lên!");
            if (audio != null) PlaySound(audio.ButtonClick, "take");
            return;
        }
        if (!InventoryHasSpace())
        {
            ShowTextToast("Túi đồ đã đầy!");
            if (audio != null) PlaySound(audio.ButtonClick, "take");
            return;
        }
        bool took = false;
        if (selectBottle != null)
        {
            CacheTheirHandlers();
            CacheBottleBridge();
            if (mTheirPickup != null)
            {
                try
                {
                    if (mSelectBottle != null) mSelectBottle.Invoke(selectBottle, new object[] { sel });
                    else if (fSelectedBottle != null) fSelectedBottle.SetValue(selectBottle, sel);
                    mTheirPickup.Invoke(selectBottle, null);
                    took = true;
                }
                catch (Exception) { }
            }
        }
        if (!took && inventory != null) inventory.AddItem(item);
        if (audio != null) PlaySound(audio.NewItemFound, "take");
        ClearBottleSelection();
        ClearBeakerSelection();
    }

    public void OnPlaceBottleClicked()
    {
        if (audio != null) PlaySound(audio.ButtonClick, "place");
        ClearBottleSelection();
        ClearBeakerSelection();
        if (player == null || !player.isOnTable || !player.isOnDisplayRackSide)
        {
            ShowTextToast("Chỉ đặt được vật phẩm khi đang ở kệ trưng bày!");
            return;
        }
        if (inventory == null || EquippedIndex() < 0)
        {
            ShowTextToast("Chưa cầm vật phẩm! Bấm ô túi đồ (1/2/3) trước, rồi bấm ĐẶT.");
            return;
        }
        PlaceBottleOn placer = FindAnyObjectByType<PlaceBottleOn>();
        if (placer == null)
        {
            ShowTextToast("Không tìm thấy kệ đặt chai trong màn chơi!");
            return;
        }
        placer.ResetSlot();
        bool free = false;
        for (int i = 0; i < placer.ListPos.Length; i++)
            if (!placer.ListPos[i].isHoldItem) { free = true; break; }
        if (!free)
        {
            ShowTextToast("Kệ đã đầy!");
            return;
        }
        placer.PlaceBottle();
        ShowTextToast("Đã đặt vật phẩm lên kệ!");
    }

    // Keep the existing bridge for any older HUD callers, but no reflection for transfers.
    private FieldInfo fTheirInputField;
    private MethodInfo mTheirSuck;
    private MethodInfo mTheirPour;
    private MethodInfo mTheirPickup;
    private bool theirHandlersCached;
    private bool RunThroughTheirSelectBottle(BottleController bottle, float amountMl, bool suck)
    {
        SelectBottle controller = ResolveExtractionController();
        if (controller == null) return false;
        string message;
        bool success = suck ? controller.TryExtract(bottle, amountMl, out message) : controller.TryDispense(amountMl, out message);
        if (!success) ShowTextToast(message);
        return success;
    }
    private void CacheTheirHandlers()
    {
        if (theirHandlersCached) return;
        theirHandlersCached = true;
        Type t = typeof(SelectBottle);
        fTheirInputField = t.GetField("amountInputField", BindingFlags.Instance | BindingFlags.NonPublic);
        mTheirSuck = t.GetMethod("OnSuckButtonClicked", BindingFlags.Instance | BindingFlags.Public);
        mTheirPour = t.GetMethod("OnDispenseButtonClicked", BindingFlags.Instance | BindingFlags.Public);
        mTheirPickup = t.GetMethod("PickUp", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    }
    private BottleController SelectedBottle() { return hudSelection; }
    private bool SelectBottleThrough(BottleController bottle)
    {
        SelectBottle controller = ResolveExtractionController();
        if (controller == null) return false;
        controller.Select(bottle);
        hudSelection = bottle;
        return true;
    }
    private void ClearBottleSelection()
    {
        if (hudSelection == null && outlinedBottle == null && selectBottle == null) return;
        if (selectBottle != null) selectBottle.Select(null);
        hudSelection = null;
        OutlineBottle(outlinedBottle, false);
    }
    private void SelectBeaker(BeakerController target)
    {
        hudBeakerSelection = target;
        OutlineBeaker(target, true);
        ShowTextToast(BeakerContentsText(target));
    }
    private void ClearBeakerSelection()
    {
        hudBeakerSelection = null;
        OutlineBeaker(outlinedBeaker, false);
    }
    private string BeakerContentsText(BeakerController bk)
    {
        if (bk == null) return "Cốc";
        if (fBeakerVolumes == null)
            fBeakerVolumes = typeof(BeakerController).GetField("substanceVolumes", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        float total = BeakerVolume(bk);
        if (fBeakerVolumes != null && fBeakerVolumes.GetValue(bk) is Dictionary<SubstanceData, float> volumes)
        {
            foreach (KeyValuePair<SubstanceData, float> kv in volumes)
            {
                if (kv.Key == null) continue;
                string line = "Cốc: " + kv.Key.DisplayName + " " + Mathf.RoundToInt(kv.Value) + " ml";
                if (total - kv.Value > 0.5f) line += " (tổng " + Mathf.RoundToInt(total) + " ml)";
                return line;
            }
        }
        return total > 0.01f ? "Cốc: " + VolumeInfo(total) : "Cốc trống";
    }
    private void TryTapSelectBeaker(Vector2 screenPos)
    {
        if (viewCam == null) return;
        if (PointerIsOverAnyUi(screenPos)) return;
        Ray ray = viewCam.ScreenPointToRay(screenPos);
        if (!Physics.Raycast(ray, out RaycastHit hit))
        {
            ClearBeakerSelection();
            return;
        }
        BeakerController beakerHit = hit.collider.GetComponentInParent<BeakerController>();
        if (beakerHit == null)
        {
            ClearBeakerSelection();
            return;
        }
        ClearBottleSelection();
        SelectBeaker(beakerHit);
    }
    private bool takeButtonEnsured;
    private void EnsureTakeButton()
    {
        if (takeButtonEnsured) return;
        takeButtonEnsured = true;
        if (tablePanelRect == null) return;
        if (takeRect != null && placeRect != null) return;
        float btn = Mathf.Clamp(actionButtonSize, 40f, 160f);
        float gap = Mathf.Max(6f, actionButtonGap);
        float rowW = btn * 4f + gap * 3f;
        if (tablePanelRect.sizeDelta.x < rowW) tablePanelRect.sizeDelta = new Vector2(rowW, tablePanelRect.sizeDelta.y);
        float leftX = (tablePanelRect.sizeDelta.x - rowW) * 0.5f;
        if (suckRect != null) suckRect.anchoredPosition = new Vector2(leftX, 0f);
        if (pourRect != null) pourRect.anchoredPosition = new Vector2(leftX + btn + gap, 0f);
        if (takeRect == null)
        {
            takeRect = BuildSquareActionButton(tablePanelRect, "BtnTake", "LẤY", leftX + (btn + gap) * 2f, btn);
            takeRect.gameObject.SetActive(false);
        }
        else takeRect.anchoredPosition = new Vector2(leftX + (btn + gap) * 2f, 0f);
        if (placeRect == null)
        {
            placeRect = BuildSquareActionButton(tablePanelRect, "BtnPlace", "ĐẶT", leftX + (btn + gap) * 3f, btn);
            placeRect.gameObject.SetActive(false);
        }
        else placeRect.anchoredPosition = new Vector2(leftX + (btn + gap) * 3f, 0f);
    }
    private void CacheBottleBridge()
    {
        if (bottleBridgeCached) return;
        bottleBridgeCached = true;
        Type t = typeof(SelectBottle);
        mSelectBottle = t.GetMethod("Select", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (mSelectBottle == null) fSelectedBottle = t.GetField("bottleController", BindingFlags.Instance | BindingFlags.NonPublic);
    }
    #endregion
}
