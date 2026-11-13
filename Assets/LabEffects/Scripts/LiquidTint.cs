using UnityEngine;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(MeshRenderer))]
public sealed class LiquidTint : MonoBehaviour
{
    [SerializeField] Color liquidColor = Color.white;
    MaterialPropertyBlock properties;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    bool dirty;
    int property;

    public Color LiquidColor {
        get => liquidColor;
        set { liquidColor = value; Apply(); }
    }

    void Reset()
    {
        var material = GetComponent<MeshRenderer>().sharedMaterial;
        if (material && material.HasProperty(BaseColor)) liquidColor = material.GetColor(BaseColor);
        else if (material && material.HasProperty(ColorId)) liquidColor = material.GetColor(ColorId);
    }

    void OnEnable() => Apply();
    void OnValidate() => dirty = true;
    void Update() { if (dirty) Apply(); }

    void Apply()
    {
        dirty = false;
        var target = GetComponent<MeshRenderer>();
        var material = target.sharedMaterial;
        if (!material) return;
        property = material.HasProperty(BaseColor) ? BaseColor : ColorId;
        if (!material.HasProperty(property)) return;
        properties ??= new MaterialPropertyBlock();
        target.GetPropertyBlock(properties);
        properties.SetColor(property, liquidColor);
        target.SetPropertyBlock(properties);
    }

    void OnDisable()
    {
        var target = GetComponent<MeshRenderer>();
        if (!target || properties == null) return;
        var material = target.sharedMaterial;
        if (!material || !material.HasProperty(property)) return;
        target.GetPropertyBlock(properties);
        properties.SetColor(property, material.GetColor(property));
        target.SetPropertyBlock(properties);
    }
}
