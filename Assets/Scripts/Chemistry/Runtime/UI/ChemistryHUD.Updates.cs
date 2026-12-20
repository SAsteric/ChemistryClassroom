using UnityEngine.Rendering;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Per-frame HUD updates and selection outlines.
public partial class ChemistryHUD : MonoBehaviour
{
    #region Per-frame updates

    private void UpdateSlots()
    {
        CacheReflection();
        PickupItem[] inv = InventorySlots();
        PickupItem equipped = Equipped();
        int equippedIndex = EquippedIndex();

        for (int i = 0; i < slots.Count && i < lastIcon.Length; i++)
        {
            SlotUi s = slots[i];
            if (s == null || s.icon == null || s.button == null) continue;

            PickupItem item = inv != null && i < inv.Length ? inv[i] : null;
            bool filled = item != null;
            bool selected = filled && equipped != null && i == equippedIndex;

            Sprite icon = filled ? item.itemIcon : null;
            if (icon != lastIcon[i])
            {
                lastIcon[i] = icon;
                s.icon.sprite = icon;
                s.icon.enabled = icon != null;
                if (icon != null)
                {
                    flash[i] = 0.6f;
                    if (audio != null) PlaySound(audio.NewItemFound, "pickup");
                }
            }

            s.group.alpha = machineZoom ? 0f : (filled ? 1f : 0.55f);
            s.group.interactable = !machineZoom;
            s.group.blocksRaycasts = !machineZoom;

            if (flash[i] > 0f) flash[i] -= Time.unscaledDeltaTime;

            if (slotSprite != null)
            {
                s.frame.color = Color.white;
            }
            else
            {
                Color border = selected ? accentColor : new Color(1f, 1f, 1f, filled ? 0.16f : 0.08f);
                if (flash[i] > 0f) border = Color.Lerp(border, Color.white, (flash[i] / 0.6f) * 0.8f);
                s.frame.color = border;
            }

            if (s.glow != null)
            {
                s.glow.enabled = selected;
                s.glow.color = glowSprite != null
                    ? Color.white
                    : new Color(accentColor.r, accentColor.g, accentColor.b, 0.45f);
            }

            Transform st = s.button.transform;
            Vector3 target = selected ? new Vector3(1.06f, 1.06f, 1.06f) : Vector3.one;
            st.localScale = Vector3.Lerp(st.localScale, target, Time.unscaledDeltaTime * 10f);

            if (s.number != null)
                s.number.color = selected ? accentColor : new Color(1f, 1f, 1f, filled ? 0.65f : 0.40f);
        }
    }

    // ItemNameCard: chỉ đọc trạng thái thực tế từ các hệ thống có sẵn.
    // Không lưu thêm thể tích, không tạo thêm Canvas hoặc HUD.
    private static string VesselName(SampleReceive sample)
    {
        return sample.CompareTag("SampleGasBottle") ? "Bình khí" : "Khay mẫu";
    }

    private static string SampleContents(SampleReceive sample)
    {
        if (!sample.HasSample) return "Trống";
        string amount = sample.currentVolumeMl < .01f ? "< 0.01" : sample.currentVolumeMl.ToString("0.##");
        return CardChemicalName(sample.substanceData, "Mẫu") + " · " + amount + " đv";
    }

    private static string StationLine(SampleReceive sample, string label)
    {
        return label + " · " + (sample != null ? SampleContents(sample) : "Chưa đặt lên bàn");
    }

