using System.Collections.Generic;
using UnityEngine;

public class ElectrolysisController : MonoBehaviour
{
    [SerializeField] private ConditionController condition;
    [SerializeField] private ElectrolysisVisual visual;

    private bool isElectrolysis;

    public bool IsElectrolysisOn => isElectrolysis;

    private void Awake()
    {
        isElectrolysis = false;

        if (condition == null)
            condition = FindAnyObjectByType<ConditionController>();

        if (visual == null)
            visual = FindAnyObjectByType<ElectrolysisVisual>();
    }

    public void TurnElectricApplication()
    {
        isElectrolysis = !isElectrolysis;

        if (condition == null)
            condition = FindAnyObjectByType<ConditionController>();

        if (condition != null)
            condition.SetConditionElectrolysis();
        if (visual == null)
            visual = FindAnyObjectByType<ElectrolysisVisual>();

        if (visual != null)
        {
            if (isElectrolysis)
                visual.Play();
            else
                visual.Stop();
        }

        Debug.Log($"Trạng thái điện phân: {(isElectrolysis ? "BẬT" : "TẮT")}");
    }
}