using UnityEngine;
using Pole = ElectrolysisVisual.Pole;

public sealed class ElectrolysisElectrodes : MonoBehaviour
{
    [SerializeField] private Renderer[] immersedElectrodes;
    [SerializeField] private Transform[] crystals;
    [SerializeField] private float[] lengths;
    [SerializeField] private float[] radii;

    private readonly float[] deposit = new float[2];
    private readonly float[] corrosion = new float[2];
    private MaterialPropertyBlock properties;

    public void Configure(Renderer[] immersed, Transform[] growth, float[] lengthsInRig, float[] widths)
    {
        immersedElectrodes = immersed;
        crystals = growth;
        lengths = lengthsInRig;
        radii = widths;
    }

    public void SetMetalDeposit(Pole pole, float amount)
    {
        deposit[(int)pole] = Mathf.Clamp01(amount);
        Apply((int)pole);
    }

    public void SetElectrodeCorrosion(Pole pole, float amount)
    {
        corrosion[(int)pole] = Mathf.Clamp01(amount);
        Apply((int)pole);
    }

    public void SetCrystalGrowth(Pole pole, float amount)
    {
        int index = (int)pole;
        float growth = Mathf.Clamp01(amount);
        crystals[index].gameObject.SetActive(growth > 0);
        crystals[index].localScale = Vector3.one * (radii[index] * growth);
    }

    public void ResetElectrodes()
    {
        for (int index = 0; index < 2; index++)
        {
            deposit[index] = 0;
            corrosion[index] = 0;
            Apply(index);
            SetCrystalGrowth((Pole)index, 0);
        }
    }

    private void Apply(int index)
    {
        float coating = deposit[index];
        float rust = corrosion[index];
        Renderer electrode = immersedElectrodes[index];
        electrode.enabled = coating > 0 || rust > 0;
        Transform segment = electrode.transform;
        float widthScale = 1.06f + 0.25f * coating;
        segment.localScale = new Vector3(radii[index] * 2 * widthScale, lengths[index] * 0.5f,
            radii[index] * 2 * widthScale);
        properties ??= new MaterialPropertyBlock();
        properties.SetFloat("_Deposit", coating);
        properties.SetFloat("_Corrosion", rust);
        electrode.SetPropertyBlock(properties);
    }
}
