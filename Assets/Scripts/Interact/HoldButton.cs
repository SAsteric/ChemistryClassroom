using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;

public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    [SerializeField] private UnityEvent onHoldStart = new UnityEvent();
    [SerializeField] private UnityEvent onHoldEnd = new UnityEvent();
    private bool isHolding;
    private int holdingPointer;
    private Func<bool> canHold;
    public bool IsHolding => isHolding;

    private AudioManager audio;
    private void Awake()
    {
        audio = FindAnyObjectByType<AudioManager>();
    }

    // Cho phép HUD tạo nút ở runtime mà vẫn dùng chính HoldButton của team.
    public void Bind(UnityAction start, UnityAction end, Func<bool> guard = null)
    {
        CancelHold();
        if (onHoldStart == null) onHoldStart = new UnityEvent();
        if (onHoldEnd == null) onHoldEnd = new UnityEvent();
        onHoldStart.AddListener(start);
        onHoldEnd.AddListener(end);
        canHold = guard;
    }
    public void OnPointerDown(PointerEventData eventData)
    {
        if (PauseMenu.BlocksGameplayInput) return;
        if (isHolding || eventData.button != PointerEventData.InputButton.Left ||
            (canHold != null && !canHold())) return;
        holdingPointer = eventData.pointerId;
        isHolding = true;
        onHoldStart?.Invoke();
        audio.PlayReactionGas();
    }
    public void OnPointerUp(PointerEventData eventData)
    {
        if (isHolding && eventData.pointerId == holdingPointer) { CancelHold();audio.StopGas(); }
    }
    public void CancelHold()
    {
        if (!isHolding) return;
        isHolding = false;
        onHoldEnd?.Invoke();
    }
    private void Update()
    {
        if (isHolding && canHold != null && !canHold()) CancelHold();
    }
    private void OnDisable() => CancelHold();
    private void OnApplicationFocus(bool focus) { if (!focus) CancelHold(); }
    private void OnApplicationPause(bool paused) { if (paused) CancelHold(); }

    public bool HasLegacyGasEvent()
    {
        if (onHoldStart == null) return false;
        for (int i = 0; i < onHoldStart.GetPersistentEventCount(); i++)
            if (onHoldStart.GetPersistentTarget(i) is SelectBottle &&
                onHoldStart.GetPersistentMethodName(i) == "StartPour") return true;
        return false;
    }
}
