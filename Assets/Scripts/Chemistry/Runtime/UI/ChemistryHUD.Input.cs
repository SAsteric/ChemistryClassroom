using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Input, inventory actions and table interactions.
public partial class ChemistryHUD : MonoBehaviour
{
    #region Input (one route for PC and mobile)
    //
    // WHY IT IS THIS SMALL: Unity's EventSystem + InputSystemUIInputModule
    // (or the legacy StandaloneInputModule) already turns mouse clicks and
    // touches into the SAME onClick calls - there is nothing mobile-only to
    // reimplement. The HUD's ONLY two jobs here:
    //   1. make sure an EventSystem exists at all (a prefab dropped into a
    //      scene with none has dead buttons), and
    //   2. catch taps that land on the 3D WORLD (select a bottle, pick an
    //      item off the rack) - but never taps that land on ANY UI element,
    //      ours or the team's.
    // Everything ignores timeScale (works while paused).

    // Runs from Update. Buttons are normal Unity Buttons wired with onClick;
    // this watches world taps AND runs the direct-click fallback (see
    // DirectClickFallback) so our canvas is usable even when the scene's
    // EventSystem is still broken by someone else's script.
    private void ProcessDirectInput()
    {
        EnsureEventSystem();

        // One primary pointer, read through whichever backend is active.
        // The old code called legacy Input.* unconditionally - in a project
        // set to Input System (New) ONLY that call THROWS every frame, which
        // aborted this whole Update loop after this point and froze the
        // HUD's remaining updates (slots, card, panel).
        if (PrimaryPointerPressedThisFrame(out Vector2 tapPos))
        {
            if (!DirectClickFallback(tapPos)) HandleWorldTap(tapPos);

            // a tap that landed OUTSIDE the amount field always drops its
            // keyboard focus: the tap went to a button, the world, or the
            // team's UI, so the field must stop eating the number keys
            if (amountFieldFocused && !PointerInsideAmountField(tapPos))
                SetAmountFocus(amountInput, false);
        }
    }

    // ---- backend-safe input reads ----
    // Every hardware read goes through compile symbols: ENABLE_INPUT_SYSTEM
    // / ENABLE_LEGACY_INPUT_MANAGER are defined by Unity for the ACTIVE
    // backend only (both in "Both" mode), so exactly the right code path
    // compiles in every project and nothing ever throws.
    // One tap source (mouse or the primary touch), whichever backend runs.
    private bool PrimaryPointerPressedThisFrame(out Vector2 pos)
    {
        pos = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Mouse m = UnityEngine.InputSystem.Mouse.current;
        if (m != null && m.leftButton.wasPressedThisFrame)
        {
            pos = m.position.ReadValue();
            return true;
        }
        UnityEngine.InputSystem.Touchscreen ts = UnityEngine.InputSystem.Touchscreen.current;
        if (ts != null && ts.primaryTouch.press.wasPressedThisFrame)
        {
            pos = ts.primaryTouch.position.ReadValue();
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetMouseButtonDown(0)) { pos = Input.mousePosition; return true; }
        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch t = Input.GetTouch(i);
            if (t.phase == TouchPhase.Began) { pos = t.position; return true; }
        }
#endif
        return false;
    }

    // Typed characters for the amount field: digits + backspace only.
    // New backend: keys polled one by one; legacy backend: Input.inputString.
    private string ReadTypedCharsThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null)
        {
            for (int i = 0; i < AmountDigitKeys.Length; i++)
            {
                UnityEngine.InputSystem.Controls.KeyControl kc = kb[AmountDigitKeys[i]];
                if (kc != null && kc.wasPressedThisFrame) return AmountDigitChars[i].ToString();
            }
            if (kb.backspaceKey.wasPressedThisFrame) return "\b";
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        string s = Input.inputString;
        if (!string.IsNullOrEmpty(s)) return s;
#endif
        return "";
    }
    private bool EnterPressedThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) return true;
#endif
        return false;
    }
    private bool EscapePressedThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Escape)) return true;
#endif
        return false;
    }
