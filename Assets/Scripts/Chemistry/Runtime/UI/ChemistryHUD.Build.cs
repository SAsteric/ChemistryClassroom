using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

// HUD layout, widget and sprite construction.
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



    // ---- Widgets ----

    #region Small helpers

    private Text MakeText(Transform parent, string text, int size, Color color, TextAnchor anchor)
    {
        if (uiFont == null) return null;
        GameObject go = new GameObject("Text");
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        Text t = go.AddComponent<Text>();
        t.font = uiFont;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.alignment = anchor;
        t.color = color;
        t.raycastTarget = false;
        return t;
    }

    // Keeps the HUD inside the notch / cutout area on phones.
    // The two side arrows: round buttons at the screen edges, shown only
    // while the player sits at the lab table (UpdateSideButtons). They are
    // normal scene objects - move them, resize them, swap their sprites.
    // THE CONDITION PANEL - the team's new reaction-condition scripts given
    // a UI: HEAT (their HeatLamp.TurnLight + ConditionController heat
    // toggle), ELECTROLYSIS (their SetConditionElectrolysis) and STIR
    // (their StirStick.StartStirring). Three small square icon buttons in
    // a row at the bottom-LEFT corner - opposite the extract widget so the
    // two never collide - shown ONLY while the player is at the beaker
    // table (that is where heating/stirring happens). Sprites are
    // serialized: drag ANY image onto heatSprite/electrolysisSprite/
    // stirSprite (or drop Heat.png/Electrolysis.png/Stir.png into
    // Assets/Resources/ChemistryHUD/) to replace the built-in icons.
    private void BuildConditionPanel(Transform parent)
    {
        GameObject host = new GameObject("ConditionPanel");
        RectTransform rt = host.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(20f, 44f);
        float btn = Mathf.Clamp(conditionButtonSize, 40f, 120f);
        float gap = 10f;
        rt.sizeDelta = new Vector2(btn * 3f + gap * 2f, btn);
        conditionPanelRect = rt;

        BuildConditionButton(rt, "BtnHeat", btn + gap, btn, heatSprite, OnConditionHeatClicked);
        BuildConditionButton(rt, "BtnElectrolysis", (btn + gap) * 2f, btn, electrolysisSprite, OnConditionElectrolysisClicked);
        BuildConditionButton(rt, "BtnStir", 0f, btn, stirSprite, OnConditionStirClicked);
    }

    // One square condition icon button. Sprite set = custom image; empty
    // = the generated fallback icon. Label text sits under the icon.
    private void BuildConditionButton(RectTransform parent, string name, float x, float size,
        Sprite custom, UnityEngine.Events.UnityAction onClick)
    {
        GameObject go = new GameObject(name);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(x, 0f);
        rt.sizeDelta = new Vector2(size, size);

        Image bg = go.AddComponent<Image>();
        bg.sprite = RoundedSprite(12);
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.09f, 0.14f, 0.2f, 0.92f);
        bg.raycastTarget = true;

        // the ICON: custom sprite or the generated fallback, on top
        GameObject icon = new GameObject("Icon");
        RectTransform iconRt = icon.AddComponent<RectTransform>();
        iconRt.SetParent(go.transform, false);
        iconRt.anchorMin = iconRt.anchorMax = new Vector2(0.5f, 0.5f);
        iconRt.sizeDelta = new Vector2(size * 0.46f, size * 0.46f);
        iconRt.anchoredPosition = new Vector2(0f, size * 0.14f);
        Image iconImg = icon.AddComponent<Image>();
        iconImg.sprite = custom != null ? custom : ConditionIconSprite(name);
        iconImg.color = Color.white;
        iconImg.raycastTarget = false;

        // tiny label under the icon (HEAT / ĐIỆN / KHUẤY)
        string label = name == "BtnHeat" ? "NHIỆT" : name == "BtnElectrolysis" ? "ĐIỆN" : "KHUẤY";
        Text txt = MakeText(go.transform, label, Mathf.Clamp(Mathf.RoundToInt(size * 0.2f), 10, 16),
            new Color(0.75f, 0.85f, 0.95f), TextAnchor.LowerCenter);
        if (txt != null)
        {
            RectTransform tr = txt.rectTransform;
            tr.anchorMin = new Vector2(0f, 0f);
            tr.anchorMax = new Vector2(1f, 0f);
            tr.pivot = new Vector2(0.5f, 0f);
            tr.anchoredPosition = new Vector2(0f, 4f);
            tr.sizeDelta = new Vector2(0f, size * 0.3f);
        }

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.transition = Selectable.Transition.ColorTint;
        btn.onClick.AddListener(onClick);
    }

    // ---- their new condition scripts, called by REFLECTION so this HUD
    // compiles with or without them (their StirStick has a NUnit using
    // that may not even compile in their project - reflection never cares).
    private void OnConditionHeatClicked()
    {
        PlaySound(audio.ButtonClick, "condition");
        ClearBottleSelection();   // another action: the highlight ends
        ClearBeakerSelection();
        HeatLamp lamp = FindAnyObjectByType<HeatLamp>();
        if (lamp != null) lamp.TurnLight();
        else CallTheirMethod("ConditionController", "SetConditionHeat");
        ShowTextToast("Đã bật/tắt đèn nhiệt");
    }

    private void OnConditionElectrolysisClicked()
    {
        PlaySound(audio.ButtonClick, "condition");
        ClearBottleSelection();   // another action: the highlight ends
        ClearBeakerSelection();
        CallTheirMethod("ConditionController", "SetConditionElectrolysis");
        ShowTextToast("Đã bật/tắt điện phân");
    }

    private void OnConditionStirClicked()
    {
        PlaySound(audio.ButtonClick, "condition");
        ClearBottleSelection();   // another action: the highlight ends
        ClearBeakerSelection();
        // STIR starts their StirStick coroutine (it toggles the condition
        // on and off itself when done). (fallback: no StirStick in the
        // scene -> toggle the condition direct)
        if (CallTheirMethod("StirStick", "StartStirring") != true)
            CallTheirMethod("ConditionController", "SetConditionStir");
        ShowTextToast("Đã bắt đầu khuấy");
    }

    // Finds an object of their class by NAME in the scene and invokes a
    // public method with no arguments. Returns whether it ran. Their new
    // scripts are NOT referenced at compile time: if they are missing or
    // renamed, this silently no-ops instead of breaking the build.
    private bool? CallTheirMethod(string className, string methodName)
    {
        System.Type t = System.Type.GetType(className + ", Assembly-CSharp");
        if (t == null) return null;
        // fully qualified: bare 'Object' is ambiguous between
        // UnityEngine.Object and System.Object (this file has both usings)
    UnityEngine.Object found = FindAnyObjectByType(t, FindObjectsInactive.Include);
        if (found == null) return null;
        System.Reflection.MethodInfo m = t.GetMethod(methodName,
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        if (m == null) return null;
        m.Invoke(found, null);
        return true;
    }
    // Same as CallTheirMethod's lookup, but ALSO finds inactive objects
    // (a lamp that starts switched off is inactive in the scene).
    private static readonly Dictionary<string, Type> typeCache = new Dictionary<string, Type>();

    private static Type FindTypeByName(string className)
    {
        Type cached;
        if (typeCache.TryGetValue(className, out cached)) return cached;

        Type t = Type.GetType(className + ", Assembly-CSharp");
        if (t == null)
        {
            foreach (var asm in UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies())
            {
                t = asm.GetType(className);
                if (t != null) break;
            }
        }
        typeCache[className] = t;
        return t;
    }

    private static UnityEngine.Object FindSceneObject(string className)
    {
        Type t = FindTypeByName(className);
        if (t == null) return null;
        return FindAnyObjectByType(t, FindObjectsInactive.Include);
    }

    // Their HeatLamp caches the Light in Start(). If the lamp object was
    // inactive at scene load, Start never ran and TurnLight lit nothing.
    // Force the real Light to match their isLight flag ourselves.
    private void ForceLampLight(UnityEngine.Object lamp)
    {
        Component comp = lamp as Component;
        if (comp == null) return;
        Type t = lamp.GetType();
        FieldInfo fIs = t.GetField("isLight", BindingFlags.Instance | BindingFlags.NonPublic);
        bool on = fIs == null || (bool)fIs.GetValue(lamp);

        // bring the lamp object back so their Start/wiring runs from now on
        if (on && !comp.gameObject.activeSelf) comp.gameObject.SetActive(true);

        Light l = comp.GetComponentInChildren<Light>(true);
        if (l != null)
        {
            // if the Light sits on the SAME object as the script, only
            // disable the component - never deactivate the script object
            if (l.gameObject != comp.gameObject) l.gameObject.SetActive(on);
            l.enabled = on;
        }

        // their TurnLight only forwards to ConditionController when its
        // Start ran; if it did not, toggle the condition here instead
        FieldInfo fCond = t.GetField("condition", BindingFlags.Instance | BindingFlags.NonPublic);
        if (fCond != null && fCond.GetValue(lamp) == null)
            CallTheirMethod("ConditionController", "SetConditionHeat");
    }
    // ---- visibility: condition buttons show ONLY at the beaker table ----
    private void UpdateConditionPanel(bool shown, bool stirOnly)
    {
        if (conditionPanelRect == null) return;
        conditionPanelRect.gameObject.SetActive(shown && showConditionButtons);
        if (!shown || !showConditionButtons) return;

        Transform heatButton = conditionPanelRect.Find("BtnHeat");
        if (heatButton != null && heatButton.gameObject.activeSelf == stirOnly)
            heatButton.gameObject.SetActive(!stirOnly);

        Transform electrolysisButton = conditionPanelRect.Find("BtnElectrolysis");
        if (electrolysisButton != null && electrolysisButton.gameObject.activeSelf == stirOnly)
            electrolysisButton.gameObject.SetActive(!stirOnly);
    }

    private void BuildSideSwitch(Transform parent)
    {
        GameObject go = new GameObject("SideSwitch");
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        BuildArrow(rt, "ArrowLeft", true, new Vector2(40f, 0f), new Vector2(0f, 0.5f));
        BuildArrow(rt, "ArrowRight", false, new Vector2(-40f, 0f), new Vector2(1f, 0.5f));
    }

    private void BuildArrow(Transform parent, string name, bool left, Vector2 offset, Vector2 anchor)
    {
        // plain Button + Image under the SideSwitch container: no fade
        // layer, no CanvasGroup - SetActive decides visibility, onClick
        // does the work. Swap arrowSpriteLeft/arrowSpriteRight in the
        // inspector for your own image; the built-in chevron is default.
        GameObject go = new GameObject(name);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = anchor;
        rt.anchoredPosition = offset;
        rt.sizeDelta = new Vector2(Mathf.Max(28f, arrowButtonSize), Mathf.Max(28f, arrowButtonSize));

        Image bg = go.AddComponent<Image>();
        bg.sprite = RoundedSprite(24);
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.03f, 0.05f, 0.07f, 0.72f);
        bg.raycastTarget = true;   // plain Button: the Image is its target graphic

        GameObject icon = new GameObject("Arrow");
        RectTransform iconRect = icon.AddComponent<RectTransform>();
        iconRect.SetParent(go.transform, false);
        iconRect.anchorMin = new Vector2(0.5f, 0.5f);
        iconRect.anchorMax = new Vector2(0.5f, 0.5f);
        iconRect.sizeDelta = new Vector2(Mathf.Max(18f, arrowButtonSize * 0.55f), Mathf.Max(18f, arrowButtonSize * 0.55f));
        Image img = icon.AddComponent<Image>();
        img.sprite = left
            ? (arrowSpriteLeft != null ? arrowSpriteLeft : ArrowSprite(true))
            : (arrowSpriteRight != null ? arrowSpriteRight : ArrowSprite(false));
        img.color = Color.white;
        img.raycastTarget = false;

        if (left)
        {
            arrowLeftRect = rt;
            arrowLeftImage = img;
        }
        else
        {
            arrowRightRect = rt;
            arrowRightImage = img;
        }

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.onClick.AddListener(delegate { OnSideArrowClicked(left); });
    }

    // The table panel: selected bottle + pipet/beaker readout + TWO amount
    // steppers + the HÚT / BƠM buttons. Built with the rest of the UI
    // (BuildUiNow); sits in the hierarchy faded out until the player enters
    // the table camera.
    //
    // LAYOUT: computed row bands, top to bottom, so nothing can overlap:
    //   band 0   title (bottle name)           h 30
    //   band 1   info readout (ml lines)        h 72
    //   band 2   HÚT row: label [-] amount [+]  h 40
    //   band 3   BƠM row: label [-] amount [+]  h 40
    //   band 4   [ HÚT ]  [ BƠM ] big buttons  h 46
    // Panel: 300 wide, bands + padding = 250 tall.
    // THE extract/dispense widget, compact in the bottom-right corner:
    // ONE ml input field on top, HÚT + BƠM side by side under it, sitting
    // just above the DROP button. One card, one shared field, two buttons -
    // their SelectBottle's exact design, at corner size.
    // THE extract/dispense widget - the user's sketch, exactly:
    //   [====== ml input ======]
    //   [ HÚT ]  [ BƠM ]
    // Three boxes in the bottom-right corner, ABOVE the DROP button. No
    // card around them, no title, no readout. SMALL default sizes: the
    // big 140px squares were complained about ("TOO FUCKING BIG"), so the
    // pair now defaults to 76px squares - every size is a serialized field.
    private void BuildTablePanel(Transform parent)
    {
        GameObject host = new GameObject("TablePanel");
        RectTransform rt = host.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(1f, 0f);
        // above DROP: DROP sits at y=20, height 62 -> widget starts 92.
        rt.anchoredPosition = new Vector2(-20f, 92f);
        float barW = Mathf.Max(120f, inputBarWidth);
        float barH = Mathf.Max(28f, inputBarHeight);
        float btn = Mathf.Clamp(actionButtonSize, 40f, 160f);
        float gap = Mathf.Max(6f, actionButtonGap);
        float pairW = btn * 4f + gap * 3f;   // HÚT + BƠM + LẤY + ĐẶT
        float panelW = Mathf.Max(barW, pairW);

        rt.sizeDelta = new Vector2(panelW, barH + 14f + btn);
        tablePanelRect = rt;
        tableGroup = host.AddComponent<CanvasGroup>();
        tableGroup.alpha = 0f;
        tableGroup.interactable = false;
        tableGroup.blocksRaycasts = false;

        // THE ml INPUT BAR - full width, on top. The player TYPES the
        // number; both HÚT and BƠM read it. Empty shows their default
        // (defaultSuckAmount) as the placeholder. Digits only (both the
        // ContentType AND a validate guard), Enter commits, Escape clears.
        GameObject box = new GameObject("AmountInput");
        RectTransform br = box.AddComponent<RectTransform>();
        br.SetParent(rt, false);
        br.anchorMin = new Vector2(0f, 1f);
        br.anchorMax = new Vector2(1f, 1f);
        br.pivot = new Vector2(0.5f, 1f);
        br.anchoredPosition = new Vector2(0f, 0f);
        br.sizeDelta = new Vector2(0f, barH);

        Image fieldBg = box.AddComponent<Image>();
        fieldBg.sprite = RoundedSprite(10);
        fieldBg.type = Image.Type.Sliced;
        fieldBg.color = new Color(0.09f, 0.12f, 0.16f, 0.97f);
        fieldBg.raycastTarget = true;   // clicking the bar focuses it (fallback path)

        InputField inp = box.AddComponent<InputField>();
        inp.targetGraphic = fieldBg;
        inp.contentType = InputField.ContentType.IntegerNumber;   // digits only
        inp.caretColor = Color.white;
        inp.selectionColor = new Color(0.29f, 0.67f, 1f, 0.55f);
        inp.caretBlinkRate = 1.2f;   // visible blink = visible focus feedback
        // double guard: ContentType AND validate - some IMEs/keyboards
        // slip non-digits past ContentType alone
        inp.onValidateInput = delegate (string text, int charIndex, char addedChar)
        {
            return (addedChar >= '0' && addedChar <= '9') ? addedChar : '\0';
        };
        inp.textComponent = MakeText(box.transform, "", 22, new Color(0.92f, 0.96f, 1f), TextAnchor.MiddleCenter);
        if (inp.textComponent != null)
        {
            RectTransform tx = inp.textComponent.rectTransform;
            tx.anchorMin = new Vector2(0f, 0f);
            tx.anchorMax = new Vector2(1f, 1f);
            tx.offsetMin = new Vector2(14f, 0f);
            tx.offsetMax = new Vector2(-14f, 0f);
            tx.pivot = new Vector2(0.5f, 0.5f);
        }
        // the hint is its OWN label: uGUI disables the placeholder while the
        // value is non-empty, so making the placeholder the SAME graphic as
        // the value label (the old design) hid the typed digits
        float hintDefault = Mathf.Max(1f, pipet != null ? pipet.defaultSuckAmount : 1f);
        Text hintLabel = MakeText(box.transform, Mathf.RoundToInt(hintDefault) + " ml",
            22, new Color(0.55f, 0.62f, 0.7f), TextAnchor.MiddleCenter);
        if (hintLabel != null)
        {
            RectTransform hr = hintLabel.rectTransform;
            hr.anchorMin = new Vector2(0f, 0f);
            hr.anchorMax = new Vector2(1f, 1f);
            hr.offsetMin = new Vector2(14f, 0f);
            hr.offsetMax = new Vector2(-14f, 0f);
            hr.pivot = new Vector2(0.5f, 0.5f);
        }
        inp.placeholder = hintLabel;
        // the field NEVER edits itself: its own key chain (OnUpdateSelected)
        // drains the legacy IMGUI event queue, which is empty in an
        // Input-System-only project - DriveAmountFieldTyping is the keyboard
        inp.readOnly = true;
        amountInput = inp;
        // Enter = commit the typed number (de-focus, keep the value);
        // Escape = clear back to the hint default. Both are handled by
        // DriveAmountFieldTyping (the old onEndEdit listener called legacy
        // Input.GetKeyDown, which THROWS in an Input-System-only project).
        inp.onSubmit.AddListener(delegate { inp.DeactivateInputField(); });

        // HÚT + BƠM + LẤY: three SMALL square buttons side by side under
        // the bar; the row is centred on the panel's width.
        float leftX = (panelW - pairW) * 0.5f;
        suckRect = BuildSquareActionButton(rt, "BtnSuck", "HÚT", leftX, btn);
        pourRect = BuildSquareActionButton(rt, "BtnPour", "BƠM", leftX + btn + gap, btn);
        // LẤY: take the SELECTED bottle back into the inventory (their
        // Take key's move, now as a button). Hidden until a pick-up-able
        // bottle is selected (UpdateTablePanelTexts / OnTakeBottleClicked).
        takeRect = BuildSquareActionButton(rt, "BtnTake", "LẤY", leftX + (btn + gap) * 2f, btn);
        takeRect.gameObject.SetActive(false);
        // ĐẶT: place the item equipped from the inventory onto the display
        // rack (their PlaceBottleOn.PlaceBottle). Starts hidden like LẤY;
        // UpdateTablePanelTexts shows it at the rack.
        placeRect = BuildSquareActionButton(rt, "BtnPlace", "ĐẶT", leftX + (btn + gap) * 3f, btn);
        placeRect.gameObject.SetActive(false);
    }

    // One of the two square action buttons. x = left edge from the group's
    // left side; size = the square's width AND height (serialized field).
    private RectTransform BuildSquareActionButton(RectTransform parent, string name, string label, float x, float size)
    {
        GameObject go = new GameObject(name);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(x, 0f);
        rt.sizeDelta = new Vector2(size, size);

        Image bg = go.AddComponent<Image>();
        bg.sprite = RoundedSprite(12);
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.18f, 0.42f, 0.24f, 0.95f);
        if (name == "BtnTake") bg.color = new Color(0.16f, 0.34f, 0.52f, 0.95f);   // blue: take back, not pour
        if (name == "BtnPlace") bg.color = new Color(0.72f, 0.47f, 0.16f, 0.95f);  // warm orange: put down onto the rack
        bg.raycastTarget = true;

        int labelSize = Mathf.Clamp(Mathf.RoundToInt(size * 0.28f), 14, 34);
        MakeText(go.transform, label, labelSize, Color.white, TextAnchor.MiddleCenter);

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.transition = Selectable.Transition.ColorTint;
        if (name == "BtnSuck")
        {
            suckButtonImage = bg;
            btn.onClick.AddListener(delegate { OnSuckClicked(); });
        }
        else if (name == "BtnTake")
        {
            takeButtonImage = bg;
            btn.onClick.AddListener(delegate { OnTakeBottleClicked(); });
        }
        else if (name == "BtnPlace")
        {
            placeButtonImage = bg;
            btn.onClick.AddListener(delegate { OnPlaceBottleClicked(); });
        }
        else
        {
            pourButtonImage = bg;
            btn.onClick.AddListener(delegate { OnPourClicked(); });
        }
        return rt;
    }


    // One button for the panel: steppers are 40x40 squares, the two big
    // action buttons 132x46. Height is a parameter so each row's buttons
    // stay inside that row's band - nothing overlaps.
    private GameObject BuildPanelButton(RectTransform parent, string name, string label,
        Vector2 pos, float width, float height)
    {
        GameObject go = new GameObject(name);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(width, height);

        Image bg = go.AddComponent<Image>();
        bg.sprite = RoundedSprite(12);
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.14f, 0.18f, 0.22f, 0.95f);
        bg.raycastTarget = true;

        Text t = MakeText(rt, label, 17, Color.white, TextAnchor.MiddleCenter);
        if (t != null) t.raycastTarget = false;

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = bg;
        if (name == "BtnPickupConfirm") btn.onClick.AddListener(delegate { OnPickupConfirmClicked(); });
        if (name == "BtnPickupCancel") btn.onClick.AddListener(delegate { OnPickupCancelClicked(); });

        return go;
    }

    // ---- the pickup confirmation popup (built once, hidden by default) ----
    //
    // A small two-button card that appears next to a tapped rack item:
    //   NHẶT   (pick it up - their public AddItem)
    //   BỎ QUA (dismiss)
    // 220x84, built at the panel's build time so it exists in the
    // hierarchy like every other HUD part (movable, editable).
    private void BuildPickupPopup(Transform parent)
    {
        GameObject go = new GameObject("PickupPopup");
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(220f, 84f);
        pickupPopupRect = rt;
        popupGroup = go.AddComponent<CanvasGroup>();
        popupGroup.alpha = 0f;
        popupGroup.interactable = false;
        popupGroup.blocksRaycasts = false;

        Image bg = go.AddComponent<Image>();
        bg.sprite = RoundedSprite(14);
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.03f, 0.05f, 0.07f, 0.92f);
        bg.raycastTarget = false;

        // title band (top 32px of the card)
        popupTitle = MakeText(rt, "Vật phẩm", 16, new Color(1f, 0.95f, 0.7f), TextAnchor.MiddleCenter);
        if (popupTitle != null)
        {
            RectTransform tr = popupTitle.rectTransform;
            tr.anchorMin = new Vector2(0f, 1f);
            tr.anchorMax = new Vector2(1f, 1f);
            tr.pivot = new Vector2(0.5f, 1f);
            tr.anchoredPosition = new Vector2(0f, -8f);
            tr.sizeDelta = new Vector2(-20f, 30f);
            popupTitle.raycastTarget = false;
        }

        // two buttons, 92 wide each, one 10px gutter, 12 side margins (fits 220)
        GameObject confirm = BuildPanelButton(rt, "BtnPickupConfirm", "NHẶT",
            new Vector2(-51f, -57f), 92f, 38f);
        GameObject cancel = BuildPanelButton(rt, "BtnPickupCancel", "BỎ QUA",
            new Vector2(51f, -57f), 92f, 38f);
        pickupConfirmRect = confirm != null ? confirm.GetComponent<RectTransform>() : null;
        pickupCancelRect = cancel != null ? cancel.GetComponent<RectTransform>() : null;

        // the two buttons get their accent colors after BuildPanelButton
        // made them (confirm green, cancel neutral)
        if (confirm != null)
        {
            Image ci = confirm.GetComponent<Image>();
            if (ci != null) ci.color = new Color(0.16f, 0.36f, 0.22f, 0.95f);
        }
        if (cancel != null)
        {
            Image ci = cancel.GetComponent<Image>();
            if (ci != null) ci.color = new Color(0.20f, 0.24f, 0.28f, 0.95f);
        }
    }

    // Finds a child of the panel by name (used right after building it).
    private RectTransform FindInPanel(string childName)
    {
        if (tablePanelRect == null) return null;
        Transform t = tablePanelRect.Find(childName);
        return t != null ? t as RectTransform : null;
    }

    private void ApplySafeArea()
    {
        if (root == null || Screen.width <= 0 || Screen.height <= 0) return;
        Rect sa = Screen.safeArea;
        root.anchorMin = new Vector2(sa.x / Screen.width, sa.y / Screen.height);
        root.anchorMax = new Vector2((sa.x + sa.width) / Screen.width, (sa.y + sa.height) / Screen.height);
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;
    }
    #endregion


    // ---- Sprites ----

    #region Custom sprites (optional overrides)

    // Fills any empty custom-sprite field from Assets/Resources/ChemistryHUD/.
    // File names are fixed so a HUD with nothing to drag onto (auto-spawned
    // or prefab) can still get custom art; manually dragged sprites win.
    private void LoadCustomSprites()
    {
        if (!loadSpritesFromResources) return;

        if (slotSprite == null)         slotSprite = Resources.Load<Sprite>("ChemistryHUD/Slot");
        if (slotFillSprite == null)     slotFillSprite = Resources.Load<Sprite>("ChemistryHUD/SlotFill");
        if (keycapSprite == null)       keycapSprite = Resources.Load<Sprite>("ChemistryHUD/Keycap");
        if (pickupBadgeSprite == null)  pickupBadgeSprite = Resources.Load<Sprite>("ChemistryHUD/PickupBadge");
        if (dropButtonSprite == null)   dropButtonSprite = Resources.Load<Sprite>("ChemistryHUD/DropButton");
        if (cardSprite == null)         cardSprite = Resources.Load<Sprite>("ChemistryHUD/Card");
        if (glowSprite == null)         glowSprite = Resources.Load<Sprite>("ChemistryHUD/Glow");
        if (arrowSpriteLeft == null)    arrowSpriteLeft = Resources.Load<Sprite>("ChemistryHUD/ArrowLeft");
        if (arrowSpriteRight == null)   arrowSpriteRight = Resources.Load<Sprite>("ChemistryHUD/ArrowRight");
        if (heatSprite == null)          heatSprite = Resources.Load<Sprite>("ChemistryHUD/Heat");
        if (electrolysisSprite == null)  electrolysisSprite = Resources.Load<Sprite>("ChemistryHUD/Electrolysis");
        if (stirSprite == null)          stirSprite = Resources.Load<Sprite>("ChemistryHUD/Stir");
    }

    // Applies a custom sprite if set, otherwise the generated fallback.
    // Custom art is shown exactly as drawn (white tint); only the generated
    // fallbacks get the palette colors. Sliced only when the sprite actually
    // has a border (a custom sprite without 9-slicing stays Simple so it is
    // not mangled).
    private static void ApplySprite(Image img, Sprite custom, Sprite fallback, Color fallbackColor)
    {
        img.sprite = custom != null ? custom : fallback;
        bool sliced = custom == null || custom.border != Vector4.zero;
        img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
        img.color = custom != null ? Color.white : fallbackColor;
        img.raycastTarget = false;
    }
    #endregion

    #region Generated sprites (fallback art)

    private static readonly Dictionary<int, Sprite> roundedCache = new Dictionary<int, Sprite>();

    // Rounded white rectangle with a sliced border, generated per radius so
    // every UI part gets its own corner size without any asset on disk.
    // Fallback icons for the condition buttons when no custom sprite is
    // set: a flame (HEAT), a bolt (ELECTROLYSIS), a swirl (STIR) - drawn
    // into a texture like every other generated fallback in this HUD.
    private static readonly Dictionary<string, Sprite> conditionIconCache = new Dictionary<string, Sprite>();

    private static Sprite ConditionIconSprite(string name)
    {
        Sprite cached;
        if (conditionIconCache.TryGetValue(name, out cached) && cached != null)
            return cached;

        int s = 64;
        Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color clear = new Color(0, 0, 0, 0);
        Color hot = new Color(1f, 0.55f, 0.15f);
        Color bolt = new Color(0.55f, 0.8f, 1f);
        Color swirl = new Color(0.6f, 0.9f, 0.7f);

        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                Color col = clear;
                if (name == "BtnHeat")
                {
                    // yy = 0 ở đỉnh, yy = 1 ở đáy để ngọn lửa nhọn lên trên
                    float cx = s * 0.5f;
                    float w = Mathf.Abs(x - cx) / (float)s;
                    float yy = 1f - y / (float)s;
                    if (yy > 0.12f && yy < 0.90f && w < (yy - 0.1f) * 0.42f) col = hot;
                    if (yy > 0.35f && yy < 0.88f && w < (yy - 0.35f) * 0.18f) col = new Color(1f, 0.85f, 0.4f);
                }
                else if (name == "BtnElectrolysis")
                {
                    float cx = s * 0.5f;
                    bool inBolt = (x > cx - 6 && x < cx + 6 && y > s * 0.75f)
                               || (x > cx + 4 && x < cx + 16 && y > s * 0.45f && y < s * 0.75f)
                               || (x > cx - 8 && x < cx + 4 && y > s * 0.25f && y < s * 0.45f)
                               || (x > cx - 6 && x < cx + 6 && y < s * 0.25f);
                    if (inBolt) col = bolt;
                }
                else
                {
                    float dx = x - s * 0.5f, dy = y - s * 0.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Atan2(dy, dx);
                    float spiral = Mathf.Sin((r / s * 12f + a * 2f) * Mathf.PI);
                    if (r < s * 0.42f && spiral > 0.55f) col = swirl;
                }
                tex.SetPixel(x, y, col);
            }
        }
        tex.Apply();
        tex.name = "ChemistryHUD_" + name + "_icon";

        Sprite sp = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 64f);
        conditionIconCache[name] = sp;
        return sp;
    }

    internal static Sprite RoundedSprite(int radius)
    {
        radius = Mathf.Clamp(radius, 1, 30);
        Sprite sp;
        if (roundedCache.TryGetValue(radius, out sp) && sp != null) return sp;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        Color fill = Color.white;
        Color empty = new Color(1f, 1f, 1f, 0f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int nx = Mathf.Min(x, size - 1 - x);
                int ny = Mathf.Min(y, size - 1 - y);
                bool inside;
                if (nx >= radius || ny >= radius) inside = true;
                else
                {
                    int dx = radius - nx;
                    int dy = radius - ny;
                    inside = dx * dx + dy * dy <= radius * radius;
                }
                tex.SetPixel(x, y, inside ? fill : empty);
            }
        }
        tex.Apply();

        sp = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
            100f, 0u, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        roundedCache[radius] = sp;
        return sp;
    }

    private static Sprite circleSprite;

    // Hard circle with a soft edge, for the substance color swatch.
    private static Sprite CircleSprite()
    {
        if (circleSprite != null) return circleSprite;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - (size - 1) * 0.5f;
                float dy = y - (size - 1) * 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / (size * 0.5f);
                float a = d <= 0.90f ? 1f : Mathf.Clamp01((1f - d) / 0.10f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();

        circleSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        return circleSprite;
    }

    private static Sprite generatedGlowSprite;

    // Radial falloff, for the soft glow behind the selected slot.
    private static Sprite GlowSprite()
    {
        if (generatedGlowSprite != null) return generatedGlowSprite;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - (size - 1) * 0.5f;
                float dy = y - (size - 1) * 0.5f;
                float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / (size * 0.5f));
                float a = 1f - d;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        }
        tex.Apply();

        generatedGlowSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        return generatedGlowSprite;
    }

    private static Sprite leftArrowSprite;
    private static Sprite rightArrowSprite;

    // A solid triangle for the side arrows (points left or right). White,
    // tinted by the Image; edges are 2x2 supersampled so they stay smooth.
    private static Sprite ArrowSprite(bool left)
    {
        Sprite cached = left ? leftArrowSprite : rightArrowSprite;
        if (cached != null) return cached;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        float apexX = left ? 12f : 52f;
        float baseX = left ? 52f : 12f;
        Vector2 a = new Vector2(apexX, 32f);
        Vector2 b = new Vector2(baseX, 11f);
        Vector2 c = new Vector2(baseX, 53f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float coverage = 0f;
                for (int sx = 0; sx < 2; sx++)
                    for (int sy = 0; sy < 2; sy++)
                        if (PointInTriangle(new Vector2(x + 0.25f + 0.5f * sx, y + 0.25f + 0.5f * sy), a, b, c))
                            coverage += 0.25f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, coverage));
            }
        }
        tex.Apply();

        Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        if (left) leftArrowSprite = sp; else rightArrowSprite = sp;
        return sp;
    }

    private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
        float d2 = (c.x - b.x) * (p.y - b.y) - (c.y - b.y) * (p.x - b.x);
        float d3 = (a.x - c.x) * (p.y - c.y) - (a.y - c.y) * (p.x - c.x);
        bool hasNeg = d1 < 0f || d2 < 0f || d3 < 0f;
        bool hasPos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(hasNeg && hasPos);
    }

    internal static Font GetUiFont()
    {
        Font f = null;
        try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
        if (f == null)
        {
            try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
        }
        return f;
    }
    #endregion
}
