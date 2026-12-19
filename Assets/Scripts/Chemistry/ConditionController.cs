using UnityEngine;

public class ConditionController : MonoBehaviour
{
    private BeakerController beaker;

    private bool isHeat;
    private bool isElectrolysis;
    private bool isStir;

    public bool IsHeatOn => isHeat;
    public bool IsElectrolysisOn => isElectrolysis;
    public bool IsStirring => isStir;

    private void Start()
    {
        ResolveBeaker();
    }

    private void ResolveBeaker()
    {
        if (beaker == null)
        {
            beaker = FindAnyObjectByType<BeakerController>();
        }
    }

    // ==========================================
    // HEATING
    // ==========================================

    public void SetConditionHeat()
    {
        SetHeatActive(!isHeat);
    }

    public void SetHeatActive(bool active)
    {
        ResolveBeaker();

        isHeat = active;

        if (beaker != null)
        {
            beaker.SetCondition(
                ReactionCondition.Heat,
                active
            );
        }
    }

    // ==========================================
    // ELECTROLYSIS
    // ==========================================

    public void SetConditionElectrolysis()
    {
        ElectrolysisController controller =
            FindAnyObjectByType<ElectrolysisController>();

        if (controller != null)
        {
            controller.TurnElectricApplication();
            return;
        }

        SetElectrolysisActive(!isElectrolysis);
    }

    public void SetElectrolysisActive(bool active)
    {
        ResolveBeaker();

        isElectrolysis = active;

        if (beaker != null)
        {
            beaker.SetCondition(
                ReactionCondition.Electricity,
                active
            );
        }
    }

    // ==========================================
    // STIRRING
    // ==========================================

    public void SetConditionStir()
    {
        SetStirActive(!isStir);
    }

    public void SetStirActive(bool active)
    {
        ResolveBeaker();

        isStir = active;

        if (beaker != null)
        {
            beaker.SetCondition(
                ReactionCondition.Stir,
                active
            );
        }
    }
}