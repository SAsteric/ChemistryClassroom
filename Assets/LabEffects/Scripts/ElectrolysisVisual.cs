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

    public void SetBubbles(Pole pole, float intensity) => particles.SetBubbles(pole, intensity);
    public void SetSurfaceEffects(Pole pole, float intensity) => particles.SetSurfaceEffects(pole, intensity);
    public void SetGasRelease(Pole pole, Color color, float intensity) => particles.SetGasRelease(pole, color, intensity);
    public void SetPrecipitate(Color color, float intensity, float settlingSpeed) =>
        particles.SetPrecipitate(color, intensity, settlingSpeed);
    public void SetLiquidColor(Color color, float duration) => liquid.SetLiquidColor(color, duration);
    public void SpreadLiquidColor(Pole pole, Color color, float duration) => liquid.SpreadLiquidColor(pole, color, duration);
    public void SetLiquidLevels(float cathodeLevel, float anodeLevel) => liquid.SetLevels(cathodeLevel, anodeLevel);
    public void SetMetalDeposit(Pole pole, float amount) => electrodes.SetMetalDeposit(pole, amount);
    public void SetElectrodeCorrosion(Pole pole, float amount) => electrodes.SetElectrodeCorrosion(pole, amount);
    public void SetCrystalGrowth(Pole pole, float amount) => electrodes.SetCrystalGrowth(pole, amount);

    public void SetPowerDisplay(bool isOn, float voltage)
    {
        powerLight.enabled = isOn;
        voltageDisplay.text = isOn ? $"{Mathf.Max(0, voltage):0.0} V" : string.Empty;
    }

    [ContextMenu("Demo/Bubbles and power")]
    public void DemoBubbles()
    {
        if (Application.isPlaying)
        {
            ResetVisuals();
            Play(demo);
        }
    }

    [ContextMenu("Demo/Liquid color and levels")]
    public void DemoLiquid()
    {
        if (!Application.isPlaying)
            return;

        DemoBubbles();
        SetLiquidColor(new Color(0.55f, 0.8f, 0.95f), 5);
        SpreadLiquidColor(Pole.Anode, new Color(0.9f, 0.3f, 0.65f), 8);
        SetLiquidLevels(0.35f, 0.65f);
    }

    [ContextMenu("Demo/Deposit corrosion and crystals")]
    public void DemoElectrodes()
    {
        if (!Application.isPlaying)
            return;

        DemoBubbles();
        SetMetalDeposit(Pole.Cathode, 0.75f);
        SetElectrodeCorrosion(Pole.Anode, 0.65f);
        SetCrystalGrowth(Pole.Cathode, 1);
    }

    [ContextMenu("Demo/Precipitate and gas")]
    public void DemoParticles()
    {
        if (!Application.isPlaying)
            return;

        DemoBubbles();
        SetPrecipitate(new Color(0.85f, 0.6f, 0.27f), 0.6f, 1);
        SetGasRelease(Pole.Anode, new Color(0.8f, 0.72f, 0.35f, 0.55f), 0.7f);
    }

    [ContextMenu("Demo/Stop")]
    public void DemoStop()
    {
        if (Application.isPlaying)
            Stop();
    }

    [ContextMenu("Demo/Reset")]
    public void DemoReset()
    {
        if (Application.isPlaying)
            ResetVisuals();
    }
}