#if ENABLE_INPUT_SYSTEM
    private static readonly UnityEngine.InputSystem.Key[] AmountDigitKeys =
    {
        UnityEngine.InputSystem.Key.Digit1, UnityEngine.InputSystem.Key.Digit2, UnityEngine.InputSystem.Key.Digit3,
        UnityEngine.InputSystem.Key.Digit4, UnityEngine.InputSystem.Key.Digit5, UnityEngine.InputSystem.Key.Digit6,
        UnityEngine.InputSystem.Key.Digit7, UnityEngine.InputSystem.Key.Digit8, UnityEngine.InputSystem.Key.Digit9,
        UnityEngine.InputSystem.Key.Digit0,
        UnityEngine.InputSystem.Key.Numpad1, UnityEngine.InputSystem.Key.Numpad2, UnityEngine.InputSystem.Key.Numpad3,
        UnityEngine.InputSystem.Key.Numpad4, UnityEngine.InputSystem.Key.Numpad5, UnityEngine.InputSystem.Key.Numpad6,
        UnityEngine.InputSystem.Key.Numpad7, UnityEngine.InputSystem.Key.Numpad8, UnityEngine.InputSystem.Key.Numpad9,
        UnityEngine.InputSystem.Key.Numpad0,
    };
    private static readonly char[] AmountDigitChars =
    {
        '1','2','3','4','5','6','7','8','9','0',
        '1','2','3','4','5','6','7','8','9','0',
    };
