using UnityEngine;

public class ConditionController : MonoBehaviour
{
    private BeakerController beaker;
    private bool isHeat = false;
    private bool isElectrolysis = false;
    private bool isStir = false;
    private void Start()
    {
        beaker = FindAnyObjectByType<BeakerController>();
    }
    public void SetConditionHeat()
    {
        if (beaker != null)
        {
            isHeat = !isHeat;
            beaker.SetCondition(ReactionCondition.Heat, isHeat);
        }
    }
    public void SetConditionElectrolysis()
    {
        if (beaker != null)
        {
            isElectrolysis = !isElectrolysis;
            beaker.SetCondition(ReactionCondition.Electricity, isElectrolysis);
        }
    }
    public void SetConditionStir()
    {
        if (beaker != null)
        {
            isStir = !isStir;
            beaker.SetCondition(ReactionCondition.Stir, isStir);
        }
    }
}
