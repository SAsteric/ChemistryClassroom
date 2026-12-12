using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

// ChemistryHUD (partial) - one input route for PC + mobile: EventSystem repair,
// direct-click fallback, world taps, amount-field typing.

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
            Debug.Log("[ChemistryHUD] No EventSystem in the scene - created one with the "
                + ActiveInputBackendName() + " module (UI clicks work now).");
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
    private static void FixEventSystemModule(GameObject esGO)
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
            Debug.Log("[ChemistryHUD] EventSystem had a legacy StandaloneInputModule on an "
                + "Input-System-only project - every UI click was dead. Swapped in "
                + "InputSystemUIInputModule (same GameObject).");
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
            Debug.Log("[ChemistryHUD] EventSystem was running InputSystemUIInputModule while the "
                + "project runs on the LEGACY Input Manager - every UI click was dead. Swapped in "
                + "StandaloneInputModule (same GameObject).");
        }
        else if (esGO.GetComponent<StandaloneInputModule>() == null)
        {
            esGO.AddComponent<StandaloneInputModule>();
            Debug.Log("[ChemistryHUD] EventSystem had no input module - added StandaloneInputModule.");
        }
#endif
    }

    #endregion

}
