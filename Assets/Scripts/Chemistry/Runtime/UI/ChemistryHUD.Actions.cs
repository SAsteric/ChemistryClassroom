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
public partial class ChemistryHUD : MonoBehaviour
{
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
}
