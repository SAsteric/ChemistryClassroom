using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

// ChemistryHUD (partial) - building the UI hierarchy: BuildUiNow and the core
// Build* methods (slots, card, indicator, drop, hints, toast).

public partial class ChemistryHUD : MonoBehaviour
{
    #region Building the UI hierarchy

    /// Creates the whole UI hierarchy under this object. Works in the editor
    /// (the Chemistry > HUD menu and the context menu) and at runtime (the
    /// fallback when the component was added by hand). Positions are the
    /// DEFAULTS; afterwards every part is a real scene object that can be
    /// moved in the scene view.
    [ContextMenu("Build UI (create the hierarchy)")]
    public void BuildUiNow() { BuildUiNow(true); }

    public void BuildUiNow(bool registerUndo)
    {
        if (canvas != null) return;   // already built

        slots.Clear();
        LoadCustomSprites();
        uiFont = GetUiFont();
        if (uiFont == null && Application.isPlaying)
            Debug.LogWarning("[ChemistryHUD] No builtin font found, HUD text will be missing.");

        Vector3 ls = transform.lossyScale;
        if (ls.x != 1f || ls.y != 1f || ls.z != 1f)
            Debug.LogWarning("[ChemistryHUD] The object carrying the HUD is scaled (" + ls +
                ") - the UI can render distorted. Keep the HUD on an unscaled object " +
                "(the menu item creates exactly that).");

        // Everything lives under a HUDCanvas child of THIS object, so the
        // whole HUD moves, duplicates, prefabs and hides as one unit.
        GameObject canvasGO = new GameObject("HUDCanvas");
        canvasGO.transform.SetParent(transform, false);
        canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = canvasSortOrder;   // 500 = above the team's windows (400)

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGO.AddComponent<GraphicRaycaster>();

        // Event system only at runtime: in the editor the scene keeps
        // whatever event system the team already set up. The module must
        // match the project's ACTIVE input backend (compile symbols, not
        // package presence) - a mismatched module = every UI click dead.
        if (Application.isPlaying && EventSystem.current == null)
        {
            GameObject esGO = new GameObject("EventSystem");
            esGO.AddComponent<EventSystem>();
            AddModuleForActiveInputBackend(esGO);
        }
        else if (Application.isPlaying)
        {
            FixEventSystemModule(EventSystem.current != null ? EventSystem.current.gameObject : null);
        }

        GameObject rootGO = new GameObject("Root");
        root = rootGO.AddComponent<RectTransform>();
        root.SetParent(canvasGO.transform, false);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;
        rootGroup = rootGO.AddComponent<CanvasGroup>();
        rootGroup.alpha = 0f;   // Update fades it in; nothing flashes on load

        // Main HUD layer: fades out as one unit while the player sits at
        // the lab table. The toast and the side arrows stay OUTSIDE it so
        // they keep working there.
        GameObject mainGo = new GameObject("MainHud");
        RectTransform mainRect = mainGo.AddComponent<RectTransform>();
        mainRect.SetParent(rootGO.transform, false);
        mainRect.anchorMin = Vector2.zero;
        mainRect.anchorMax = Vector2.one;
        mainRect.offsetMin = Vector2.zero;
        mainRect.offsetMax = Vector2.one;
        mainGroup = mainGo.AddComponent<CanvasGroup>();

        BuildSlots(mainRect);
        BuildCard(mainRect);
        BuildIndicator(mainRect);
        BuildDropButton(mainRect);
        BuildHints(mainRect);
        BuildToast(root);
        BuildSideSwitch(root);
        BuildConditionPanel(root);
        BuildTablePanel(root);   // the compact card IS the input + HÚT/BƠM group now
        BuildPickupPopup(root);
        BuildBracketOutline(root);

#if UNITY_EDITOR
        if (registerUndo && !Application.isPlaying)
        {
            RegisterTreeForUndo(canvasGO.transform);
            EditorUtility.SetDirty(this);   // the serialized references save with the scene
        }
#endif
    }

