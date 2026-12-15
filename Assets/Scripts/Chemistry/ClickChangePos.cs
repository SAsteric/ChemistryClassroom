using UnityEngine;

public class ClickChangePos : MonoBehaviour
{
    public Vector3 normalPos;
    public Vector3 readyPos;
    public bool hasMiniGas = false;

    private void Awake()
    {
        AirConduct_Normal();
    }
    public void AirConduct_Normal()
    {
        this.transform.position = normalPos;
    }
    public void AirConduct_ReadyPos()
    {
        this.transform.position = readyPos;
    }
}
