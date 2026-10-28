using UnityEngine;
using UnityEngine.InputSystem;

// Local cabinet interaction; reuses the project's existing door animation logic.
public sealed class LabCabinetInteraction : MonoBehaviour
{
    public DoorController[] doors;
    public float reach = 2.1f;
    void Update()
    {
        if (Keyboard.current == null || !Keyboard.current.eKey.wasPressedThisFrame) return;
        var camera = Camera.main;
        if (!camera || Vector3.Distance(camera.transform.position, transform.position + Vector3.up) > reach) return;
        var direction=(transform.position+Vector3.up-camera.transform.position).normalized;
        if(Vector3.Dot(camera.transform.forward,direction)<.6f)return;
        foreach(var door in doors)if(door)door.ToggleDoor();
    }
}