    private bool SampleCard(PickupItem equipped, out string title, out string detail,
        out SubstanceData colour)
    {
        title = detail = "";
        colour = null;
        if (SelectedMachine() != null)
        {
            title = StationLine(TableSample(true), "Bình khí");
            detail = StationLine(TableSample(false), "Khay mẫu");
            return true;
        }

        SampleReceive sample = SinkMode ? BasinDish() : null;
        if (!sample && equipped) sample = equipped.GetComponentInChildren<SampleReceive>(true);
        if (!sample && !SinkMode && player != null && !player.isOnTable && !player.onEquipment &&
            equipped == null && viewCam != null)
        {
            Ray ray = viewCam.ViewportPointToRay(new Vector3(.5f, .5f, 0f));
            if (Physics.Raycast(ray, out RaycastHit hit, interact != null ? interact.interactRange : 3f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                sample = hit.collider.GetComponentInParent<SampleReceive>();
        }
        if (!sample) return false;
        title = VesselName(sample);
        detail = SampleContents(sample);
        if (sample.HasSample) colour = sample.substanceData;
        return true;
    }
    private void UpdateCard()
    {
        PickupItem equipped = Equipped();
        if (equipped != cardItem)
        {
            bool hadItem = cardItem != null;
            cardItem = equipped;
            cardTimer = equipped != null ? Mathf.Max(0f, cardHoldTime) : 0f;
            if (audio != null)
            {
                if (equipped != null) PlaySound(audio.PlaceItemSound, "equip");
                else if (hadItem) PlaySound(audio.ButtonClick, "drop");
            }
        }
        cardTimer = Mathf.Max(0f, cardTimer - Time.unscaledDeltaTime);

        // Khôi phục các tham chiếu nếu người dùng chỉnh sửa hierarchy cũ.
        if (!ResolveItemCardReferences()) return;

        bool atLab = player != null && (player.isOnTable || player.isOnDisplayRackSide);
        BottleController selected = atLab ? SelectedBottle() : null;
        if (selected != null && !selected.gameObject.activeInHierarchy) selected = null;
        BottleController heldBottle = equipped != null
            ? equipped.GetComponentInChildren<BottleController>(true) : null;
        PipetController heldPipet = equipped != null
            ? equipped.GetComponentInChildren<PipetController>(true) : null;
        BeakerController heldBeaker = equipped != null
            ? equipped.GetComponentInChildren<BeakerController>(true) : null;

        // Khi đang làm thí nghiệm, chai được chọn có ưu tiên cao nhất.
        // Khi đi lại, chỉ đọc vật phẩm thực sự đang được trang bị.
        BottleController bottle = selected != null ? selected : heldBottle;
        PipetController activePipet = heldPipet != null ? heldPipet : (atLab ? pipet : null);
        BeakerController selectedBeaker = atLab ? hudBeakerSelection : null;
        if (selectedBeaker != null && !selectedBeaker.gameObject.activeInHierarchy) selectedBeaker = null;
        BeakerController activeBeaker = heldBeaker != null ? heldBeaker
            : (selectedBeaker != null ? selectedBeaker : (atLab ? beaker : null));
        float pipetMl = PipetVolume(activePipet);
        float beakerMl = BeakerVolume(activeBeaker);
        SubstanceData pipetSub = pipetMl > 0f ? PipetSubstance(activePipet) : null;

        string name = "";
        string detail = "";
        SubstanceData swatch = null;
        bool chemistryContext = false;
        var info = new List<string>(3);

        bool sampleVisible = SampleCard(equipped, out name, out detail, out swatch);
        if (sampleVisible)
        {
            chemistryContext = true;
        }
        else if (bottle != null)
        {
            chemistryContext = true;
            swatch = bottle.Substance;
            name = CardChemicalName(swatch, "Chai hóa chất");
            // Stock labels use shortened names for the bottle and the inventory.
            if (swatch != null && bottle.TryGetComponent<PickupItem>(out var bottleItem) &&
                !string.IsNullOrWhiteSpace(bottleItem.itemName) &&
                (bottleItem.itemName.EndsWith("(" + swatch.Formula + ")") ||
                 (!string.IsNullOrEmpty(swatch.DisplayName) &&
                  bottleItem.itemName.EndsWith(swatch.DisplayName, System.StringComparison.OrdinalIgnoreCase))))
                name = bottleItem.itemName;
            info.Add("Chai: " + CardVolume(bottle.CurrentVolume));
        }
        else if (selectedBeaker != null || heldBeaker != null)
        {
            chemistryContext = true;
            name = CardBeakerName(activeBeaker, out swatch);
        }
        else if (heldPipet != null || (atLab && pipetMl > 0f))
        {
            chemistryContext = true;
            swatch = pipetSub;
            name = CardChemicalName(swatch, "Ống bơm");
        }
        else if (atLab && beakerMl > 0f)
        {
            chemistryContext = true;
            name = CardBeakerName(activeBeaker, out swatch);
        }

        if (chemistryContext && !sampleVisible)
        {
            if (activePipet != null)
            {
                // Nếu ống bơm chứa một chất khác, ghi rõ công thức để tránh nhầm.
                string pipetFormula = pipetSub != null && pipetSub != swatch
                    ? pipetSub.Formula + " " : "";
                info.Add("Ống: " + pipetFormula + CardVolume(pipetMl));
            }
            if (activeBeaker != null)
                info.Add("Cốc: " + CardVolume(beakerMl));
            detail = string.Join(" · ", info);
        }
        else if (!sampleVisible && equipped != null)
        {
            name = string.IsNullOrEmpty(equipped.itemName) ? "Vật phẩm" : equipped.itemName;
        }

        // Hóa chất: luôn hiện khi có đối tượng cần theo dõi. Vật phẩm thường:
        // giữ hiệu ứng hiện tạm thời cũ. Không ép ẩn số liệu khi zoom máy.
        cardOpen = !dormant && (chemistryContext ||
            (equipped != null && cardTimer > 0f && !machineZoom));
        if (cardOpen)
        {
            if (!cardRect.gameObject.activeSelf) cardRect.gameObject.SetActive(true);
            FillLiveCard(name, detail, swatch);
        }

        float targetY = cardOpen ? cardRestY : cardRect.rect.height + 26f;
        Vector2 p = cardRect.anchoredPosition;
        float blend = 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime);
        p.y = Mathf.Lerp(p.y, targetY, blend);
        cardRect.anchoredPosition = p;
        cardGroup.alpha = Mathf.Lerp(cardGroup.alpha, cardOpen ? 1f : 0f, blend);
        cardGroup.interactable = false;
        cardGroup.blocksRaycasts = false;
    }

    private bool ResolveItemCardReferences()
    {
        if (cardRect == null && canvas != null)
        {
            Transform found = canvas.transform.Find("Root/MainHud/ItemNameCard");
            cardRect = found as RectTransform;
            if (cardRect != null) cardRestY = cardRect.anchoredPosition.y;
        }
        if (cardRect == null) return false;
        if (cardGroup == null) cardGroup = cardRect.GetComponent<CanvasGroup>();
        if (cardName == null)
        {
            Transform n = cardRect.Find("Name");
            if (n != null) cardName = n.GetComponentInChildren<Text>(true);
        }
        if (cardFormula == null)
        {
            Transform f = cardRect.Find("Formula");
            if (f != null) cardFormula = f.GetComponentInChildren<Text>(true);
        }
        if (cardSwatch == null)
        {
            Transform s = cardRect.Find("Swatch");
            if (s != null) cardSwatch = s.GetComponent<Image>();
        }
        return cardGroup != null;
    }

    private static string CardVolume(float ml)
    {
        return Mathf.Max(0f, ml).ToString("0.##") + " ml";
    }

    private static string CardChemicalName(SubstanceData sub, string fallback)
    {
        if (sub == null) return fallback;
        string label = sub.DisplayName;
        string formula = sub.Formula;
        if (string.IsNullOrEmpty(label)) return string.IsNullOrEmpty(formula) ? fallback : formula;
        if (string.IsNullOrEmpty(formula) || label == formula) return label;
        return label + " (" + formula + ")";
    }

    private string CardBeakerName(BeakerController target, out SubstanceData swatch)
    {
        swatch = null;
        if (target == null) return "Cốc";
        // Cùng lookup đã có trong HUD; tương thích cả BeakerController cũ
        // và bản bổ sung dữ liệu nhiệm vụ, không cần chỉnh script hóa học.
        if (fBeakerVolumes == null)
            fBeakerVolumes = typeof(BeakerController).GetField("substanceVolumes",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        var volumes = fBeakerVolumes != null
            ? fBeakerVolumes.GetValue(target) as Dictionary<SubstanceData, float> : null;
        if (volumes == null) return "Cốc pha chế";
        var formulas = new List<string>();
        foreach (var kv in volumes)
        {
            if (kv.Key == null || kv.Value <= 0f) continue;
            swatch = kv.Key;
            formulas.Add(string.IsNullOrEmpty(kv.Key.Formula) ? kv.Key.DisplayName : kv.Key.Formula);
        }
        if (formulas.Count == 0) return "Cốc trống";
        if (formulas.Count == 1) return CardChemicalName(swatch, "Cốc pha chế");
        swatch = null; // Hỗn hợp không có một màu chất duy nhất.
        formulas.Sort(StringComparer.Ordinal);
        int more = Mathf.Max(0, formulas.Count - 3);
        if (more > 0) formulas.RemoveRange(3, more);
        return "Cốc: " + string.Join(" + ", formulas) + (more > 0 ? " + " + more + " chất" : "");
    }

    private void FillLiveCard(string name, string detail, SubstanceData sub)
    {
        bool hasDetail = !string.IsNullOrEmpty(detail);
        if (cardName != null)
        {
            if (cardName.font == null) cardName.font = uiFont != null ? uiFont : GetUiFont();
            if (cardName.text != name) cardName.text = name;
            cardName.alignment = hasDetail ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
            cardName.resizeTextForBestFit = true;
            cardName.resizeTextMinSize = Mathf.Max(1, Mathf.Min(12, cardName.fontSize));
            cardName.resizeTextMaxSize = Mathf.Max(1, cardName.fontSize);
        }
        if (cardFormula != null)
        {
            if (cardFormula.font == null) cardFormula.font = uiFont != null ? uiFont : GetUiFont();
            if (cardFormula.text != detail) cardFormula.text = detail;
            if (cardFormula.gameObject.activeSelf != hasDetail) cardFormula.gameObject.SetActive(hasDetail);
            cardFormula.resizeTextForBestFit = true;
            cardFormula.resizeTextMinSize = Mathf.Max(1, Mathf.Min(10, cardFormula.fontSize));
            cardFormula.resizeTextMaxSize = Mathf.Max(1, cardFormula.fontSize);
            cardFormula.horizontalOverflow = HorizontalWrapMode.Wrap;
        }
        if (cardSwatch != null)
        {
            bool showSwatch = sub != null;
            if (cardSwatch.gameObject.activeSelf != showSwatch) cardSwatch.gameObject.SetActive(showSwatch);
            cardSwatch.enabled = showSwatch;
            if (showSwatch)
                cardSwatch.color = sub.isColorless ? new Color(0.80f, 0.88f, 0.96f) : sub.color;
        }
    }

    // The camera all screen-point raycasts go through.
    private Camera ResolveActiveCamera()
    {
        bool seated = player != null && (player.isOnTable || player.isOnDisplayRackSide);
        if (seated)
        {
            if (Camera.current != null) return Camera.current;
            Camera rendering = null;
            foreach (Camera c in Camera.allCameras)
            {
                if (c == null || !c.isActiveAndEnabled || c.targetTexture != null) continue;
                if (rendering == null || (c.depth >= rendering.depth)) rendering = c;
            }
            if (rendering != null) return rendering;
        }
        if (player != null)
        {
            FieldInfo fCam = typeof(PlayerController).GetField("cam",
                BindingFlags.Instance | BindingFlags.Public);
            if (fCam != null && fCam.GetValue(player) is Camera pc && pc != null) return pc;
        }
        return Camera.main;
    }

    private void UpdateIndicator()
    {
        viewCam = ResolveActiveCamera();
        if (player != null && player.isOnTable)
        {
            indicatorAlpha = Mathf.MoveTowards(indicatorAlpha, 0f, Time.unscaledDeltaTime * 8f);
            if (indicatorGroup != null) indicatorGroup.alpha = indicatorAlpha;
            if (indicatorName != null) indicatorName.text = "";
            if (indicatorInfo != null) indicatorInfo.text = "";
            if (keycapImage != null) keycapImage.gameObject.SetActive(false);
            if (badgeImage != null) badgeImage.gameObject.SetActive(false);
            inspectComponent = null;
            UpdateHoverOutline(null);
            return;
        }

        if (viewCam == null)
        {
            indicatorAlpha = 0f;
            if (indicatorGroup != null) indicatorGroup.alpha = 0f;
            UpdateHoverOutline(null);
            return;
        }

        float range = interact != null ? interact.interactRange : 3f;
        PickupItem target = null;
        string inspectName = null;
        string inspectInfo = null;
        inspectComponent = null;
        Ray ray = viewCam.ViewportPointToRay(new Vector2(0.5f, 0.5f));
        RaycastHit hit;
        if (Physics.Raycast(ray, out hit, range))
        {
            target = hit.collider != null ? hit.collider.GetComponent<PickupItem>() : null;
            if (target == null && hit.collider != null)
                InspectTarget(hit.collider, ref inspectName, ref inspectInfo);
        }
        if (target != null) inspectComponent = target;

        bool touch = IsTouchDevice;
        bool showPickup = target != null;
        bool showInspect = !showPickup && inspectName != null;
        if (indicatorName != null)
        {
            if (showPickup)
            {
                SubstanceData sub = SubstanceOf(target);
                string name = sub != null ? sub.DisplayName : target.itemName;
                var pickedSample = target.GetComponentInChildren<SampleReceive>(true);
                if (pickedSample != null) name = VesselName(pickedSample);
                BottleController bottle = target.GetComponent<BottleController>();
                if (bottle != null && bottle.CurrentVolume > 0.01f)
                    name += "  -  " + VolumeInfo(bottle.CurrentVolume);
                indicatorName.text = string.IsNullOrEmpty(name) ? "Pick up" : name;
            }
            else if (showInspect)
            {
                indicatorName.text = inspectName;
            }
        }
        if (indicatorInfo != null)
            indicatorInfo.text = showInspect ? inspectInfo : "";
        if (keycapImage != null)
            keycapImage.gameObject.SetActive(showPickup && !touch);
        if (badgeImage != null)
            badgeImage.gameObject.SetActive(showPickup && touch);
        indicatorAlpha = Mathf.MoveTowards(
            indicatorAlpha, (showPickup || showInspect) ? 1f : 0f, Time.unscaledDeltaTime * 8f);
        if (indicatorGroup != null) indicatorGroup.alpha = indicatorAlpha;
        bool isTableBottle = player != null && player.isOnTable && inspectComponent != null
            && inspectComponent.GetComponentInParent<BottleController>() != null;
        UpdateHoverOutline(isTableBottle ? null : inspectComponent);
    }

    private void InspectTarget(Collider collider, ref string name, ref string info)
    {
        inspectComponent = null;
        if (collider == null) return;
        BottleController bottle = collider.GetComponentInParent<BottleController>();
        if (bottle != null)
        {
            inspectComponent = bottle;
            SubstanceData sub = bottle.Substance;
            name = sub != null ? sub.DisplayName : "Bottle";
            info = sub != null ? VolumeInfo(bottle.CurrentVolume) : "";
            return;
        }
        BeakerController beaker = collider.GetComponentInParent<BeakerController>();
        if (beaker != null)
        {
            inspectComponent = beaker;
            name = "Beaker";
            info = VolumeInfo(BeakerVolume(beaker));
            return;
        }
        PipetController pipet = collider.GetComponentInParent<PipetController>();
        if (pipet != null)
        {
            inspectComponent = pipet;
            SubstanceData held = PipetSubstance(pipet);
            name = held != null ? held.DisplayName : "Pipet";
            info = held != null ? VolumeInfo(PipetVolume(pipet)) : "empty";
        }
    }

    // Existing read-only reflection bridge: supports either field visibility.
    private SubstanceData PipetSubstance(PipetController pipet)
    {
        if (pipet == null) return null;
        if (fPipetSubstance == null)
            fPipetSubstance = typeof(PipetController).GetField("heldSubstance",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return fPipetSubstance != null ? fPipetSubstance.GetValue(pipet) as SubstanceData : null;
    }

    private float PipetVolume(PipetController pipet)
    {
        if (pipet == null) return 0f;
        if (fPipetVolume == null)
            fPipetVolume = typeof(PipetController).GetField("heldVolumeMl",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (fPipetVolume != null)
        {
            object v = fPipetVolume.GetValue(pipet);
            if (v is float) return (float)v;
        }
        return 0f;
    }

    private static string VolumeInfo(float volumeMl)
    {
        if (volumeMl <= 0.01f) return "empty";
        return Mathf.RoundToInt(volumeMl) + " ml";
    }

    private float BeakerVolume(BeakerController beaker)
    {
        if (beaker == null) return 0f;
        if (fBeakerVolume == null)
            fBeakerVolume = typeof(BeakerController).GetField("currentVolumeMl",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (fBeakerVolume != null)
        {
            object v = fBeakerVolume.GetValue(beaker);
            if (v is float) return (float)v;
        }
        return 0f;
    }

    private void UpdateDropButton()
    {
        bool show = IsTouchDevice && Equipped() != null && !machineZoom;
        dropAlpha = Mathf.MoveTowards(dropAlpha, show ? 1f : 0f, Time.unscaledDeltaTime * 8f);
        if (dropGroup == null) return;
        dropGroup.alpha = dropAlpha;
        bool on = dropAlpha > 0.5f;
        dropGroup.interactable = on;
        dropGroup.blocksRaycasts = on;

        if (dropRect == null) return;

        Vector2 p = dropRect.anchoredPosition;
        p.y = Mathf.Lerp(-(dropRect.sizeDelta.y + 20f), dropRestY, dropAlpha);
        dropRect.anchoredPosition = p;
    }

    private bool CanMoveLeft(bool? cam1, bool? cam2, bool? display, bool? equipment)
    {
        if (player == null) return false;
        if (equipment == true) return true;
        if (cam1 == true) return true;
        if (cam2 == true) return true;
        if (display == true) return false;
        return !player.isOnDisplayRackSide;
    }

    private bool CanMoveRight(bool? cam1, bool? cam2, bool? display, bool? equipment)
    {
        if (player == null) return false;
        if (equipment == true) return false;
        if (cam1 == true) return true;
        if (display == true) return true;
        if (cam2 == true) return false;
        return !player.isOnDisplayRackSide;
    }

    private void UpdateSideButtons(bool shown, bool leftAvailable, bool rightAvailable)
    {
        if (arrowLeftRect != null) arrowLeftRect.gameObject.SetActive(shown && leftAvailable);
        if (arrowRightRect != null) arrowRightRect.gameObject.SetActive(shown && rightAvailable);
    }

    public void OnSideArrowClicked(bool left)
    {
        if (player == null || !player.isOnTable) return;
        PlaySound(audio.ButtonClick, "arrow");

        bool? cam1 = null, cam2 = null, display = null, equipment = null;
        ReadCamState(ref cam1, ref cam2, ref display, ref equipment);

        if (left)
        {
            if (equipment == true) player.SwitchToCamTable2();
            else if (cam1 == true) player.SwitchToCamDisplayStand();
            else if (cam2 == true) player.SwitchToCamTable1();
            else if (player.isOnDisplayRackSide) { /* no left move from the rack */ }
            else player.SwitchToCamTable1();
        }
        else
        {
            if (equipment == true) { /* machine zoom: LEFT is the way back */ }
            else if (cam1 == true) player.SwitchToCamTable2();
            else if (display == true || player.isOnDisplayRackSide) player.SwitchToCamTable1();
            else player.SwitchToCamTable2();
        }
    }

    private void ReadCamState(ref bool? cam1, ref bool? cam2, ref bool? display, ref bool? equipment)
    {
        if (player == null) return;
        if (fOnCam1 == null)
        {
            Type t = typeof(PlayerController);
            const BindingFlags anyVisibility = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            fOnCam1 = t.GetField("onCam1", anyVisibility);
            fOnCam2 = t.GetField("onCam2", anyVisibility);
            fOnDisplay = t.GetField("onDisplay", anyVisibility);
            fOnEquipment = t.GetField("onEquipment", anyVisibility);
        }
        object v1 = fOnCam1 != null ? fOnCam1.GetValue(player) : null;
        object v2 = fOnCam2 != null ? fOnCam2.GetValue(player) : null;
        object v3 = fOnDisplay != null ? fOnDisplay.GetValue(player) : null;
        object v4 = fOnEquipment != null ? fOnEquipment.GetValue(player) : null;
        if (v1 is bool b1) cam1 = b1;
        if (v2 is bool b2) cam2 = b2;
        if (v3 is bool b3) display = b3;
        if (v4 is bool b4) equipment = b4;
    }

    private void SyncCrosshairToTableState(bool onTable)
    {
        if (!hideCrosshairAtTable || player == null) return;
        if (crosshair == null)
        {
            if (Time.unscaledTime < nextCrosshairFind) return;
            nextCrosshairFind = Time.unscaledTime + 1f;

            FieldInfo fCross = typeof(PlayerController).GetField("crosshair",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            crosshair = fCross != null
                ? fCross.GetValue(player) as GameObject
                : null;
            if (crosshair == null) crosshair = GameObject.Find("CrossHair");
            if (crosshair == null) crosshair = FindCrosshairByFuzzyName();
            if (crosshair == null) return;
        }
        bool want = !onTable;
        if (crosshair.activeSelf != want) crosshair.SetActive(want);
    }
    private float nextCrosshairFind;

    private GameObject FindCrosshairByFuzzyName()
    {
        GameObject found = null;
        foreach (GameObject rootGo in gameObject.scene.GetRootGameObjects())
        {
            foreach (Transform t in rootGo.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.IndexOf("crosshair", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    found = t.gameObject;
                    break;
                }
            }
            if (found != null) break;
        }
        if (found != null)
            Debug.Log("[ChemistryHUD] Crosshair found by name search: '" +
                found.name + "'. (If that is wrong, drag the real one into the " +
                "ChemistryHUD 'Crosshair' field.)");
        return found;
    }

    private void UpdateHints()
    {
        if (hintText == null || !showKeyHints) return;

        if (IsTouchDevice)
        {
            if (lastHint != "")
            {
                lastHint = "";
                hintText.text = "";
            }
            return;
        }

        string hint = string.IsNullOrEmpty(pcKeyHints) ? "" : pcKeyHints;
        if (hint != lastHint)
        {
            lastHint = hint;
            hintText.text = hint;
        }
    }

    private void UpdateToast()
    {
        if (toastGroup == null) return;
        if (toastTimer > 0f) toastTimer -= Time.unscaledDeltaTime;
        toastGroup.alpha = Mathf.MoveTowards(
            toastGroup.alpha, toastTimer > 0f ? 1f : 0f, Time.unscaledDeltaTime * 6f);
    }

    private void ShowTextToast(string message)
    {
        if (toastGroup == null) return;
        if (toastText != null) toastText.text = message;
        toastTimer = 2f;
    }

    private void ShowReactionToast()
    {
        if (toastGroup == null) return;

        string equation = null;
        try { equation = FindReactionEquation(); }
        catch (Exception) { /* reflection failed somewhere - plain toast */ }

        if (toastText != null)
            toastText.text = string.IsNullOrEmpty(equation) ? "Reaction!" : equation;
        toastTimer = 4.5f;
        PlaySound(audio.PlayMixSound, "reaction");
    }

    private string FindReactionEquation()
    {
        ReactionDatabase db = ReactionDatabase.Load();
        if (db == null || db.reactions == null || db.reactions.Count == 0) return null;

        if (fBeakerVolumes == null)
            fBeakerVolumes = typeof(BeakerController).GetField("substanceVolumes",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (fBeakerCondition == null)
            fBeakerCondition = typeof(BeakerController).GetField("currentCondition",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (fBeakerVolumes == null || fBeakerCondition == null) return null;

        foreach (BeakerController beaker in FindObjectsByType<BeakerController>())
        {
            if (beaker == null) continue;
            Dictionary<SubstanceData, float> volumes =
                fBeakerVolumes.GetValue(beaker) as Dictionary<SubstanceData, float>;
            object raw = fBeakerCondition.GetValue(beaker);
            if (volumes == null || volumes.Count == 0 || !(raw is ReactionCondition)) continue;

            List<ReactionData> matches = db.GetMatches(volumes.Keys, (ReactionCondition)raw);
            if (matches != null && matches.Count > 0) return matches[0].Equation;
        }
        return null;
    }
    #endregion


    // ---- Outline ----

    [Tooltip("Legacy outline width: 0.04 = approximately 2 render pixels.")]
    [Range(0.02f, 0.10f)]
    public float outlineWidth = 0.04f;

    [Tooltip("Flat outline color (not emission).")]
    public Color outlineColor = new Color(0.35f, 0.95f, 0.55f, 1f);

    private Material glassOutlineMask;
    private Material glassOutlineRim;
    private MaterialPropertyBlock[] glassOutlineOffsets;
    private bool glassOutlineWarning;
    private readonly List<MeshRenderer> glassOutlineRenderers = new List<MeshRenderer>();
    private readonly HashSet<MeshRenderer> glassOutlineSeen = new HashSet<MeshRenderer>();
    private static readonly int GlassOffsetId = Shader.PropertyToID("_OffsetPixels");
    private static readonly int GlassColorId = Shader.PropertyToID("_Color");
    private static readonly Vector2[] GlassDirections =
    {
        Vector2.right, Vector2.left, Vector2.up, Vector2.down,
        new Vector2(1, 1).normalized, new Vector2(-1, 1).normalized,
        new Vector2(1, -1).normalized, new Vector2(-1, -1).normalized
    };

    // These methods retain the existing HUD selection API. The HUD owns
    // hoverOutlined, outlinedBottle and outlinedBeaker in ChemistryHUD.cs.
    private void OutlineBottle(BottleController bottle, bool on)
    {
        if (on) outlinedBottle = bottle;
        else if (outlinedBottle == bottle) outlinedBottle = null;
    }

    private void OutlineBeaker(Component beaker, bool on)
    {
        if (on) outlinedBeaker = beaker;
        else if (outlinedBeaker == beaker) outlinedBeaker = null;
    }

    private void UpdateHoverOutline(Component target)
    {
        hoverOutlined = target;
    }

    private void SyncOutlineToSelection()
    {
        outlinedBottle = SelectedBottle();
    }

    // Called by the existing HUD builder. There are no UI bracket objects
    // in the new implementation; keep this hook for source compatibility.
    private void BuildBracketOutline(Transform parent) { }

    private bool EnsureGlassOutlineMaterials()
    {
        if (glassOutlineMask != null && glassOutlineRim != null) return true;
        // Shader assets live in Resources so they are available in builds.
        Shader mask = Resources.Load<Shader>("ChemistryHUD/GlassOutlineMask");
        Shader rim = Resources.Load<Shader>("ChemistryHUD/GlassOutlineRim");
        if (mask == null || rim == null || !mask.isSupported || !rim.isSupported)
        {
            if (!glassOutlineWarning)
            {
                Debug.LogWarning("ChemistryHUD: Glass outline shaders missing or unsupported. Outline disabled; no fill fallback.", this);
                glassOutlineWarning = true;
            }
            return false;
        }
        glassOutlineMask = new Material(mask) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3100 };
        glassOutlineRim = new Material(rim) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3101 };
        glassOutlineOffsets = new MaterialPropertyBlock[GlassDirections.Length];
        for (int i = 0; i < glassOutlineOffsets.Length; i++)
            glassOutlineOffsets[i] = new MaterialPropertyBlock();
        return true;
    }

    // Retain the old method name so the main HUD needs only to move its call
    // after UpdateIndicator(). Draw submissions last for one frame only.
    private void UpdateBracketOutline()
    {
        if (dormant || viewCam == null || !viewCam.isActiveAndEnabled) return;
        if (hoverOutlined == null && outlinedBottle == null && outlinedBeaker == null) return;
        if (!EnsureGlassOutlineMaterials()) return;

        float pixels = Mathf.Clamp(outlineWidth * 50f, 1f, 5f);
        for (int i = 0; i < GlassDirections.Length; i++)
        {
            Vector2 offset = GlassDirections[i] * pixels;
            glassOutlineOffsets[i].SetVector(GlassOffsetId, new Vector4(offset.x, offset.y, 0, 0));
            glassOutlineOffsets[i].SetColor(GlassColorId, outlineColor);
        }

        glassOutlineSeen.Clear();
        DrawGlassOutlineTarget(hoverOutlined);
        DrawGlassOutlineTarget(outlinedBottle);
        DrawGlassOutlineTarget(outlinedBeaker);
    }

    private void DrawGlassOutlineTarget(Component target)
    {
        if (target == null || !target.gameObject.activeInHierarchy) return;
        // Deduplicate overlapping targets. No particle renderers, labels using
        // UI graphics, disabled geometry, or spawned shell GameObjects.
        target.GetComponentsInChildren<MeshRenderer>(false, glassOutlineRenderers);
        foreach (MeshRenderer renderer in glassOutlineRenderers)
        {
            if (renderer == null || !renderer.enabled || renderer.forceRenderingOff) continue;
            if ((viewCam.cullingMask & (1 << renderer.gameObject.layer)) == 0) continue;
            if (!glassOutlineSeen.Add(renderer)) continue;
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null) continue;

            Matrix4x4 matrix = renderer.localToWorldMatrix;
            var maskParams = new RenderParams(glassOutlineMask)
            {
                camera = viewCam, layer = renderer.gameObject.layer,
                worldBounds = renderer.bounds, shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false, lightProbeUsage = LightProbeUsage.Off,
                reflectionProbeUsage = ReflectionProbeUsage.Off
            };
            var rimParams = maskParams;
            rimParams.material = glassOutlineRim;
            // Queue 3100 masks ALL selected submeshes before queue 3101 rims.
            // No mesh duplication, material swapping, or transform scaling.
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                Graphics.RenderMesh(maskParams, mesh, sub, matrix);
                for (int i = 0; i < glassOutlineOffsets.Length; i++)
                {
                    rimParams.matProps = glassOutlineOffsets[i];
                    Graphics.RenderMesh(rimParams, mesh, sub, matrix);
                }
            }
        }
    }

    // Call from the existing ChemistryHUD.OnDisable().
    private void ReleaseGlassOutlineMaterials()
    {
        if (glassOutlineMask != null) Destroy(glassOutlineMask);
        if (glassOutlineRim != null) Destroy(glassOutlineRim);
        glassOutlineMask = null;
        glassOutlineRim = null;
        glassOutlineOffsets = null;
        glassOutlineSeen.Clear();
        glassOutlineRenderers.Clear();
        hoverOutlined = null;
    }
}
