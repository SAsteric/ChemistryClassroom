using UnityEngine;

public class ElectrolysisController : MonoBehaviour
{
    [SerializeField] private ConditionController condition;
    [SerializeField] private ElectrolysisVisual visual;

    private bool isElectrolysis;
    public bool IsElectrolysisOn => isElectrolysis;
    public ElectrolysisVisual MachineVisual => ResolveVisual();

    private void Awake()
    {
        isElectrolysis = false;
        ResolveCondition();
        ResolveVisual();
    }

    private void ResolveCondition()
    {
        if (condition == null)
            condition = FindAnyObjectByType<ConditionController>();
    }

    private ElectrolysisVisual ResolveVisual()
    {
        if (visual != null) return visual;
        // Map.unity puts the VFX underneath the machine model.
        visual = GetComponentInChildren<ElectrolysisVisual>(true);
        if (visual != null) return visual;
        visual = GetComponentInParent<ElectrolysisVisual>();
        if (visual != null) return visual;
        // Legacy scenes with a separate visual object: accept a unique match.
        foreach (ElectrolysisVisual candidate in FindObjectsByType<ElectrolysisVisual>())
        {
            if (candidate.gameObject.scene != gameObject.scene) continue;
            if (visual != null) { visual = null; break; }
            visual = candidate;
        }
        return visual;
    }

    public static ElectrolysisController ForVisual(ElectrolysisVisual target)
    {
        if (target == null) return null;
        ElectrolysisController parent = target.GetComponentInParent<ElectrolysisController>();
        if (parent != null && parent.MachineVisual == target) return parent;
        foreach (ElectrolysisController candidate in FindObjectsByType<ElectrolysisController>())
            if (candidate.gameObject.scene == target.gameObject.scene && candidate.MachineVisual == target)
                return candidate;
        return null;
    }

    // Keep the original parameterless UnityEvent API.
    public void TurnElectricApplication()
    {
        SetPower(!isElectrolysis);
    }

    public bool SetPower(bool active)
    {
        ElectrolysisVisual machine = ResolveVisual();
        if (active && (machine == null || !machine.isActiveAndEnabled))
        {
            Debug.LogWarning("[Electrolysis] Chưa tìm thấy ElectrolysisVisual đang hoạt động.", this);
            return false;
        }
        if (isElectrolysis == active) return true;

        isElectrolysis = active;
        ResolveCondition();
        // Explicit setter. Never call SetConditionElectrolysis here:
        // that method delegates back to TurnElectricApplication.
        if (condition != null) condition.SetElectrolysisActive(active);

        if (machine != null)
        {
            if (active)
            {
                machine.ConfigureModeForCurrentFeed();
                machine.Play();
            }
            else machine.Stop();
        }
        Debug.Log($"Trạng thái điện phân: {(isElectrolysis ? "BẬT" : "TẮT")}", this);
        return true;
    }

    // ReceiveSolution stops the old reaction coroutine. If power was already
    // on at the equipment overview, start the reaction with the new feed.
    public void RefreshAfterFeed()
    {
        if (!isElectrolysis) return;
        ElectrolysisVisual machine = ResolveVisual();
        if (machine == null || !machine.isActiveAndEnabled) return;
        machine.Stop();
        machine.ConfigureModeForCurrentFeed();
        machine.Play();
    }
}