#endif

    // ---- THE typing engine for the amount field ----
    // The field itself is readOnly: uGUI's own keyboard path
    // (OnUpdateSelected) drains the legacy IMGUI event queue, which is EMPTY
    // in a project on the new Input System, so a "focused" field never sees
    // a single typed digit there. The HUD is the keyboard instead:
    // digits / backspace / Enter / Escape are read through the backend-safe
    // helpers above and written into the text directly.
    private void DriveAmountFieldTyping()
    {
        InputField inp = amountInput;
        if (inp == null || !TablePanelIsOpen) { amountFieldFocused = false; return; }

        // the EventSystem may have selected the field on its own (working
        // module route): adopt that as focus so typing starts no matter
        // which route delivered the click
        if (!amountFieldFocused)
        {
            bool externallyFocused = inp.isFocused
                || (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == inp.gameObject);
            if (externallyFocused) amountFieldFocused = true;
        }
        if (!amountFieldFocused) return;

        if (EscapePressedThisFrame())
        {
            inp.text = "";
            PrefillEmptyField(inp);
            SetAmountFocus(inp, false);
            return;
        }
        if (EnterPressedThisFrame())
        {
            SyncAmountsToTheirPipet();   // commit: the typed value becomes the amount
            SetAmountFocus(inp, false);   // de-focus; the value stays
            return;
        }

        string typed = ReadTypedCharsThisFrame();
        if (string.IsNullOrEmpty(typed)) return;
        for (int i = 0; i < typed.Length; i++)
        {
            char c = typed[i];
            if (c == '\b')
            {
                if (inp.text.Length > 0) inp.text = inp.text.Substring(0, inp.text.Length - 1);
            }
            else if (c >= '0' && c <= '9')
            {
                if (inp.text.Length < 4) inp.text = inp.text + c;   // cap 9999 ml
            }
        }
    }

    // Pause releases the text caret without changing the amount or a selection.
    internal void ReleaseAmountFocusForPause()
    {
        if (amountInput != null) SetAmountFocus(amountInput, false);
    }

    // Focus bookkeeping for the amount field (caret + selection feedback).
    private void SetAmountFocus(InputField inp, bool on)
    {
        amountFieldFocused = on;
        if (inp == null) return;
        if (on)
        {
            inp.ActivateInputField();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(inp.gameObject);
        }
        else
        {
            inp.DeactivateInputField();
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == inp.gameObject)
                EventSystem.current.SetSelectedGameObject(null);
        }
    }
    private bool amountFieldFocused;

    // Is the pointer over the amount field right now? (overlay and camera
    // canvases both work: a null world camera means overlay)
    private bool PointerInsideAmountField(Vector2 pos)
    {
        InputField inp = amountInput;
        RectTransform r = inp != null ? inp.transform as RectTransform : null;
        if (r == null || !TablePanelIsOpen) return false;
        return RectTransformUtility.RectangleContainsScreenPoint(r, pos, canvas != null ? canvas.worldCamera : null);
    }

    // LAST-RESORT CLICK PATH, run BEFORE world-tap handling: our own
    // canvas's GraphicRaycaster finds the Button / InputField under the
    // pointer, and we invoke it ourselves. This keeps EVERY HUD button and
    // the ml input usable even when the scene's EventSystem is broken by
    // another script (wrong module, module removed at runtime, ...). When
    // the EventSystem works, Unity's own click handling fires instead -
    // this fallback sees the press FIRST (Update order) and the EventSystem
    // click still lands on the same button, so both paths agree. Returns
    // true when it consumed the tap (a UI element was hit).
    private bool DirectClickFallback(Vector2 screenPos)
    {
        if (canvas == null) return false;
        GraphicRaycaster ray = canvas.GetComponent<GraphicRaycaster>();
        if (ray == null) return false;

        // one cached PointerEventData forever; GraphicRaycaster.Raycast only
        // needs its position. If the scene has no EventSystem at all, a tiny
        // header-only one is created ONCE just to construct the data (no
        // module: the fallback invokes buttons directly, it never needs to
        // process a module itself).
        if (clickPointerData == null)
        {
            EventSystem es = EventSystem.current;
            if (es == null)
            {
                if (clickTempEs == null)
                {
                    GameObject esGo = new GameObject("TempEventSystem");
                    clickTempEs = esGo.AddComponent<EventSystem>();
                }
                es = clickTempEs;
            }
            clickPointerData = new PointerEventData(es);
        }
        PointerEventData ped = clickPointerData;
        ped.position = screenPos;
        ped.pointerPress = null;
        ped.pointerDrag = null;
        ped.pointerEnter = null;
        clickRaycastList.Clear();
        ray.Raycast(ped, clickRaycastList);
        if (clickRaycastList.Count == 0) return false;

        // FIRST hit only: the topmost graphic decides the click
        GameObject hitGo = clickRaycastList[0].gameObject;
        InputField inputField = hitGo.GetComponentInParent<InputField>();
        if (inputField != null)
        {
            // Tap = focus the field (caret + selection). The TYPING itself
            // is driven by DriveAmountFieldTyping: under the new Input System
            // a uGUI InputField never receives typed digits on its own, so
            // the HUD feeds the keys into the text by hand.
            if (inputField == amountInput)
                SetAmountFocus(inputField, true);
            else
            {
                inputField.ActivateInputField();
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(inputField.gameObject);
            }
            return true;
        }
    Button button = hitGo.GetComponentInParent<Button>();
    if (button != null && button.interactable && button.gameObject.activeInHierarchy)
    {
        // A healthy EventSystem fires this same button on pointer-up.
        // Invoking here too would run EVERY click twice (equip toggles
        // straight back off, heat/stir toggle on then off).
        if (!EventSystemHasWorkingModule())
            button.onClick.Invoke();
        return true;
    }
        return false;   // graphic hit, but nothing interactive -> world tap can proceed
    }
    private PointerEventData clickPointerData;
    private EventSystem clickTempEs;
    private readonly List<RaycastResult> clickRaycastList = new List<RaycastResult>();

    // One tap on the world: maybe close the popup, maybe open the pickup
    // card, maybe select a bottle. All of them skip when the tap is over
    // any UI (ours or the team's) - those clicks belong to that UI.
    private void HandleWorldTap(Vector2 screenPos)
    {
        if (PointerIsOverAnyUi(screenPos)) return;
        if (PickupPopupIsOpen) ClosePickupPopup();
        if (TablePanelIsOpen) TryTapSelectBottle(screenPos);
        else if (player != null && player.isOnTable) TryTapSelectBeaker(screenPos);
        TryTapPickupItem(screenPos);
    }

    // The scene needs an EventSystem for ANY Button (ours or the team's) to
    // receive clicks - and the module must match the project's ACTIVE
    // input mode, not the packages it happens to have installed. A
    // StandaloneInputModule on an Input-System-only project (or the
    // reverse) processes NOTHING: every uGUI click in the game silently
    // does nothing. That mismatch is what made the arrows and the ml
    // input feel dead. Unity defines ENABLE_INPUT_SYSTEM /
    // ENABLE_LEGACY_INPUT_MANAGER per active input backend - we read
    // those instead of guessing, and we REPAIR an existing EventSystem
    // with the wrong module rather than adding a second one.
    private void EnsureEventSystem()
    {
        if (esDone) return;
        esDone = true;

        EventSystem es = FindAnyObjectByType<EventSystem>();
        if (es == null)
        {
            GameObject go = new GameObject("EventSystem");
            es = go.AddComponent<EventSystem>();
            AddModuleForActiveInputBackend(go);
            return;
        }

        // an EventSystem exists: make sure its module can actually process
        // the active backend (a wrong module = every click dead)
        FixEventSystemModule(es.gameObject);
    }

    // TRUE when the scene's EventSystem can actually deliver clicks with
