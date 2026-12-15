using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

public sealed class LabTapWater : MonoBehaviour
{
    [SerializeField] private Transform handle;
    [SerializeField] private Collider handleTarget;
    [SerializeField] private GameObject water;
    [SerializeField] private Vector3 localAxis = Vector3.right;
    private Quaternion closedRotation;
    private bool open;
    private float angle;
    private LabSinkWaterVisual sinkVisual;
    private BeakerController beaker;

    private void Awake()
    {
        beaker = FindAnyObjectByType<BeakerController>();
        closedRotation = handle.localRotation;
        water.SetActive(false);
        sinkVisual = LabSinkWaterVisual.Create(water.transform);
    }

    private void Update()
    {
        var mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame &&
            (Cursor.lockState == CursorLockMode.Locked || EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
        {
            var camera = Camera.main;
            if (camera != null)
            {
                var ray = Cursor.lockState == CursorLockMode.Locked
                    ? camera.ViewportPointToRay(new Vector3(.5f, .5f, 0))
                    : camera.ScreenPointToRay(mouse.position.ReadValue());
                if (Physics.Raycast(ray, out var hit, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.collider == handleTarget)
                {
                    Toggle();
                    beaker.isCleaning = !beaker.isCleaning;
                }
            }
        }

        sinkVisual?.Tick(open, Time.deltaTime);
        angle = Mathf.MoveTowards(angle, open ? 90f : 0f, 540f * Time.deltaTime);
        handle.localRotation = closedRotation * Quaternion.AngleAxis(angle, localAxis);
    }

    private void OnDestroy() => sinkVisual?.Dispose();

    public void Toggle()
    {
        open = !open;
        water.SetActive(open);
    }
}