    /// Deletes the current hierarchy and builds a fresh one with the default
    /// layout (settings on this component are kept). Use after deleting the
    /// HUDCanvas by accident, or to undo layout experiments.
    [ContextMenu("Rebuild UI (recreate the hierarchy)")]
    public void RebuildUiNow()
    {
        if (canvas != null)
        {
#if UNITY_EDITOR
            if (Application.isPlaying) Destroy(canvas.gameObject);
            else Undo.DestroyObjectImmediate(canvas.gameObject);
#else
            Destroy(canvas.gameObject);
#endif
        }
    canvas = null;
    BuildUiNow();
    if (Application.isPlaying)
    {
        RefreshBuiltVisuals();
        WireAllButtons();
        CaptureRestPositions();
    }
}

    // The card and the drop button are BUILT at their open/shown positions
    // so the editor shows exactly where they appear; Play snaps them off
    // screen until they are needed, and the animations slide them back to
    // the positions saved in the scene.
    private void CaptureRestPositions()
    {
        if (cardRect != null)
        {
            cardRestY = cardRect.anchoredPosition.y;
            cardRect.anchoredPosition = new Vector2(
                cardRect.anchoredPosition.x, cardRect.sizeDelta.y + 26f);   // hidden above the edge
        }
        if (cardGroup != null) cardGroup.alpha = 0f;
        if (dropRect != null)
        {
            dropRestY = dropRect.anchoredPosition.y;
            dropRect.anchoredPosition = new Vector2(
                dropRect.anchoredPosition.x, -(dropRect.sizeDelta.y + 20f));   // hidden below the edge
        }
        if (dropGroup != null)
        {
            dropGroup.alpha = 0f;
            dropGroup.interactable = false;
            dropGroup.blocksRaycasts = false;
        }
    }

    // Re-applies fonts, sprites and palette colors to the existing
    // hierarchy. Needed at startup because Unity cannot save the built-in
    // font or the procedurally generated sprites into the scene file - after
    // a project reload the editor shows them as empty until this runs. Also
    // picks up custom sprites assigned after the hierarchy was built.
    private void RefreshBuiltVisuals()
    {
        if (canvas == null) return;
        LoadCustomSprites();
        if (uiFont == null) uiFont = GetUiFont();

        for (int i = 0; i < slots.Count; i++)
        {
            SlotUi s = slots[i];
            if (s == null) continue;
            if (s.frame != null)
            {
                ApplySprite(s.frame, slotSprite, RoundedSprite(12), new Color(1f, 1f, 1f, 0.08f));
                s.frame.raycastTarget = true;   // it is the Button's target graphic
            }
            if (s.fill != null)
                ApplySprite(s.fill, slotFillSprite, RoundedSprite(10), new Color(0.04f, 0.06f, 0.08f, 0.62f));
            if (s.glow != null)
                ApplySprite(s.glow, glowSprite, GlowSprite(), new Color(1f, 1f, 1f, 0f));
        }
        if (cardBg != null)
            ApplySprite(cardBg, cardSprite, RoundedSprite(16), new Color(0.03f, 0.05f, 0.07f, 0.72f));
        if (cardBar != null)
        {
            cardBar.sprite = RoundedSprite(2);
            cardBar.type = Image.Type.Sliced;
            cardBar.color = accentColor;
        }
        if (cardSwatch != null && cardSwatch.sprite == null) cardSwatch.sprite = CircleSprite();
        if (keycapImage != null)
            ApplySprite(keycapImage, keycapSprite, RoundedSprite(8), new Color(0.97f, 0.97f, 0.97f, 0.96f));
        if (badgeImage != null)
            ApplySprite(badgeImage, pickupBadgeSprite, RoundedSprite(10),
                new Color(accentColor.r, accentColor.g, accentColor.b, 0.95f));
            if (dropImage != null)
    {
        ApplySprite(dropImage, dropButtonSprite, RoundedSprite(14),
            new Color(dangerColor.r, dangerColor.g, dangerColor.b, 0.88f));
        dropImage.raycastTarget = true;   // ApplySprite turns it off; DROP needs it
    }
        if (toastBg != null)
            ApplySprite(toastBg, null, RoundedSprite(12), new Color(0.05f, 0.09f, 0.08f, 0.80f));
        if (arrowLeftImage != null)
            ApplySprite(arrowLeftImage, arrowSpriteLeft, ArrowSprite(true), Color.white);
        if (arrowRightImage != null)
            ApplySprite(arrowRightImage, arrowSpriteRight, ArrowSprite(false), Color.white);

        // One pass fixes every text whose font was lost with the scene save.
        if (uiFont != null)
            foreach (Text txt in canvas.GetComponentsInChildren<Text>(true))
                if (txt != null && txt.font == null) txt.font = uiFont;
        RefreshExtraPanelSprites();
    }
    private void RefreshExtraPanelSprites()
    {
        // 1. Nền 2 nút mũi tên SideSwitch
        RestoreRounded(arrowLeftRect, 24);
        RestoreRounded(arrowRightRect, 24);

        // 2. TablePanel (AmountInput, HÚT, BƠM)
        if (amountInput != null) RestoreRounded(amountInput.transform, 10);
        if (suckButtonImage != null) { suckButtonImage.sprite = RoundedSprite(12); suckButtonImage.type = Image.Type.Sliced; }
        if (pourButtonImage != null) { pourButtonImage.sprite = RoundedSprite(12); pourButtonImage.type = Image.Type.Sliced; }

        // 3. PickupPopup (nền card + 2 nút)
        RestoreRounded(pickupPopupRect, 14);
        RestoreRounded(pickupConfirmRect, 12);
        RestoreRounded(pickupCancelRect, 12);

        // 4. ConditionPanel (nền + icon 3 nút)
        if (conditionPanelRect != null)
        {
            RefreshConditionButton("BtnHeat", heatSprite);
            RefreshConditionButton("BtnElectrolysis", electrolysisSprite);
            RefreshConditionButton("BtnStir", stirSprite);
        }
    }

