using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

// ChemistryHUD (partial) - per-frame updates: inventory slots, item name card,
// pickup indicator, drop button, side arrows, hints, toasts, camera state.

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
            if (s == null || s.icon == null || s.button == null) continue;   // hierarchy edited by hand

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
                    flash[i] = 0.6f;   // short white pop on the new item
                    PlaySound(audio.NewItemFound, "pickup");
                }
            }

            // Grayed out while empty, fully visible while filled. Custom slot
            // art is shown as drawn (no recolor); its selection reads from
            // the glow + the scale pop below.
            // Machine zoom (lamp / electrolysis close-up): the whole
            // inventory row fades out and stops taking clicks - "the
            // inventory hides itself whenever the cam focuses on a machine".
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

    private void UpdateCard()
    {
        // Machine zoom: the item name card slides away with the inventory row.
        if (machineZoom) cardOpen = false;

        PickupItem equipped = Equipped();

        if (equipped != cardItem)
        {
            bool hadItem = cardItem != null;
            cardItem = equipped;
            if (equipped != null)
            {
                FillCard(equipped);
                cardTimer = cardHoldTime;
                cardOpen = true;
                PlaySound(audio.PlaceItemSound, "equip");
            }
            else
            {
                cardOpen = false;
                if (hadItem) PlaySound(audio.ButtonClick, "drop");
            }
        }

        if (cardOpen)
        {
            cardTimer -= Time.unscaledDeltaTime;
            if (cardTimer <= 0f) cardOpen = false;   // slide away, screen stays clear
        }

        if (cardRect == null) return;

        // Slides between its saved open position (cardRestY) and a spot
        // fully above the screen edge. X is never written, so the card can
        // be parked anywhere horizontally by moving it in the scene.
        float targetY = cardOpen ? cardRestY : cardRect.sizeDelta.y + 26f;
        Vector2 p = cardRect.anchoredPosition;
        p.y = Mathf.Lerp(p.y, targetY, Time.unscaledDeltaTime * 10f);
        cardRect.anchoredPosition = p;
        cardGroup.alpha = Mathf.Lerp(cardGroup.alpha, cardOpen && !machineZoom ? 1f : 0f, Time.unscaledDeltaTime * 10f);
    }

    private void FillCard(PickupItem item)
    {
        SubstanceData sub = SubstanceOf(item);
        string name = sub != null ? sub.DisplayName : item.itemName;
        string formula = sub != null ? sub.Formula : "";

        // A carried bottle also shows how much is left in it.
        BottleController bottle = item.GetComponent<BottleController>();
        if (bottle != null && bottle.CurrentVolume > 0.01f)
            formula = string.IsNullOrEmpty(formula) ? VolumeInfo(bottle.CurrentVolume)
                : formula + "   -   " + VolumeInfo(bottle.CurrentVolume);

        if (string.IsNullOrEmpty(name)) name = formula;
        if (string.IsNullOrEmpty(name)) name = "ITEM";

        bool hasFormula = !string.IsNullOrEmpty(formula);

        if (cardName != null)
        {
            cardName.text = name;
            cardName.alignment = hasFormula ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
        }
        if (cardFormula != null)
        {
            cardFormula.text = formula;
            cardFormula.gameObject.SetActive(hasFormula);
        }
        if (cardSwatch != null)
        {
            cardSwatch.gameObject.SetActive(sub != null);
            if (sub != null)
                cardSwatch.color = sub.isColorless ? new Color(0.80f, 0.88f, 0.96f) : sub.color;
        }
    }

    // The camera all screen-point raycasts go through. NEVER a stale
    // Camera.main: while the player sits at the table or the rack, the
    // team's PlayerController switches to THEIR table/rack cameras, and a
    // cached Camera.main would fire taps through the wrong one. Resolve
    // the ACTIVE camera fresh every frame instead:
    //   - while at the table/rack, the camera currently RENDERING wins
    //     (their switch methods enable one camera at a time);
    //   - walking around, the player's own camera (their PlayerController
    //     re-parents it, so any Camera.main-ish lookup is right then).
    private Camera ResolveActiveCamera()
    {
        bool seated = player != null && (player.isOnTable || player.isOnDisplayRackSide);
        if (seated)
        {
            // whichever camera actually rendered this frame is the view the
            // player is tapping in - the table cam, the rack cam, or during
            // a switch the one that just took over
            if (Camera.current != null) return Camera.current;
            Camera rendering = null;
            foreach (Camera c in Camera.allCameras)
            {
                if (c == null || !c.isActiveAndEnabled || c.targetTexture != null) continue;
                if (rendering == null || (c.depth >= rendering.depth)) rendering = c;
            }
            if (rendering != null) return rendering;
        }
        // walking (or unknown): the player's camera; their PlayerController
        // keeps it parented to the player, so fall back through
        // player.cam -> Camera.main in that order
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

    // Seated at the lab table (their PlayerController's PUBLIC isOnTable
    // flag): the crosshair pickup raycast is OFF. At the table the team's
    // own mouse selection owns the screen, so this raycast must not keep
    // shining whatever happens to sit in the middle of the table camera,
    // on top of the selection glow. Fade the label out, drop any hover
    // outline left over from walking mode, and skip the raycast entirely
    // until the player leaves the table. The bottle SELECTION outline is
    // a separate layer (OutlineBottle) and is never touched here.
    if (player != null && player.isOnTable)
    {
        indicatorAlpha = Mathf.MoveTowards(indicatorAlpha, 0f, Time.unscaledDeltaTime * 8f);
        if (indicatorGroup != null) indicatorGroup.alpha = indicatorAlpha;
        if (indicatorName != null) indicatorName.text = "";
        if (indicatorInfo != null) indicatorInfo.text = "";
        if (keycapImage != null) keycapImage.gameObject.SetActive(false);
        if (badgeImage != null) badgeImage.gameObject.SetActive(false);
        inspectComponent = null;
        UpdateHoverOutline(null);   // drop the glow, keep the selection outline
        return;
    }

    if (viewCam == null)
    {
        indicatorAlpha = 0f;
        if (indicatorGroup != null) indicatorGroup.alpha = 0f;
        UpdateHoverOutline(null);   // NEW: no camera = nothing to highlight
        return;
    }

    float range = interact != null ? interact.interactRange : 3f;
    PickupItem target = null;
    string inspectName = null;
    string inspectInfo = null;
    inspectComponent = null;        // NEW: reset what the crosshair is on
    Ray ray = viewCam.ViewportPointToRay(new Vector2(0.5f, 0.5f));
    RaycastHit hit;
    if (Physics.Raycast(ray, out hit, range))
    {
        target = hit.collider != null ? hit.collider.GetComponent<PickupItem>() : null;
        if (target == null && hit.collider != null)
            InspectTarget(hit.collider, ref inspectName, ref inspectInfo);
    }
    if (target != null) inspectComponent = target;   // NEW: pickup items highlight too

    bool touch = IsTouchDevice;
    bool showPickup = target != null;
    bool showInspect = !showPickup && inspectName != null;
    if (indicatorName != null)
    {
        if (showPickup)
        {
            SubstanceData sub = SubstanceOf(target);
            string name = sub != null ? sub.DisplayName : target.itemName;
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
    // At the table, bottles use the selection outline only.
    bool isTableBottle = player != null && player.isOnTable && inspectComponent != null
        && inspectComponent.GetComponentInParent<BottleController>() != null;
    UpdateHoverOutline(isTableBottle ? null : inspectComponent);
}

    // Chemistry objects the crosshair can rest on without them being
    // pick-up-able: reagent bottles, the mixing beaker and the pipet. They
    // get a name and a detail line.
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

    // PipetController's held substance and volume are read the same way
    // the inventory fields are read (their script is never touched).
    // NOTE: the lookups accept ANY visibility. The team made heldVolumeMl
    // PUBLIC in their Dec 9 update ("HeatLamp, Map, pipet, beakerPosOn,
    // SelectBottle") - a NonPublic-only GetField then returned null, every
    // volume read came back 0 ml, and the BƠM button kept saying the pipet
    // was empty even while it held 25 ml of NaOH (sucking worked because
    // the suck route never reads the volume). Same trap as the onCam1 /
    // onCam2 lookup in ReadCamState - fixed the same way.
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

    // BeakerController's current volume is read the same way the inventory
    // fields are read (any visibility - private today, public tomorrow, the
    // lookup must survive either; their script is never touched).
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
        // Touch only: on PC the Q key drops, and the hints line says so.
        // Hidden at the machine zoom together with the inventory row.
        bool show = IsTouchDevice && Equipped() != null && !machineZoom;
        dropAlpha = Mathf.MoveTowards(dropAlpha, show ? 1f : 0f, Time.unscaledDeltaTime * 8f);
        if (dropGroup == null) return;
        dropGroup.alpha = dropAlpha;
        bool on = dropAlpha > 0.5f;
        dropGroup.interactable = on;
        dropGroup.blocksRaycasts = on;

        if (dropRect == null) return;

        // Slides up from below the screen edge to its saved position. X is
        // never written, so the button can be parked anywhere by moving it.
        Vector2 p = dropRect.anchoredPosition;
        p.y = Mathf.Lerp(-(dropRect.sizeDelta.y + 20f), dropRestY, dropAlpha);
        dropRect.anchoredPosition = p;
    }

    // The two side arrows fade in only while the player is at the lab
    // table, and fade out everywhere else so they never block clicks.
    // TRUE when the left/right arrow has somewhere to take the player.
    // The view chain is: rack <- table1 <-> table2 -> rack, plus a machine
    // zoom (heatlamp / electrolysis) reached from table2. So:
    // - on the rack (display): LEFT goes to table1? no - from the rack,
    //   LEFT is a no-op in their PlayerController (OnSwitchSideLeft does
    //   nothing from display), and RIGHT goes back to table1.
    // - on table1: LEFT -> display rack, RIGHT -> table2.
    // - on table2: LEFT -> table1, RIGHT -> nothing (their OnSwitchSideRight
    //   has no case for cam2: it falls through silently).
    // - on a machine zoom (onEquipment - the heatlamp / electrolysis machine
    //   close-up their BeakerPosOnTable switches to): LEFT -> table2 (cam2),
    //   the table both machines sit on - the team's request; RIGHT -> nothing
    //   (dead end, like table2's right).
    private bool CanMoveLeft(bool? cam1, bool? cam2, bool? display, bool? equipment)
    {
        if (player == null) return false;
        if (equipment == true) return true;                  // machine zoom -> table2 (cam2)
        if (cam1 == true) return true;                       // table1 -> rack
        if (cam2 == true) return true;                       // table2 -> table1
        if (display == true) return false;                      // rack: no left move (their rule)
        return !player.isOnDisplayRackSide;                  // unknown state: allow
    }

    private bool CanMoveRight(bool? cam1, bool? cam2, bool? display, bool? equipment)
    {
        if (player == null) return false;
        if (equipment == true) return false;                 // machine zoom: LEFT is the way back
        if (cam1 == true) return true;                       // table1 -> table2
        if (display == true) return true;                    // rack -> table1
        if (cam2 == true) return false;                      // table2: dead end
        return !player.isOnDisplayRackSide;
    }

    // PLAIN buttons, no fade machinery: an arrow is either on screen or
    // SetActive(false). A dead-end direction hides its arrow; the whole
    // layer hides while walking. The Button + Image components are the
    // only moving parts - onClick does the work, the Image draws the look.
    private void UpdateSideButtons(bool shown, bool leftAvailable, bool rightAvailable)
    {
        if (arrowLeftRect != null) arrowLeftRect.gameObject.SetActive(shown && leftAvailable);
        if (arrowRightRect != null) arrowRightRect.gameObject.SetActive(shown && rightAvailable);
    }

    // One of the arrows was clicked (by tap, click, or the team's own
    // keyboard binding forwarding here). Mirrors the team's OnScreenLeft /
    // OnScreenRight logic exactly, calling only their PUBLIC switch
    // methods; their own input bindings are never touched.
    public void OnSideArrowClicked(bool left)
    {
        if (player == null || !player.isOnTable) return;
        // one tap = one switch: swallow the EventSystem echo of this tap,
        // but only AFTER a real fire - never before (that self-cancel bug
        // is what made the arrows feel dead on touch).
        PlaySound(audio.ButtonClick, "arrow");

        bool? cam1 = null, cam2 = null, display = null, equipment = null;
        ReadCamState(ref cam1, ref cam2, ref display, ref equipment);

        if (left)
        {
            if (equipment == true) player.SwitchToCamTable2();   // machine zoom -> cam2, the table with both machines
            else if (cam1 == true) player.SwitchToCamDisplayStand();
            else if (cam2 == true) player.SwitchToCamTable1();
            else if (player.isOnDisplayRackSide) { /* no left move from the rack */ }
            else player.SwitchToCamTable1();   // fallback: unknown table side
        }
        else
        {
            if (equipment == true) { /* machine zoom: LEFT is the way back */ }
            else if (cam1 == true) player.SwitchToCamTable2();
            else if (display == true || player.isOnDisplayRackSide) player.SwitchToCamTable1();
            else player.SwitchToCamTable2();   // fallback: unknown table side
        }
    }

    // Reads the team's camera flags (onCam1 / onCam2 / onDisplay /
    // onEquipment - the two onCam flags and onEquipment are public in their
    // current PlayerController, onDisplay is still private, so the lookup
    // accepts either visibility). Entries stay
    // null when the fields were renamed; the arrows then fall back to the
    // public isOnDisplayRackSide flag (display <-> table still works, only
    // the two table sides become ambiguous).
    private void ReadCamState(ref bool? cam1, ref bool? cam2, ref bool? display, ref bool? equipment)
    {
        if (player == null) return;
        if (fOnCam1 == null)
        {
            Type t = typeof(PlayerController);
            // NonPublic alone found nothing once the team made onCam1/onCam2
            // public (onDisplay is still private) - every arrow then took the
            // unknown-state fallback and the left arrow became a no-op.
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

    // Crosshair visibility follows the table state EVERY FRAME instead of
    // hooking their enter/exit routes (PlayerController.EnterTableMode /
    // ExitTableMode only run on the routes that call them - any other entry
    // or exit path left the crosshair stuck on screen). Reading the public
    // isOnTable flag once per frame covers every route, whichever
    // PlayerController version is in the project.
    private void SyncCrosshairToTableState(bool onTable)
    {
        // no player = no table state to follow (a menu scene): leave the
        // crosshair to whoever owns it there
        if (!hideCrosshairAtTable || player == null) return;
        if (crosshair == null)
        {
            // resolve at most once per SECOND, not per frame (GameObject.Find
            // walks the scene); the retry also picks the object up if it only
            // appears or activates later
            if (Time.unscaledTime < nextCrosshairFind) return;
            nextCrosshairFind = Time.unscaledTime + 1f;

            // their PlayerController may hold the reference (the delivered
            // version has a public crosshair field); otherwise find by name
            FieldInfo fCross = typeof(PlayerController).GetField("crosshair",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            crosshair = fCross != null
                ? fCross.GetValue(player) as GameObject
                : null;
            if (crosshair == null) crosshair = GameObject.Find("CrossHair");
            if (crosshair == null) crosshair = FindCrosshairByFuzzyName();
            if (crosshair == null) return;   // not in this scene (yet)
        }
        bool want = !onTable;   // visible while walking, hidden while seated
        if (crosshair.activeSelf != want) crosshair.SetActive(want);
    }
    private float nextCrosshairFind;

    // Last automatic step: any object whose name contains "crosshair"
    // (case-insensitive), active or not. GameObject.Find needs the EXACT
    // name and only sees active objects - one capital letter off and the
    // crosshair fix silently did nothing, which is how this bug reported
    // itself. The inspector field stays the manual override for anything
    // this still cannot find (e.g. a crosshair drawn by code with no
    // object of its own - drag the object holding that script in).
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

        // The team moved to the Input System, so the HUD cannot look the
        // real bindings up - the hint text is one editable field instead.
        string hint = string.IsNullOrEmpty(pcKeyHints) ? "" : pcKeyHints;
        if (hint != lastHint)
        {
            lastHint = hint;
            hintText.text = hint;
        }
    }

    // The reaction toast: fades in when a reaction fires, fades out a few
    // seconds later.
    private void UpdateToast()
    {
        if (toastGroup == null) return;
        if (toastTimer > 0f) toastTimer -= Time.unscaledDeltaTime;
        toastGroup.alpha = Mathf.MoveTowards(
            toastGroup.alpha, toastTimer > 0f ? 1f : 0f, Time.unscaledDeltaTime * 6f);
    }

    // Plain text toast, used by the table panel for small guidance
    // ("Chưa chọn chai!"): reuses the reaction toast's visual.
    private void ShowTextToast(string message)
    {
        if (toastGroup == null) return;
        if (toastText != null) toastText.text = message;
        toastTimer = 2f;
    }

    // A reaction just started in one of the team's beakers (their log line
    // said so). Their BeakerController logs BEFORE consuming the reactants,
    // so the beaker still holds them: look up which reaction fits and show
    // its real equation. Falls back to a plain toast if anything is missing.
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

    // Reads each beaker's private contents + condition and asks their
    // ReactionDatabase which reaction fits right now. First hit wins.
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

}
