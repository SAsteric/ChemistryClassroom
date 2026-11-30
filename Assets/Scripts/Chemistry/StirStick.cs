using NUnit.Framework;
using System.Collections;
using Unity.VisualScripting;
using UnityEngine;

public class StirStick : MonoBehaviour
{
    [Header("Cấu hình khuấy tự động")]
    public Transform centerOfBeaker; // Kéo Empty Object ở tâm miệng cốc vào đây

    [SerializeField] private GameObject StirRod;
    public float stirDuration = 2.5f;  // Thời gian khuấy (giây)
    public float stirRadius = 0.03f;   // Bán kính vòng xoay bên trong cốc
    public float stirSpeed = 8f;       // Tốc độ xoay tròn
    public float tiltAngle = 15f;      // Độ nghiêng của gậy khi khuấy

    private BeakerController beakerController;
    private ConditionController condition;
    private Vector3 initialPosition;
    private Quaternion initialRotation;
    private bool isStirring = false;

    private void Start()
    {
        condition = FindAnyObjectByType<ConditionController>();
        initialPosition = transform.position;
        initialRotation = transform.rotation;

        beakerController = FindAnyObjectByType<BeakerController>();
        centerOfBeaker = beakerController.GetComponentInChildren<Transform>();

        StirRod.SetActive(false);
    }

    public void StartStirring()
    {
        if (isStirring || centerOfBeaker == null) return;

        StartCoroutine(AutoStirRoutine());
    }

    private IEnumerator AutoStirRoutine()
    {
        StirRod.SetActive(true);
        isStirring = true;

        if (condition != null)
            condition.SetConditionStir();

        float elapsedTime = 0f;

        while (elapsedTime < stirDuration)
        {
            elapsedTime += Time.deltaTime;
            float angle = elapsedTime * stirSpeed;

            Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * stirRadius;
            transform.position = centerOfBeaker.position + offset;

            transform.rotation = Quaternion.Euler(Mathf.Sin(angle) * tiltAngle, 0f, -Mathf.Cos(angle) * tiltAngle);

            yield return null;
        }

        if (condition != null)
            condition.SetConditionStir();

        transform.position = initialPosition;
        transform.rotation = initialRotation;
        isStirring = false;
        StirRod.SetActive(false);
    }
}