    private void RestoreRounded(Transform target, int radius)
    {
        if (target == null) return;
        Image img = target.GetComponent<Image>();
        if (img != null)
        {
            img.sprite = RoundedSprite(radius);
            img.type = Image.Type.Sliced;
        }
    }

    private void RefreshConditionButton(string btnName, Sprite customIcon)
    {
        Transform btn = conditionPanelRect.Find(btnName);
        if (btn == null) return;
        RestoreRounded(btn, 12);

        // Tìm GameObject con chứa icon (đổi "Icon" nếu trong BuildConditionButton bạn đặt tên khác)
        Transform iconTf = btn.Find("Icon");
        if (iconTf != null)
        {
            Image iconImg = iconTf.GetComponent<Image>();
            if (iconImg != null)
                iconImg.sprite = customIcon != null ? customIcon : ConditionIconSprite(btnName);
        }
    }
    // Right-click the component header > Reset Layout To Defaults: puts
    // every part back at its shipped position. In the editor the new
    // positions save with the scene; in Play mode it is a preview only.
    [ContextMenu("Reset Layout To Defaults")]
    private void ResetLayout()
    {
        if (canvas == null)
        {
            Debug.LogWarning("[ChemistryHUD] No UI built yet - use Build UI first.");
            return;
        }

        for (int i = 0; i < slots.Count; i++)
            if (slots[i] != null && slots[i].rect != null)
                slots[i].rect.anchoredPosition = new Vector2((i - 1) * 98f, 12f);
        if (cardRect != null) cardRect.anchoredPosition = new Vector2(0f, -14f);
        if (indicatorRect != null) indicatorRect.anchoredPosition = new Vector2(0f, -66f);
        if (keycapImage != null) keycapImage.rectTransform.anchoredPosition = new Vector2(0f, -16f);
        if (badgeImage != null) badgeImage.rectTransform.anchoredPosition = new Vector2(0f, -16f);
        if (dropRect != null) dropRect.anchoredPosition = new Vector2(-20f, 20f);
        if (arrowLeftRect != null) arrowLeftRect.anchoredPosition = new Vector2(40f, 0f);
        if (arrowRightRect != null) arrowRightRect.anchoredPosition = new Vector2(-40f, 0f);
        if (hintText != null)
        {
            RectTransform rt = hintText.transform as RectTransform;
            if (rt != null) rt.anchoredPosition = new Vector2(16f, 16f);
        }
        if (Application.isPlaying) CaptureRestPositions();   // animations follow the new positions
        Debug.Log("[ChemistryHUD] Layout reset to the defaults.");
    }

#if UNITY_EDITOR
    // Registers every created object so one Ctrl+Z removes (and one redo
    // restores) the whole hierarchy. The menu collapses the group into a
    // single undo step.
    private static void RegisterTreeForUndo(Transform t)
    {
        Undo.RegisterCreatedObjectUndo(t.gameObject, "Build Chemistry HUD");
        for (int i = 0; i < t.childCount; i++) RegisterTreeForUndo(t.GetChild(i));
    }
#endif

