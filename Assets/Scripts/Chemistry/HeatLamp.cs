using UnityEngine;

public class HeatLamp : MonoBehaviour
{
    [SerializeField] private GameObject flameLightObject;

    private ConditionController condition;
    private bool isLight;
    private AudioManager audio;

    private void Awake()
    {
        if (audio == null)
            audio = FindAnyObjectByType<AudioManager>();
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
        if (isLight) audio.PlayHeatLoop();
        else audio.StopHeatLoop();

        if (flameLightObject != null && flameLightObject != gameObject)
            flameLightObject.SetActive(isLight);

        if (condition == null)
            condition = FindAnyObjectByType<ConditionController>();
        if (condition != null)
            condition.SetConditionHeat();
    }
}