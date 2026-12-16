using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

// ChemistryHUD (partial) - widget builders and their handlers: condition panel
// (heat/electrolysis/stir), side arrows, table panel, popup; small helpers.

public partial class ChemistryHUD : MonoBehaviour
{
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

}