    private void BuildSlots(Transform parent)
    {
        // Three 84px slots, 14px gaps, sitting just above the screen bottom.
        // Their top edge (96px) stays below the lab station's walk-up prompt
        // (which starts at 96px) so the two never overlap.
        for (int i = 0; i < 3; i++)
        {
            GameObject go = new GameObject("Slot" + (i + 1));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2((i - 1) * 98f, 12f);
            rt.sizeDelta = new Vector2(84f, 84f);

            SlotUi s = new SlotUi();
            s.rect = rt;
            s.group = go.AddComponent<CanvasGroup>();

            // Border frame - the image this script recolors.
            GameObject frameGO = new GameObject("Frame");
            frameGO.transform.SetParent(go.transform, false);
            RectTransform frameRect = frameGO.AddComponent<RectTransform>();
            frameRect.anchorMin = Vector2.zero;
            frameRect.anchorMax = Vector2.one;
            frameRect.offsetMin = Vector2.zero;
            frameRect.offsetMax = Vector2.zero;
            s.frame = frameGO.AddComponent<Image>();
            ApplySprite(s.frame, slotSprite, RoundedSprite(12), new Color(1f, 1f, 1f, 0.08f));
            s.frame.raycastTarget = true;   // it is the Button's target graphic

            // Dark frosted fill.
            GameObject fillGO = new GameObject("Fill");
            fillGO.transform.SetParent(go.transform, false);
            RectTransform fillRect = fillGO.AddComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(2f, 2f);
            fillRect.offsetMax = new Vector2(-2f, -2f);
            s.fill = fillGO.AddComponent<Image>();
            ApplySprite(s.fill, slotFillSprite, RoundedSprite(10), new Color(0.04f, 0.06f, 0.08f, 0.62f));

            // Soft glow behind the selected slot.
            GameObject glowGO = new GameObject("Glow");
            glowGO.transform.SetParent(go.transform, false);
            RectTransform glowRect = glowGO.AddComponent<RectTransform>();
            glowRect.anchorMin = glowRect.anchorMax = new Vector2(0.5f, 0.5f);
            glowRect.sizeDelta = new Vector2(150f, 150f);
            s.glow = glowGO.AddComponent<Image>();
            ApplySprite(s.glow, glowSprite, GlowSprite(), new Color(1f, 1f, 1f, 0f));
            s.glow.enabled = false;

            // Item icon.
            GameObject iconGO = new GameObject("Icon");
            iconGO.transform.SetParent(go.transform, false);
            RectTransform iconRect = iconGO.AddComponent<RectTransform>();
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.sizeDelta = new Vector2(54f, 54f);
            s.icon = iconGO.AddComponent<Image>();
            s.icon.raycastTarget = false;
            s.icon.preserveAspect = true;
            s.icon.enabled = false;

            // Slot number, top-left corner.
            GameObject numGO = new GameObject("Number");
            numGO.transform.SetParent(go.transform, false);
            RectTransform numRect = numGO.AddComponent<RectTransform>();
            numRect.anchorMin = numRect.anchorMax = new Vector2(0f, 1f);
            numRect.pivot = new Vector2(0f, 1f);
            numRect.anchoredPosition = new Vector2(5f, -4f);
            numRect.sizeDelta = new Vector2(26f, 20f);
            s.number = MakeText(numGO.transform, (i + 1).ToString(), 13,
                new Color(1f, 1f, 1f, 0.40f), TextAnchor.UpperLeft);

            s.button = go.AddComponent<Button>();
            s.button.targetGraphic = s.frame;
            s.button.transition = Selectable.Transition.ColorTint;
            int index = i;
            s.button.onClick.AddListener(delegate { EquipSlot(index); });

            slots.Add(s);
        }
    }

