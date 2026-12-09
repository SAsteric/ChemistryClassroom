using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

// ChemistryHUD (partial) - the extract/dispense panel at the lab table: bottle
// selection, pickup popup, SUCK / BƠM amount handling. Part of ChemistryHUD.

public partial class ChemistryHUD : MonoBehaviour
{
    #region Table panel (extract-liquid UI at the lab table)
    //
    // WHAT THIS IS: the missing piece of the team's pipeline. Their scripts
    // had the whole flow - SelectBottle picks a bottle, BottleController.
    // ExtractLiquid -> PipetController.SuckFromBottle / DispenseToBeaker ->
    // BeakerController - but NOTHING ever showed a UI for it, so at the
    // table's camera the player had no way to extract or pour anything.
    // This panel is that UI: tap a bottle (outline highlight), read what is
    // in the pipet / beaker, choose an amount, SUCK / DISPENSE.
    //
    // WHERE: bottom-right, shown ONLY in table mode (isOnTable). Buttons are
    // handled by the direct-input block, like every other HUD button.

    // TRUE while the table panel is on screen (fade past half).
    private bool TablePanelIsOpen
    {
        get { return tableGroup != null && tableGroup.alpha > 0.5f; }
    }

    // ---- visibility: fade in/out with the rack view ----
    private void UpdateTablePanel(bool shown)
    {
        if (tableGroup == null) return;
        tableGroup.alpha = Mathf.MoveTowards(tableGroup.alpha, shown ? 1f : 0f, Time.unscaledDeltaTime * 8f);
        bool on = tableGroup.alpha > 0.5f;
        tableGroup.interactable = on;
        tableGroup.blocksRaycasts = on;

        if (on) UpdateTablePanelTexts();
        // the outline follows the selection while the panel is open (their
        // old script makes selections with no outline of its own)
        if (on) SyncOutlineToSelection();

        // LEAVING the rack (panel closing): clear BOTH the selection and
        // its outline - the lit-bottle bug was the outline never being
        // told the selection context ended. Also drop the selection so a
        // later visit starts clean instead of pouring from a ghost bottle.
        if (!shown && (hudSelection != null || outlinedBottle != null))
        {
            hudSelection = null;
            OutlineBottle(outlinedBottle, false);
        }
    }

    // The panel's live readout: selected bottle, pipet fill, beaker fill.
    // The widget is now just the input bar + two buttons, so there are no
    // label texts to keep up to date - but the SYNC still matters: this is
    // what reads their pipet/beaker state every frame the panel is open
    // and refreshes the input's placeholder (their defaultSuckAmount)
    // while the field is empty.
    private void UpdateTablePanelTexts()
    {
        SyncAmountsToTheirPipet();
        PrefillEmptyField(amountInput);
    }

    // While the field is EMPTY its placeholder shows their default ml
    // (defaultSuckAmount - the same default their own UI uses), so the
    // two buttons always have a visible, meaningful amount. The moment the
    // player types, their digits win; clearing the field brings the
    // placeholder back.
    private void PrefillEmptyField(InputField field)
    {
        if (field == null) return;
        float theirDefault = pipet != null ? Mathf.Max(1f, pipet.defaultSuckAmount) : 1f;
        string hint = Mathf.RoundToInt(theirDefault) + " ml";
        // writes the PLACEHOLDER label (visible only while the value is
        // empty) - never the value label, which now renders the typed
        // digits itself
        Text ph = field.placeholder as Text;
        if (ph != null && ph.text != hint) ph.text = hint;
    }

    // ---- tap a bottle in the world = select it ----
    //
    // Runs for taps that did NOT hit a HUD button (bottles sit in the 3D
    // world, not on our canvas). Works exactly like their Attack binding,
    // but from the finger position, and on PC it needs no click on the
    // panel - any click on a bottle selects it.
    private void TryTapSelectBottle(Vector2 screenPos)
    {
        if (viewCam == null) return;
        // same rule as the pickup tap: never steal clicks that are on ANY
        // UI (ours or the team's) - those belong to that UI
        if (PointerIsOverAnyUi(screenPos)) return;
        Ray ray = viewCam.ScreenPointToRay(screenPos);
        if (!Physics.Raycast(ray, out RaycastHit hit))
        {
            ClearBottleSelection();   // tap on empty space = deselect
            return;
        }
        BottleController bottle = hit.collider.GetComponentInParent<BottleController>();
        if (bottle == null)
        {
            ClearBottleSelection();   // tap on a non-bottle object = deselect
            return;
        }

        // Prefer THEIR script so both input routes stay in sync (their
        // Attack key + this tap route the same selection state); fall back
        // to the HUD-owned selection when their script is the old version
        // or missing entirely.
        if (SelectBottleThrough(bottle)) return;
        hudSelection = bottle;
        OutlineBottle(bottle, true);
    }

