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
    private readonly Color[] depositColors = { Color.white, Color.white };
    private MaterialPropertyBlock properties;
    private Renderer[] crystalRenderers;

    private static readonly int DepositId = Shader.PropertyToID("_Deposit");
    private static readonly int DepositColorId = Shader.PropertyToID("_DepositColor");
    private static readonly int CorrosionId = Shader.PropertyToID("_Corrosion");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP/HDRP
    private static readonly int ColorId = Shader.PropertyToID("_Color");         // Built-in / Shader tùy chỉnh     // Built-in / Shader tùy chỉnh

    public void Configure(Renderer[] immersed, Transform[] growth, float[] lengthsInRig, float[] widths)
    {
        immersedElectrodes = immersed;
        crystals = growth;
        lengths = lengthsInRig;
        radii = widths;
        crystalRenderers = null;
    }

    public void SetDepositColor(Pole pole, Color color)
    {
        int index = (int)pole;
        depositColors[index] = color;
        if (immersedElectrodes != null && index < immersedElectrodes.Length && immersedElectrodes[index] != null)
        {
            var shader = immersedElectrodes[index].sharedMaterial.shader;
            string colorProps = "";
            for (int i = 0; i < shader.GetPropertyCount(); i++)
            {
                if (shader.GetPropertyType(i) == UnityEngine.Rendering.ShaderPropertyType.Color)
                    colorProps += shader.GetPropertyName(i) + ", ";
            }
            Debug.Log($"[ElectrodeColor] Shader='{shader.name}' | Color props: {colorProps}");
        }
        Apply(index);
        ApplyCrystalColor(index, color);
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
        if (growth > 0) ApplyCrystalColor(index, depositColors[index]);
    }

    public void ResetElectrodes()
    {
        for (int index = 0; index < 2; index++)
        {
            deposit[index] = 0;
            corrosion[index] = 0;
            depositColors[index] = Color.white;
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
        electrode.GetPropertyBlock(properties);
        properties.SetFloat(DepositId, coating);
        properties.SetFloat(CorrosionId, rust);
        properties.SetColor(DepositColorId, depositColors[index]);
        properties.SetColor(BaseColorId, depositColors[index]);
        properties.SetColor(ColorId, depositColors[index]);
        electrode.SetPropertyBlock(properties);
    }

    private void ApplyCrystalColor(int index, Color color)
    {
        if (crystals == null || index >= crystals.Length || crystals[index] == null) return;
        if (crystalRenderers == null || crystalRenderers.Length != crystals.Length)
        {
            crystalRenderers = new Renderer[crystals.Length];
            for (int i = 0; i < crystals.Length; i++)
                if (crystals[i] != null) crystalRenderers[i] = crystals[i].GetComponentInChildren<Renderer>();
        }

        Renderer r = crystalRenderers[index];
        if (r == null) return;

        properties ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(properties);
        properties.SetColor(DepositColorId, color);
        properties.SetColor(BaseColorId, color);
        properties.SetColor(ColorId, color);
        r.SetPropertyBlock(properties);
    }
}