    private void BuildCard(Transform parent)
    {
        GameObject go = new GameObject("ItemNameCard");
        go.transform.SetParent(parent, false);
        cardRect = go.AddComponent<RectTransform>();
        cardRect.anchorMin = cardRect.anchorMax = new Vector2(0.5f, 1f);
        cardRect.pivot = new Vector2(0.5f, 1f);
        cardRect.anchoredPosition = new Vector2(0f, -14f);   // OPEN position (editor preview); Play hides it above the edge
        cardRect.sizeDelta = new Vector2(460f, 92f);
        cardGroup = go.AddComponent<CanvasGroup>();
        cardGroup.alpha = 0f;
        cardGroup.blocksRaycasts = false;

        GameObject bgGO = new GameObject("Bg");
        bgGO.transform.SetParent(go.transform, false);
        RectTransform bgRect = bgGO.AddComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;
        cardBg = bgGO.AddComponent<Image>();
        ApplySprite(cardBg, cardSprite, RoundedSprite(16), new Color(0.03f, 0.05f, 0.07f, 0.72f));

        // Accent bar on the left edge.
        GameObject bar = new GameObject("AccentBar");
        bar.transform.SetParent(go.transform, false);
        RectTransform barRect = bar.AddComponent<RectTransform>();
        barRect.anchorMin = new Vector2(0f, 0f);
        barRect.anchorMax = new Vector2(0f, 1f);
        barRect.pivot = new Vector2(0f, 0.5f);
        barRect.anchoredPosition = new Vector2(10f, 0f);
        barRect.sizeDelta = new Vector2(5f, -16f);
        cardBar = bar.AddComponent<Image>();
        cardBar.sprite = RoundedSprite(2);
        cardBar.type = Image.Type.Sliced;
        cardBar.color = accentColor;
        cardBar.raycastTarget = false;

        // Name (top line) and formula (bottom line).
        GameObject nameGO = new GameObject("Name");
        nameGO.transform.SetParent(go.transform, false);
        RectTransform nameRect = nameGO.AddComponent<RectTransform>();
        nameRect.anchorMin = new Vector2(0f, 0.52f);
        nameRect.anchorMax = new Vector2(1f, 1f);
        nameRect.offsetMin = new Vector2(30f, 2f);
        nameRect.offsetMax = new Vector2(-48f, -8f);
        cardName = MakeText(nameGO.transform, "", 25, Color.white, TextAnchor.UpperLeft);
        if (cardName != null) cardName.horizontalOverflow = HorizontalWrapMode.Wrap;

        GameObject formulaGO = new GameObject("Formula");
        formulaGO.transform.SetParent(go.transform, false);
        RectTransform formulaRect = formulaGO.AddComponent<RectTransform>();
        formulaRect.anchorMin = new Vector2(0f, 0f);
        formulaRect.anchorMax = new Vector2(1f, 0.52f);
        formulaRect.offsetMin = new Vector2(30f, 6f);
        formulaRect.offsetMax = new Vector2(-48f, 0f);
        cardFormula = MakeText(formulaGO.transform, "", 19, accentColor, TextAnchor.UpperLeft);

        // Substance color swatch on the right.
        GameObject swatchGO = new GameObject("Swatch");
        swatchGO.transform.SetParent(go.transform, false);
        RectTransform swatchRect = swatchGO.AddComponent<RectTransform>();
        swatchRect.anchorMin = swatchRect.anchorMax = new Vector2(1f, 0.5f);
        swatchRect.sizeDelta = new Vector2(18f, 18f);
        swatchRect.anchoredPosition = new Vector2(-24f, 0f);
        cardSwatch = swatchGO.AddComponent<Image>();
        cardSwatch.sprite = CircleSprite();
        cardSwatch.raycastTarget = false;
        cardSwatch.enabled = false;
    }