    // ---- the missing rack UI: tap an item ON THE RACK, then confirm ----
    //
    // A tap on the 3D world NEVER picks anything up on its own anymore.
    // It only opens a small confirmation popup (NHẶT / BỎ QUA) centered on
    // the tapped item; NHẶT then runs their public AddItem - the same call
    // their Take key makes. Their files are never touched. Bottles WITHOUT
    // a PickupItem (spawner bottles) are still handled by
    // TryTapSelectBottle (select for the pipet flow).
    //
    // The tap is skipped entirely when the pointer is over ANY UI element
    // (ours OR the team's): clicks that land on their rack/table buttons
    // are theirs, and double-firing pickups from behind their UI was the
    // rack-mode bug.
    private void TryTapPickupItem(Vector2 screenPos)
    {
        if (inventory == null || viewCam == null) return;
        if (PointerIsOverAnyUi(screenPos)) return;

        Ray ray = viewCam.ScreenPointToRay(screenPos);
        if (!Physics.Raycast(ray, out RaycastHit hit, PickupTapRange)) return;

        PickupItem item = hit.collider != null
            ? hit.collider.GetComponentInParent<PickupItem>() : null;
        if (item == null) return;

        // their AddItem drops silently when the inventory is full: warn first
        if (!InventoryHasSpace())
        {
            ShowTextToast("Túi đồ đã đầy!");
            PlaySound(audio.ButtonClick, "pickup-full");
            return;
        }

        OpenPickupPopup(item, hit.point);
    }