// the ACTIVE input backend. Only then may the fallback skip its invoke.
private static bool EventSystemHasWorkingModule()
{
    EventSystem es = EventSystem.current;
    if (es == null || !es.isActiveAndEnabled) return false;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
    System.Type t = System.Type.GetType(
        "UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
    Behaviour b = t != null ? es.GetComponent(t) as Behaviour : null;
    return b != null && b.enabled;
#else
    StandaloneInputModule m = es.GetComponent<StandaloneInputModule>();
    return m != null && m.enabled;
#endif
}
    private bool esDone;

    // Unity compiles ENABLE_INPUT_SYSTEM / ENABLE_LEGACY_INPUT_MANAGER per
    // the ACTIVE backend in Player Settings, so these symbols never lie -
    // unlike checking whether a package exists (it can be installed while
    // the project still runs on the old backend).
    private static string ActiveInputBackendName()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        return "Input System (new)";
#elif ENABLE_LEGACY_INPUT_MANAGER && !ENABLE_INPUT_SYSTEM
        return "Legacy Input Manager (old)";
#else
        return "Both input backends";
#endif
    }

    // Adds the input module that matches the project's ACTIVE backend.
    // With both backends enabled we use the LEGACY module: this HUD (and
    // the team's scripts it plugs into) read UnityEngine.Input, so legacy
    // is the one that must keep working.
    private static void AddModuleForActiveInputBackend(GameObject esGO)
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        // new-input-only project: the InputSystemUIInputModule is REQUIRED
        esGO.AddComponent(
            System.Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem"));
#elif ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
        esGO.AddComponent<StandaloneInputModule>();
#else
        esGO.AddComponent<StandaloneInputModule>();
#endif
    }

    // A WRONG-module EventSystem is as dead as none at all: swap the
    // module component on the existing object (same GameObject, so any
    // scene wiring to it survives). A no-module EventSystem gets one.
    internal static void FixEventSystemModule(GameObject esGO)
    {
        if (esGO == null) return;
        StandaloneInputModule legacy = esGO.GetComponent<StandaloneInputModule>();
        System.Type newInputModule = System.Type.GetType(
            "UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");

#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        // new input only: the legacy module (if present) processes nothing
        if (legacy != null)
        {
            Destroy(legacy);
            if (esGO.GetComponent(newInputModule) == null && newInputModule != null)
                esGO.AddComponent(newInputModule);
        }
        else if (newInputModule != null && esGO.GetComponent(newInputModule) == null)
            esGO.AddComponent(newInputModule);
#elif ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
        // legacy (or both) active: the NEW-input module processes nothing
        if (newInputModule != null && esGO.GetComponent(newInputModule) != null)
        {
            var bad = esGO.GetComponent(newInputModule);
            if (bad != null && bad is Behaviour) Destroy(bad);
            if (esGO.GetComponent<StandaloneInputModule>() == null)
                esGO.AddComponent<StandaloneInputModule>();
        }
        else if (esGO.GetComponent<StandaloneInputModule>() == null)
        {
            esGO.AddComponent<StandaloneInputModule>();
        }
#endif
    }

    #endregion



    // ---- Actions ----

    #region Actions (equip / drop / sounds)
    private void EquipSlot(int index)
    {
        if (inventory == null) return;
        inventory.EquipItem(index);
        ClearBottleSelection();
        ClearBeakerSelection();
    }

    private void DropFromHand()
    {
        if (inventory == null) return;
        inventory.DropCurrentItem();
        ClearBottleSelection();
        ClearBeakerSelection();
    }

    private void WireAllButtons()
    {
        for (int i = 0; i < slots.Count; i++)
        {
            SlotUi s = slots[i];
            if (s == null || s.button == null) continue;
            int index = i;
            s.button.onClick.RemoveAllListeners();
            s.button.onClick.AddListener(delegate { EquipSlot(index); });
        }
        WireButton(dropRect, DropFromHand);
        WireButton(arrowLeftRect, delegate { OnSideArrowClicked(true); });
        WireButton(arrowRightRect, delegate { OnSideArrowClicked(false); });
        WireButton(suckRect, OnSuckClicked);
        WireButton(pourRect, OnPourClicked);
        WireButton(takeRect, OnTakeBottleClicked);
        WireButton(placeRect, OnPlaceBottleClicked);
        WireButton(pickupConfirmRect, OnPickupConfirmClicked);
        WireButton(pickupCancelRect, OnPickupCancelClicked);

        // These three controls are HUD-owned. Map.unity also has persistent
        // Inspector listeners on them. Disable those on the runtime instance
        // so there is exactly one action per click, not two toggles.
        WireConditionControl("BtnHeat", OnConditionHeatClicked);
        WireConditionControl("BtnElectrolysis", OnExistingMachinePowerClicked);
        WireConditionControl("BtnStir", OnConditionStirClicked);
        ResizeConditionControls();

        if (amountInput != null)
        {
            amountInput.onValidateInput = delegate (string text, int charIndex, char addedChar)
            {
                return (addedChar >= '0' && addedChar <= '9') ? addedChar : '\0';
            };
            amountInput.onSubmit.RemoveAllListeners();
            amountInput.onSubmit.AddListener(delegate { amountInput.DeactivateInputField(); });
        }
    }

    private static void WireButton(RectTransform rt, UnityEngine.Events.UnityAction action)
    {
        if (rt == null) return;
        Button b = rt.GetComponent<Button>();
        if (b == null) return;
        b.onClick.RemoveAllListeners();
        b.onClick.AddListener(action);
    }

    private static void WireChildButton(RectTransform parent, string childName,
        UnityEngine.Events.UnityAction action)
    {
        if (parent == null) return;
        WireButton(parent.Find(childName) as RectTransform, action);
    }

    private void WireConditionControl(string childName, UnityEngine.Events.UnityAction action)
    {
        if (conditionPanelRect == null) return;
        Transform child = conditionPanelRect.Find(childName);
        if (child == null) return;
        Button button = child.GetComponent<Button>();
        if (button == null) return;
        for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            button.onClick.SetPersistentListenerState(i, UnityEngine.Events.UnityEventCallState.Off);
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(action);
    }

    // Resize both editor-baked and newly generated HUD hierarchies.
    // Use the same dimensions as HÚT/BƠM/LẤY/ĐẶT. Keep the existing sprites,
    // CanvasScaler, safe-area root and bottom-left alignment.
    private void ResizeConditionControls()
    {
        if (conditionPanelRect == null) return;
        float size = Mathf.Clamp(actionButtonSize, 40f, 160f);
        float gap = Mathf.Max(6f, actionButtonGap);
        conditionPanelRect.anchorMin = conditionPanelRect.anchorMax = Vector2.zero;
        conditionPanelRect.pivot = Vector2.zero;
        conditionPanelRect.localScale = Vector3.one;
        Vector2 margin = tablePanelRect != null ? tablePanelRect.anchoredPosition : new Vector2(-20f, 92f);
        conditionPanelRect.anchoredPosition = new Vector2(Mathf.Abs(margin.x), margin.y);
        conditionPanelRect.sizeDelta = new Vector2(3f * size + 2f * gap, size);
        ResizeConditionControl("BtnStir", 0, size, gap);
        ResizeConditionControl("BtnHeat", 1, size, gap);
        ResizeConditionControl("BtnElectrolysis", 2, size, gap);
    }

    private void ResizeConditionControl(string childName, int column, float size, float gap)
    {
        RectTransform rect = conditionPanelRect.Find(childName) as RectTransform;
        if (rect == null) return;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
        rect.localScale = Vector3.one;
        rect.sizeDelta = new Vector2(size, size);
        rect.anchoredPosition = new Vector2(column * (size + gap), 0f);
        RectTransform icon = rect.Find("Icon") as RectTransform;
        if (icon != null)
        {
            icon.anchorMin = icon.anchorMax = icon.pivot = new Vector2(.5f, .5f);
            icon.localScale = Vector3.one;
            icon.sizeDelta = Vector2.one * (size * .46f);
            icon.anchoredPosition = new Vector2(0f, size * .14f);
            Image image = icon.GetComponent<Image>();
            if (image != null) { image.preserveAspect = true; image.raycastTarget = false; }
        }
        Text label = rect.GetComponentInChildren<Text>(true);
        if (label != null)
        {
            RectTransform labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = new Vector2(1f, 0f);
            labelRect.pivot = new Vector2(.5f, 0f);
            labelRect.sizeDelta = new Vector2(-4f, size * .30f);
            labelRect.anchoredPosition = new Vector2(0f, size * .055f);
            label.fontSize = Mathf.Clamp(Mathf.RoundToInt(size * .20f), 10, 32);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 8;
            label.resizeTextMaxSize = label.fontSize;
            label.raycastTarget = false;
        }
    }

    private void PlaySound(Action sound, string what)
    {
        if (!playSounds || audio == null || sound == null) return;
        try { sound(); }
        catch (Exception)
        {
            if (!soundWarned) soundWarned = true;
            playSounds = false;
        }
    }
    #endregion


    // ---- TablePanel ----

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