    private void BuildIndicator(Transform parent)
    {
        GameObject go = new GameObject("PickupIndicator");
        go.transform.SetParent(parent, false);
        indicatorRect = go.AddComponent<RectTransform>();
        indicatorRect.anchorMin = indicatorRect.anchorMax = new Vector2(0.5f, 0.5f);
        indicatorRect.anchoredPosition = new Vector2(0f, -66f);   // just below the crosshair
        indicatorRect.sizeDelta = new Vector2(420f, 124f);        // roomy: name on the midline, button below it
        indicatorGroup = go.AddComponent<CanvasGroup>();
        indicatorGroup.alpha = 0f;
        indicatorGroup.interactable = false;
        indicatorGroup.blocksRaycasts = false;

        // Item name above the keycap/badge.
        GameObject nameGO = new GameObject("Name");
        nameGO.transform.SetParent(go.transform, false);
        RectTransform nameRect = nameGO.AddComponent<RectTransform>();
        nameRect.anchorMin = new Vector2(0f, 0.5f);
        nameRect.anchorMax = new Vector2(1f, 1f);
        indicatorName = MakeText(nameGO.transform, "", 17, Color.white, TextAnchor.LowerCenter);
        if (indicatorName != null)
        {
            Outline o = indicatorName.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.85f);
            o.effectDistance = new Vector2(1.2f, -1.2f);
        }

        // Small info line for inspected chemistry objects (remaining ml,
        // compound description) - sits in the lower half, where the
        // keycap/badge would be. Shown only while inspecting.
        GameObject infoGO = new GameObject("Info");
        infoGO.transform.SetParent(go.transform, false);
        RectTransform infoRect = infoGO.AddComponent<RectTransform>();
        infoRect.anchorMin = new Vector2(0f, 0f);
        infoRect.anchorMax = new Vector2(1f, 0.42f);
        indicatorInfo = MakeText(infoGO.transform, "", 15, new Color(1f, 1f, 1f, 0.66f),
            TextAnchor.UpperCenter);
        if (indicatorInfo != null) indicatorInfo.horizontalOverflow = HorizontalWrapMode.Wrap;

        // PC: an "LMB" keycap, DOORS-style. Both variants exist in the
        // hierarchy; the HUD enables the right one per device and target
        // (so a scene saved on a PC also works on a phone and back).
        // Indicator only (raycastTarget false everywhere): the team's Attack
        // action is already bound to mouse click and touch tap, so the input
        // itself goes through their system - a click handler here would
        // trigger the pickup twice.
        GameObject cap = new GameObject("LmbCap");
        cap.transform.SetParent(go.transform, false);
        RectTransform capRect = cap.AddComponent<RectTransform>();
        capRect.anchorMin = capRect.anchorMax = new Vector2(0.5f, 0.5f);
        capRect.pivot = new Vector2(0.5f, 1f);
        capRect.anchoredPosition = new Vector2(0f, -16f);   // gap below the item name (editable: move the object)
        capRect.sizeDelta = new Vector2(64f, 34f);
        keycapImage = cap.AddComponent<Image>();
        ApplySprite(keycapImage, keycapSprite, RoundedSprite(8), new Color(0.97f, 0.97f, 0.97f, 0.96f));
        MakeText(cap.transform, "LMB", 16, new Color(0.10f, 0.10f, 0.12f), TextAnchor.MiddleCenter);

