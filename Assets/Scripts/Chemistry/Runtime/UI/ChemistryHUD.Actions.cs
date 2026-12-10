using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

// ChemistryHUD (partial) - button actions: equip, drop, onClick re-wiring, sounds.
// Part of the ChemistryHUD partial class - see ChemistryHUD.cs for the map.

public partial class ChemistryHUD : MonoBehaviour
{
    #region Actions (equip / drop / sounds)
    //
    // Keyboard input is NOT here: the team's own scripts keep the keyboard
    // bindings; this region is only what a click on one of our buttons does.
    // Every button is a normal Unity Button wired with onClick - one input
    // route for PC and mobile alike.

    private void EquipSlot(int index)
    {
        if (inventory == null) return;
        // Same call the 1/2/3 keys make. Tapping the already-equipped slot
        // unequips it (their code toggles).
        inventory.EquipItem(index);
        // equipping is another action: every selection highlight ends
        // (only HÚT / BƠM keep one alive)
        ClearBottleSelection();
        ClearBeakerSelection();
    }

    private void DropFromHand()
    {
        if (inventory == null) return;
        inventory.DropCurrentItem();
        ClearBottleSelection();   // another action: the highlight ends
        ClearBeakerSelection();
    }

// ---- onClick re-wiring ----
// AddListener creates RUNTIME listeners: they are NOT saved into the
// scene or prefab. A hierarchy built by the editor menu therefore has
// EMPTY onClick after every domain reload (entering Play). This runs
// at Start and attaches every handler again, no matter how the
// hierarchy was created (menu, prefab, or runtime build).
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
    WireChildButton(conditionPanelRect, "BtnHeat", OnConditionHeatClicked);
    WireChildButton(conditionPanelRect, "BtnElectrolysis", OnConditionElectrolysisClicked);
    WireChildButton(conditionPanelRect, "BtnStir", OnConditionStirClicked);

    // these two delegates are also runtime-only and vanish on reload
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

    // One safe wrapper around the team's sound methods: their AudioManager
    // does not null-check its clips, so one unassigned clip would throw
    // every time it fired. A failure switches sounds off for this session
    // instead of spamming errors.
    private void PlaySound(Action sound, string what)
    {
        if (!playSounds || audio == null || sound == null) return;
        try
        {
            sound();
        }
        catch (Exception)
        {
            if (!soundWarned)
            {
                soundWarned = true;
                Debug.LogWarning("[ChemistryHUD] Playing the '" + what + "' sound failed - probably " +
                    "an unassigned clip on the AudioManager. HUD sounds are off until the next Play.");
            }
            playSounds = false;
        }
    }
    #endregion

}
