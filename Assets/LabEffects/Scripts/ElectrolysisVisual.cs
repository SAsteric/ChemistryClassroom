using System.Collections.Generic;
using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class ElectrolysisVisual : MonoBehaviour
{
    public enum Pole { Cathode, Anode }

    [System.Serializable]
    public sealed class Profile
    {
        [Min(0)] public float voltage = 6;
        [Range(0, 1)] public float cathodeBubbles = 0.8f;
        [Range(0, 1)] public float anodeBubbles = 0.4f;
    }

    [SerializeField] private ElectrolysisParticles particles;
    [SerializeField] private ElectrolysisLiquid liquid;
    [SerializeField] private ElectrolysisElectrodes electrodes;
    [SerializeField] private Renderer powerLight;
    [SerializeField] private TMP_Text voltageDisplay;
    [SerializeField] private Profile defaultProfile = new Profile();
    private readonly Dictionary<SubstanceData, float> solutionVolumes = new Dictionary<SubstanceData, float>();
    [SerializeField] private float maxCapacityMl = 250f;
    [SerializeField] private float colorTransitionDuration = 0.5f;

    public void Configure(ElectrolysisParticles particleEffects, ElectrolysisLiquid liquidEffects,
        ElectrolysisElectrodes electrodeEffects, Renderer indicator, TMP_Text display)
    {
        particles = particleEffects;
        liquid = liquidEffects;
        electrodes = electrodeEffects;
        powerLight = indicator;
        voltageDisplay = display;
    }

    private void Start() => ResetVisuals();

    public void Play() => Play(defaultProfile);

    public void Play(Profile profile)
    {
        if (profile == null)
            return;

        SetPowerDisplay(true, profile.voltage);
        SetBubbles(Pole.Cathode, profile.cathodeBubbles);
        SetBubbles(Pole.Anode, profile.anodeBubbles);
        SetSurfaceEffects(Pole.Cathode, profile.cathodeBubbles);
        SetSurfaceEffects(Pole.Anode, profile.anodeBubbles);
    }

    public void Stop()
    {
        if (particles != null) particles.StopEmission();
        if (liquid != null) liquid.FreezeColor();
        SetPowerDisplay(false, 0);
    }

    public void ResetVisuals()
    {
        Stop();
        ClearSolution();
        if (particles != null) particles.Clear();
        if (liquid != null) liquid.ResetLiquid();
        if (electrodes != null) electrodes.ResetElectrodes();
    }

    /// <summary>Sủi bọt khí.</summary>
    public void SetBubbles(Pole pole, float intensity)
    {
        if (particles != null) particles.SetBubbles(pole, intensity);
    }

    /// <summary>Hiệu ứng bề mặt.</summary>
    public void SetSurfaceEffects(Pole pole, float intensity)
    {
        if (particles != null) particles.SetSurfaceEffects(pole, intensity);
    }

    /// <summary>Màu khí thoát ra qua ống.</summary>
    public void SetGasRelease(Pole pole, SubstanceData substance, float intensity)
    {
        if (particles != null)
            particles.SetGasRelease(pole, ResolveSubstanceColor(substance, new Color(0.8f, 0.72f, 0.35f, 0.55f)), intensity);
    }

    /// <summary>Màu kết tủa.</summary>
    public void SetPrecipitate(SubstanceData substance, float intensity, float settlingSpeed)
    {
        if (particles != null)
            particles.SetPrecipitate(ResolveSubstanceColor(substance, new Color(0.85f, 0.6f, 0.27f)), intensity, settlingSpeed);
    }

    /// <summary>Màu dung dịch trong bình.</summary>
    public void SetLiquidColor(SubstanceData substance, float duration)
    {
        if (liquid != null)
            liquid.SetLiquidColor(ResolveSubstanceColor(substance, Color.white), duration);
    }

    /// <summary>Màu chảy ra từ vòi.</summary>
    public void SpreadLiquidColor(Pole pole, SubstanceData substance, float duration)
    {
        if (liquid != null)
            liquid.SpreadLiquidColor(pole, ResolveSubstanceColor(substance, Color.white), duration);
    }

    /// <summary>Mực nước.</summary>
    public void SetLiquidLevels(float cathodeLevel, float anodeLevel)
    {
        if (liquid != null) liquid.SetLevels(cathodeLevel, anodeLevel);
    }

    /// <summary>Màu chất rắn bám vào điện cực.</summary>
    public void SetMetalDeposit(Pole pole, float amount)
    {
        if (electrodes != null) electrodes.SetMetalDeposit(pole, amount);
    }

    /// <summary>Mức độ ăn mòn điện cực.</summary>
    public void SetElectrodeCorrosion(Pole pole, float amount)
    {
        if (electrodes != null) electrodes.SetElectrodeCorrosion(pole, amount);
    }

    /// <summary>Mức độ kết tinh / bám tinh thể trên điện cực.</summary>
    public void SetCrystalGrowth(Pole pole, float amount)
    {
        if (electrodes != null) electrodes.SetCrystalGrowth(pole, amount);
    }

    private static Color ResolveSubstanceColor(SubstanceData substance, Color fallback)
    {
        if (substance == null)
            return fallback;

        if (substance.isColorless)
            return new Color(1f, 1f, 1f, 0.15f);

        return substance.color;
    }

    public void SetPowerDisplay(bool isOn, float voltage)
    {
        if (powerLight != null) powerLight.enabled = isOn;
        if (voltageDisplay != null) voltageDisplay.text = isOn ? $"{Mathf.Max(0, voltage):0.0} V" : string.Empty;
    }
    public void ReceiveSolution(IReadOnlyDictionary<SubstanceData, float> incomingSubstances)
    {
        if (incomingSubstances == null)
            return;

        float totalVolume = 0f;
        SubstanceData dominantSubstance = null;
        float maxVolume = -1f;

        foreach (var kvp in incomingSubstances)
        {
            if (kvp.Key == null || kvp.Value <= 0f)
                continue;

            if (solutionVolumes.ContainsKey(kvp.Key))
                solutionVolumes[kvp.Key] += kvp.Value;
            else
                solutionVolumes.Add(kvp.Key, kvp.Value);

            if (solutionVolumes[kvp.Key] > maxVolume)
            {
                maxVolume = solutionVolumes[kvp.Key];
                dominantSubstance = kvp.Key;
            }
        }

        foreach (var kvp in solutionVolumes)
        {
            totalVolume += kvp.Value;
        }

        float levelRatio = Mathf.Clamp01(totalVolume / Mathf.Max(1f, maxCapacityMl));
        SetLiquidLevels(levelRatio, levelRatio);

        if (dominantSubstance != null)
        {
            SetLiquidColor(dominantSubstance, colorTransitionDuration);
        }
    }
    public void ClearSolution()
    {
        solutionVolumes.Clear();
        SetLiquidLevels(0f, 0f);
    }
    public void AddAllToBeaker(BeakerController beaker)
    {
        if (beaker == null)
            beaker = FindAnyObjectByType<BeakerController>();

        if (beaker == null || solutionVolumes.Count == 0)
            return;

        var snapshot = new List<KeyValuePair<SubstanceData, float>>(solutionVolumes);
        foreach (var kvp in snapshot)
        {
            if (kvp.Key != null && kvp.Value > 0f)
            {
                beaker.AddSubstance(kvp.Key, kvp.Value);
            }
        }

        ClearSolution();
    }
}