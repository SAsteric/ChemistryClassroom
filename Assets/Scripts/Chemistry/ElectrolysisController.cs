using UnityEngine;

public class ElectrolysisController : MonoBehaviour
{

    private ConditionController condition;
    private bool isElectrolysis;

    private void Awake()
    {

        isElectrolysis = false;
    }

    public void TurnElectricApplication()
    {
        isElectrolysis = !isElectrolysis;

        if (condition == null)
            condition = FindAnyObjectByType<ConditionController>();
        if (condition != null)
            condition.SetConditionElectrolysis();
    }
}
