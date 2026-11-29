using UnityEngine;

public class HeatLamp : MonoBehaviour
{
    [SerializeField] private GameObject flameLightObject;

    private ConditionController condition;
    private bool isLight;

    private void Awake()
    {
        if (flameLightObject == null)
        {
            Light l = GetComponentInChildren<Light>(true);
            if (l != null) flameLightObject = l.gameObject;
        }

        isLight = flameLightObject != null && flameLightObject.activeSelf;
    }

    public void TurnLight()
    {
        isLight = !isLight;

        if (flameLightObject != null && flameLightObject != gameObject)
            flameLightObject.SetActive(isLight);

        if (condition == null)
            condition = FindAnyObjectByType<ConditionController>();
        if (condition != null)
            condition.SetConditionHeat();
    }
}