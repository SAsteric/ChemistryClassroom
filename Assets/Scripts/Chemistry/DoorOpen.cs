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

    private Transform leftTrans;
    private Transform rightTrans;
    private Quaternion leftClosedRot;
    private Quaternion rightClosedRot;
    private Quaternion leftOpenRot;
    private Quaternion rightOpenRot;
    private Coroutine rotateRoutine;

    public bool isOpen;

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
    }

    public void Open()
    {
        StartRotate(leftOpenRot, rightOpenRot);
        isOpen = !isOpen;
    }

    public void Close()
    {
        StartRotate(leftClosedRot, rightClosedRot);
        isOpen = !isOpen;
    }

    private void StartRotate(Quaternion targetLeft, Quaternion targetRight)
    {
        if (rotateRoutine != null)
        {
            StopCoroutine(rotateRoutine);
        }

        rotateRoutine = StartCoroutine(RotateDoorsRoutine(targetLeft, targetRight));
    }

    private IEnumerator RotateDoorsRoutine(Quaternion targetLeft, Quaternion targetRight)
    {
        Quaternion startLeft = leftTrans != null ? leftTrans.localRotation : Quaternion.identity;
        Quaternion startRight = rightTrans != null ? rightTrans.localRotation : Quaternion.identity;

        float elapsed = 0f;
        float safeDuration = Mathf.Max(0.01f, duration);

        while (elapsed < safeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / safeDuration);

            float smoothT = t * t * (3f - 2f * t);

            if (leftTrans != null)
                leftTrans.localRotation = Quaternion.Lerp(startLeft, targetLeft, smoothT);

            if (rightTrans != null)
                rightTrans.localRotation = Quaternion.Lerp(startRight, targetRight, smoothT);

            yield return null;
        }

        if (leftTrans != null)
            leftTrans.localRotation = targetLeft;

        if (rightTrans != null)
            rightTrans.localRotation = targetRight;

        rotateRoutine = null;
    }
}