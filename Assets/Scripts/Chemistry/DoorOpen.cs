using System.Collections;
using UnityEngine;

public class DoorOpen : MonoBehaviour
{
    [Header("Cánh cửa")]
    public GameObject DoorLeft;
    public GameObject DoorRight;
    [Header("Cấu hình góc & thời gian xoay")]
    [SerializeField] private float openAngleY = 120f;
    [SerializeField] private float duration = 0.6f;
    [Header("Vị trí nút tương tác (tùy chọn)")]
    [Tooltip("Bỏ trống để tự lấy tâm của hai cánh cửa khi đóng.")]
    [SerializeField] private Transform interactionAnchor;

    private Transform leftTrans, rightTrans;
    private Quaternion leftClosedRot, rightClosedRot, leftOpenRot, rightOpenRot;
    private Coroutine rotateRoutine;
    private Vector3 localInteractionCenter;
    public bool isOpen;
    public int LastInteractionFrame { get; private set; } = -1;
    public Vector3 InteractionCenter => interactionAnchor != null
        ? interactionAnchor.position : transform.TransformPoint(localInteractionCenter);

    private void Awake()
    {
        isOpen = false;
        if (DoorLeft != null)
        {
            leftTrans = DoorLeft.transform;
            leftClosedRot = leftTrans.localRotation;
            leftOpenRot = leftClosedRot * Quaternion.Euler(0f, openAngleY, 0f);
        }
        if (DoorRight != null)
        {
            rightTrans = DoorRight.transform;
            rightClosedRot = rightTrans.localRotation;
            rightOpenRot = rightClosedRot * Quaternion.Euler(0f, -openAngleY, 0f);
        }
        Bounds bounds = new Bounds(transform.position, Vector3.zero);
        bool found = false;
        foreach (GameObject door in new[] { DoorLeft, DoorRight })
        {
            if (door == null) continue;
            foreach (Renderer renderer in door.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is ParticleSystemRenderer) continue;
                if (!found) { bounds = renderer.bounds; found = true; }
                else bounds.Encapsulate(renderer.bounds);
            }
        }
        if (!found && leftTrans != null && rightTrans != null)
            bounds.center = (leftTrans.position + rightTrans.position) * .5f;
        localInteractionCenter = transform.InverseTransformPoint(bounds.center);
    }

    // Old UnityEvents and PlayerController continue calling Open and Close.
    // Explicit states + a frame guard prevent the E key and HUD from toggling twice.
    public void Open() { SetOpen(true); }
    public void Close() { SetOpen(false); }
    public void Toggle() { SetOpen(!isOpen); }
    private void SetOpen(bool value)
    {
        if (!isActiveAndEnabled || value == isOpen || LastInteractionFrame == Time.frameCount) return;
        LastInteractionFrame = Time.frameCount;
        isOpen = value;
        if (rotateRoutine != null) StopCoroutine(rotateRoutine);
        rotateRoutine = StartCoroutine(RotateDoorsRoutine(
            value ? leftOpenRot : leftClosedRot,
            value ? rightOpenRot : rightClosedRot));
    }
    private IEnumerator RotateDoorsRoutine(Quaternion targetLeft, Quaternion targetRight)
    {
        Quaternion startLeft = leftTrans != null ? leftTrans.localRotation : Quaternion.identity;
        Quaternion startRight = rightTrans != null ? rightTrans.localRotation : Quaternion.identity;
        float elapsed = 0f, safeDuration = Mathf.Max(.01f, duration);
        while (elapsed < safeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / safeDuration);
            t = t * t * (3f - 2f * t);
            if (leftTrans != null) leftTrans.localRotation = Quaternion.Lerp(startLeft, targetLeft, t);
            if (rightTrans != null) rightTrans.localRotation = Quaternion.Lerp(startRight, targetRight, t);
            yield return null;
        }
        if (leftTrans != null) leftTrans.localRotation = targetLeft;
        if (rightTrans != null) rightTrans.localRotation = targetRight;
        rotateRoutine = null;
    }
    private void OnDisable()
    {
        if (rotateRoutine != null) StopCoroutine(rotateRoutine);
        rotateRoutine = null;
    }
}
