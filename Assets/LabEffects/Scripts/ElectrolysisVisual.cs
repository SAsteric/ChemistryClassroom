using UnityEngine;
using TMPro;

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
    [SerializeField] private Profile demo = new Profile();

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
        particles.StopEmission();
        liquid.FreezeColor();
        SetPowerDisplay(false, 0);
    }

    public void ResetVisuals()
    {
        Stop();
        particles.Clear();
        liquid.ResetLiquid();
        electrodes.ResetElectrodes();
    }
    /// <summary>
    /// Sủi bọt khí
    /// </summary>
    public void SetBubbles(Pole pole, float intensity) => particles.SetBubbles(pole, intensity);
    /// <summary>
    /// Hiệu ứng bề mặt
    /// </summary>
    public void SetSurfaceEffects(Pole pole, float intensity) => particles.SetSurfaceEffects(pole, intensity);
    /// <summary>
    /// Màu khí thoát ra qua ống
    /// </summary>
    public void SetGasRelease(Pole pole, SubstanceData substance, float intensity) =>
    particles.SetGasRelease(pole, ResolveSubstanceColor(substance, new Color(0.8f, 0.72f, 0.35f, 0.55f)), intensity);
    /// <summary>
    /// Màu kết tủa
    /// </summary>
    public void SetPrecipitate(SubstanceData substance, float intensity, float settlingSpeed) =>
        particles.SetPrecipitate(ResolveSubstanceColor(substance, new Color(0.85f, 0.6f, 0.27f)), intensity, settlingSpeed);
    /// <summary>
    /// Màu dung dịch trong bình
    /// </summary>
    public void SetLiquidColor(SubstanceData substance, float duration) =>
        liquid.SetLiquidColor(ResolveSubstanceColor(substance, Color.white), duration);
    /// <summary>
    /// Màu chảy ra từ vòi
    /// </summary>
    public void SpreadLiquidColor(Pole pole, SubstanceData substance, float duration) =>
        liquid.SpreadLiquidColor(pole, ResolveSubstanceColor(substance, Color.white), duration);
    /// <summary>
    /// Mực nước
    /// </summary>
    public void SetLiquidLevels(float cathodeLevel, float anodeLevel) => liquid.SetLevels(cathodeLevel, anodeLevel);
    /// <summary>
    /// Màu chất rắn bám vào điện cực
    /// </summary>
    public void SetMetalDeposit(Pole pole, float amount) => electrodes.SetMetalDeposit(pole, amount);
    public void SetElectrodeCorrosion(Pole pole, float amount) => electrodes.SetElectrodeCorrosion(pole, amount);
    public void SetCrystalGrowth(Pole pole, float amount) => electrodes.SetCrystalGrowth(pole, amount);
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
        powerLight.enabled = isOn;
        voltageDisplay.text = isOn ? $"{Mathf.Max(0, voltage):0.0} V" : string.Empty;
    }
}
