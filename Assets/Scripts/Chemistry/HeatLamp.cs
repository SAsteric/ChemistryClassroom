using Unity.VisualScripting;
using UnityEngine;

public class HeatLamp : MonoBehaviour
{
    private Light light;
    private ConditionController condition;

    private bool isLight = false;
    void Start()
    {
        light = GetComponentInChildren<Light>(true);
        condition = FindAnyObjectByType<ConditionController>();
    }
    public void TurnLight()
    {
        isLight = !isLight;
        if(light != null) light.gameObject.SetActive(isLight);
        if(condition != null) condition.SetConditionHeat();
        Debug.Log("da vat lua");
    }
}