    // TRUE when ANY canvas UI (ours or the team's) is under this screen
    // point. Uses the EventSystem's raycast so it sees every registered
    // GraphicRaycaster - including the team's rack and table UIs - without
    // the HUD knowing anything about their objects.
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
        // ignore non-graphic hits the event system may include (3D physics
        // "event raycasters" etc.) - only canvas graphics count as UI here
        for (int i = 0; i < uiRaycastList.Count; i++)
            if (uiRaycastList[i].module is GraphicRaycaster) return true;
        return false;
    }
    private PointerEventData currentPointerData;
    private readonly List<RaycastResult> uiRaycastList = new List<RaycastResult>();

    // ---- the pickup confirmation popup ----
    //
    // Shown by OpenPickupPopup; hidden by its buttons, by picking the item
    // up through another route (their Take key), or by tapping elsewhere.
    private void OpenPickupPopup(PickupItem item, Vector3 worldPos)
    {
        if (pickupPopupRect == null) return;
        pendingPickup = item;

        // title = their item name (falls back to a plain label)
        if (popupTitle != null)
        {
            string n = !string.IsNullOrEmpty(item.itemName) ? item.itemName : "Vật phẩm";
            if (popupTitle.text != n) popupTitle.text = n;
        }

        // place it near the tapped item's screen position (clamped on screen)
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
        PlaySound(audio.ButtonClick, "popup");
    }

    private void ClosePickupPopup()
    {
        if (popupGroup == null) return;
        popupGroup.alpha = 0f;
        popupGroup.interactable = false;
        popupGroup.blocksRaycasts = false;
        pendingPickup = null;
    }

    // NHẶT (pick up) on the popup: their public AddItem - no file touched.
    public void OnPickupConfirmClicked()
    {
        if (pendingPickup == null) { ClosePickupPopup(); return; }
        if (!InventoryHasSpace())
        {
            ShowTextToast("Túi đồ đã đầy!");
            return;
        }
        inventory.AddItem(pendingPickup);      // their public API
        PlaySound(audio.NewItemFound, "pickup");
        ClosePickupPopup();
    }

    public void OnPickupCancelClicked()
    {
        ClosePickupPopup();
    }

    // the item waiting on the popup's NHẶT (null when the popup is closed)
    private PickupItem pendingPickup;

    // TRUE while the pickup popup is on screen (fade past half).
    private bool PickupPopupIsOpen
    {
        get { return popupGroup != null && popupGroup.alpha > 0.5f; }
    }

    // TRUE when at least one of their three slots is empty.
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
        // fallback: their AddItem logs and does nothing when full; let it
        // run and rely on the player seeing the item did not disappear
        return true;
    }

    // their private field "inventory" (the PickupItem[] slots), cached
    private FieldInfo invArrayField;
    private float PickupTapRange
    {
        get { return interact != null ? interact.interactRange * 1.5f : 4.5f; }
    }

    private FieldInfo GetInventoryArray()
    {
        if (invArrayField != null || inventory == null) return invArrayField;
        invArrayField = typeof(InventoryManager).GetField("inventory",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return invArrayField;
    }

    // ---- panel actions (both input routes end here, like EquipSlot) ----

    // Two amounts, two steppers: how much to SUCK OUT of the selected
    // bottle into the pipet, and how much to POUR from the pipet into the
    // beaker. Their SelectBottle panel had ONE InputField for both; here
    // each row shows its own value so the player sees exactly what each
    // button will do before pressing it.

    // Once per session: adopt THEIR public defaultSuckAmount as both
    // steppers' starting value (their PipetController field, public).
    // The amount comes from the ONE field the player types into. An empty
    // or invalid field falls back to their defaultSuckAmount - the same
    // default their own UI uses, never our own invented number.
    private void SyncAmountsToTheirPipet()
    {
        float theirDefault = pipet != null ? Mathf.Max(1f, pipet.defaultSuckAmount) : 1f;
        suckAmountMl = ParseField(amountInput, theirDefault);
        pourAmountMl = suckAmountMl;
    }

    // Reads a legacy InputField: typed digits win; empty/bad text = fallback.
    private static float ParseField(InputField field, float fallback)
    {
        if (field == null) return fallback;
        if (float.TryParse(field.text.Trim(), out float v) && v > 0f) return v;
        return fallback;
    }

    public void OnSuckClicked()
    {
        SyncAmountsToTheirPipet();
        BottleController sel = SelectedBottle();
        if (sel == null)
        {
            ShowTextToast("Chưa chọn chai! Tap vào một chai trước.");
            PlaySound(audio.ButtonClick, "suck");
            return;
        }

        // THEIR route first: push our ml into their TMP input field and
        // call their public handler - their parsing, their PipetController
        // calls, their logging all run as if the player used their UI.
        if (RunThroughTheirSelectBottle(sel, suckAmountMl, true)) { ClearAmountField(); return; }

        // fallback (their script missing or old version): direct call
        if (pipet == null) return;
        pipet.SuckFromBottle(sel, suckAmountMl);
        ClearAmountField();
        PlaySound(audio.PlayLiqidSound, "suck");
    }

    // Their SelectBottle clears amountInputField.text after every move;
    // the shared field does the same here (empty = default on next press).
    private void ClearAmountField()
    {
        if (amountInput != null) amountInput.text = "";
    }

    public void OnPourClicked()
    {
        SyncAmountsToTheirPipet();
        if (pipet == null || beaker == null) return;

        // THEIR route first (see OnSuckClicked); the pipet must actually
        // hold liquid, their handler has no empty-pipet toast of its own.
        if (PipetVolume(pipet) <= 0.01f)
        {
            ShowTextToast("Ống bơm trống! HÚT trước.");
            PlaySound(audio.ButtonClick, "pour");
            return;
        }
        if (RunThroughTheirSelectBottle(null, pourAmountMl, false)) { ClearAmountField(); return; }

        pipet.DispenseToBeaker(beaker, pourAmountMl);
        ClearAmountField();
        PlaySound(audio.PlayLiqidSound, "pour");
    }

    // Push an amount into their SelectBottle's TMP_InputField and call their
    // public OnSuckButtonClicked / OnDispenseButtonClicked. TRUE = their
    // code ran it. For suck, the selected bottle is pushed through their
    // private bottleController field first, so their handler works on the
    // bottle OUR panel selected. Reflection is cached once.
    private FieldInfo fTheirInputField;
    private MethodInfo mTheirSuck;
    private MethodInfo mTheirPour;
    private MethodInfo mTheirPickup;
    private bool theirHandlersCached;

    private bool RunThroughTheirSelectBottle(BottleController bottle, float amountMl, bool suck)
    {
        if (selectBottle == null) return false;
        CacheTheirHandlers();
        CacheBottleBridge();
        if (suck && mTheirSuck == null) return false;
        if (!suck && mTheirPour == null) return false;

        // their handler reads this field - set it to OUR amount
        if (fTheirInputField != null && amountMl > 0f)
        {
            object fieldObj = fTheirInputField.GetValue(selectBottle);
            if (fieldObj != null)
            {
                // TMPro TMP_InputField: .text is a public property
                PropertyInfo pText = fieldObj.GetType().GetProperty("text");
                if (pText != null) pText.SetValue(fieldObj, Mathf.RoundToInt(amountMl).ToString());
            }
        }

        if (suck)
        {
            // their handler uses THEIR private bottleController - write the
            // bottle our panel selected into it (their Attack-key route
            // reselects on every mouse click; only trust it for THIS call)
            if (bottle != null && fSelectedBottle != null)
                fSelectedBottle.SetValue(selectBottle, bottle);
            mTheirSuck.Invoke(selectBottle, null);
            return true;
        }
        mTheirPour.Invoke(selectBottle, null);
        return true;
    }

    private void CacheTheirHandlers()
    {
        if (theirHandlersCached) return;
        theirHandlersCached = true;
        Type t = typeof(SelectBottle);
        fTheirInputField = t.GetField("amountInputField",
            BindingFlags.Instance | BindingFlags.NonPublic);
        mTheirSuck = t.GetMethod("OnSuckButtonClicked",
            BindingFlags.Instance | BindingFlags.Public);
        mTheirPour = t.GetMethod("OnDispenseButtonClicked",
            BindingFlags.Instance | BindingFlags.Public);
    }

    // The +/- steppers cycle the amounts: 1,2,5,10,20,25,50 ml.
    // stepWhich: 0 = the SUCK row (bottle -> pipet), 1 = the POUR row
    // (pipet -> beaker).

    // ------------------------------------------------------------------
    // SelectBottle bridge (reflection, version-proof)
    //
    // Their SelectBottle script exists in two versions in the wild:
    //   OLD: private field "bottleController" - no public API at all
    //   NEW: public property "SelectedBottle" + public method "Select()"
    // The HUD must compile against EITHER one (the team may not have
    // replaced the file yet), so every access goes through this bridge.
    // Priority: their public API -> their private field -> HUD-owned state.
    // ------------------------------------------------------------------

    // The bottle their script considers selected, or the HUD-OWNED
    // selection when their script is the old version / missing.
    // The panel's selected bottle is the HUD-OWNED selection, full stop.
    // Their SelectBottle.SelectInfront fires on EVERY left mouse click
    // (their Attack binding) - reading their private bottleController showed
    // whatever bottle their ray last crossed, not what OUR panel selected.
    // Their field is written ONLY inside RunThroughTheirSelectBottle, right
    // before we call their handlers.
    private BottleController SelectedBottle()
    {
        return hudSelection;
    }

    // Push a selection into THEIR script (so their Take-key pick-up and the
    // panel agree on one bottle). TRUE when it went through; FALSE means the
    // HUD keeps the selection itself.
    private bool SelectBottleThrough(BottleController bottle)
    {
        CacheBottleBridge();
        if (selectBottle == null) return false;
        if (mSelectBottle != null)
        {
            mSelectBottle.Invoke(selectBottle, new object[] { bottle });
            hudSelection = bottle;
            return true;
        }
        if (fSelectedBottle != null)
        {
            // old script: write their private field directly. Their outline
            // code does not exist in that version, so the HUD paints it.
            fSelectedBottle.SetValue(selectBottle, bottle);
            hudSelection = bottle;
            return true;
        }
        return false;
    }

    // Clears the current bottle selection from BOTH sides (the HUD's own
    // state and, when their script has the API for it, their SelectBottle
    // selection too) and drops the outline. Used when a world tap lands on
    // empty space or a non-bottle object while the panel is open - the
    // selection used to stick until the panel itself closed.
    private void ClearBottleSelection()
    {
        if (hudSelection == null && outlinedBottle == null && selectBottle == null) return;
        // push the deselect into THEIR script when it supports being set
        // (public Select(null) or the old private field) so their state and
        // the panel agree there is no bottle selected
        CacheBottleBridge();
        if (selectBottle != null)
        {
            // their handler body is unknown - a throw here would break every
            // later step of the tap pipeline, so guard the call
            try
            {
                if (mSelectBottle != null) mSelectBottle.Invoke(selectBottle, new object[] { null });
                else if (fSelectedBottle != null) fSelectedBottle.SetValue(selectBottle, null);
            }
            catch (Exception) { /* their Select(null) threw - HUD-side clear still runs */ }
        }
        hudSelection = null;
        OutlineBottle(outlinedBottle, false);
    }

    // Finds which of the two SelectBottle APIs the compiled project has.
    private void CacheBottleBridge()
    {
        if (bottleBridgeCached) return;
        bottleBridgeCached = true;
        Type t = typeof(SelectBottle);
        mSelectBottle = t.GetMethod("Select",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (mSelectBottle == null)
            fSelectedBottle = t.GetField("bottleController",
                BindingFlags.Instance | BindingFlags.NonPublic);
    }
    #endregion

}