        GameObject badge = new GameObject("PickupBadge");
        badge.transform.SetParent(go.transform, false);
        RectTransform badgeRect = badge.AddComponent<RectTransform>();
        badgeRect.anchorMin = badgeRect.anchorMax = new Vector2(0.5f, 0.5f);
        badgeRect.pivot = new Vector2(0.5f, 1f);
        badgeRect.anchoredPosition = new Vector2(0f, -16f);   // gap below the item name (editable: move the object)
        badgeRect.sizeDelta = new Vector2(132f, 44f);
        badgeImage = badge.AddComponent<Image>();
        ApplySprite(badgeImage, pickupBadgeSprite, RoundedSprite(10),
            new Color(accentColor.r, accentColor.g, accentColor.b, 0.95f));
        MakeText(badge.transform, "PICK UP", 18, new Color(0.05f, 0.10f, 0.10f), TextAnchor.MiddleCenter);
        badge.SetActive(false);   // enabled per device at runtime
    }

    private void BuildDropButton(Transform parent)
    {
        GameObject go = new GameObject("DropButton");
        go.transform.SetParent(parent, false);
        dropRect = go.AddComponent<RectTransform>();
        dropRect.anchorMin = dropRect.anchorMax = new Vector2(1f, 0f);
        dropRect.pivot = new Vector2(1f, 0f);
        dropRect.anchoredPosition = new Vector2(-20f, 20f);   // SHOWN position (editor preview); Play hides it below the edge
        dropRect.sizeDelta = new Vector2(168f, 62f);
        dropGroup = go.AddComponent<CanvasGroup>();
        dropGroup.alpha = 0f;
        dropGroup.interactable = false;
        dropGroup.blocksRaycasts = false;

        dropImage = go.AddComponent<Image>();
        ApplySprite(dropImage, dropButtonSprite, RoundedSprite(14),
            new Color(dangerColor.r, dangerColor.g, dangerColor.b, 0.88f));
        dropImage.raycastTarget = true;   // it is the Button's target graphic

        MakeText(go.transform, "DROP ITEM", 20, Color.white, TextAnchor.MiddleCenter);

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = dropImage;
        btn.transition = Selectable.Transition.ColorTint;
        btn.onClick.AddListener(DropFromHand);
    }

    private void BuildHints(Transform parent)
    {
        GameObject go = new GameObject("KeyHints");
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(16f, 16f);
        rt.sizeDelta = new Vector2(720f, 24f);
        hintText = MakeText(go.transform, "", 14, new Color(1f, 1f, 1f, 0.62f), TextAnchor.LowerLeft);
        if (hintText != null)
        {
            hintText.fontStyle = FontStyle.Normal;
            Outline o = hintText.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.80f);
            o.effectDistance = new Vector2(1f, -1f);
        }
    }

    private void BuildToast(Transform parent)
    {
        GameObject go = new GameObject("ReactionToast");
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -118f);   // just below the item name card
        rt.sizeDelta = new Vector2(660f, 44f);
        toastGroup = go.AddComponent<CanvasGroup>();
        toastGroup.alpha = 0f;
        toastGroup.interactable = false;
        toastGroup.blocksRaycasts = false;

        GameObject bgGO = new GameObject("Bg");
        bgGO.transform.SetParent(go.transform, false);
        RectTransform bgRect = bgGO.AddComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;
        toastBg = bgGO.AddComponent<Image>();
        ApplySprite(toastBg, null, RoundedSprite(12), new Color(0.05f, 0.09f, 0.08f, 0.80f));
        toastBg.raycastTarget = false;

        toastText = MakeText(go.transform, "", 19, accentColor, TextAnchor.MiddleCenter);
        if (toastText != null)
        {
            Outline o = toastText.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.80f);
            o.effectDistance = new Vector2(1f, -1f);
        }
    }
    #endregion

}
