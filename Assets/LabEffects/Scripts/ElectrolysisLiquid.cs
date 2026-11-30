using UnityEngine;
using Pole = ElectrolysisVisual.Pole;

[ExecuteAlways]
public sealed class ElectrolysisLiquid : MonoBehaviour
{
    [SerializeField] private Renderer liquid;
    [SerializeField] private Transform[] tips;
    [SerializeField] private Vector3[] surfaces;
    [SerializeField] private float levelRange;
    [SerializeField] private float tubeRadius;
    [SerializeField] private float bendHeight;
    [SerializeField] private Color initialColor = new Color(0.21f, 0.44f, 0.74f, 0.52f);

    private readonly float[] levels = { 0.5f, 0.5f };
    private MaterialPropertyBlock properties;
    private Color color;
    private Color fromColor;
    private Color targetColor;
    private Color spreadColor;
    private Vector3 spreadOrigin;
    private float colorDuration;
    private float colorElapsed;
    private float spreadDuration;
    private float spreadElapsed;
    private float spreadRadius;

    public void Configure(Renderer renderer, Transform[] electrodeTips, Vector3[] surfacePositions,
        float radius, float range, float bend)
    {
        liquid = renderer;
        tips = electrodeTips;
        surfaces = surfacePositions;
        tubeRadius = radius;
        levelRange = range;
        bendHeight = bend;
    }

    private void OnEnable()
    {
        if (liquid && surfaces != null && surfaces.Length == 2)
            ResetLiquid();
    }

    public float TubeRadius => tubeRadius;
    public Vector3 Tip(Pole pole) => tips[(int)pole].localPosition;

    public Vector3 Surface(Pole pole)
    {
        int index = (int)pole;
        return surfaces[index] + Vector3.up * ((levels[index] - 0.5f) * 2f * levelRange);
    }

    public void SetLevels(float cathode, float anode)
    {
        levels[0] = Mathf.Clamp01(cathode);
        levels[1] = Mathf.Clamp01(anode);
        Apply();
    }

    public void SetLiquidColor(Color target, float duration)
    {
        fromColor = color;
        targetColor = target;
        colorElapsed = 0;
        colorDuration = Mathf.Max(0, duration);
        if (colorDuration == 0)
            color = target;
        Apply();
    }

    public void SpreadLiquidColor(Pole pole, Color target, float duration)
    {
        spreadOrigin = Tip(pole);
        spreadColor = target;
        spreadElapsed = 0;
        spreadDuration = Mathf.Max(0, duration);
        spreadRadius = spreadDuration == 0 ? PathLength : 0;
        Apply();
    }

    private float PathLength => Vector3.Distance(surfaces[0], surfaces[1]) +
        2f * Mathf.Abs(surfaces[0].y - bendHeight) + tubeRadius;

    public void FreezeColor()
    {
        colorDuration = 0;
        spreadDuration = 0;
    }

    public void ResetLiquid()
    {
        FreezeColor();
        color = initialColor;
        spreadRadius = 0;
        SetLevels(0.5f, 0.5f);
    }

    private void Update()
    {
        if (!Application.isPlaying || (colorDuration <= 0 && spreadDuration <= 0))
            return;

        if (colorDuration > 0)
        {
            colorElapsed += Time.deltaTime;
            color = Color.Lerp(fromColor, targetColor, colorElapsed / colorDuration);
            if (colorElapsed >= colorDuration)
                colorDuration = 0;
        }

        if (spreadDuration > 0)
        {
            spreadElapsed += Time.deltaTime;
            spreadRadius = Mathf.Lerp(0, PathLength, spreadElapsed / spreadDuration);
            if (spreadElapsed >= spreadDuration)
                spreadDuration = 0;
        }

        Apply();
    }

    private void Apply()
    {
        properties ??= new MaterialPropertyBlock();
        liquid.GetPropertyBlock(properties);
        properties.SetMatrix("_WorldToRig", transform.worldToLocalMatrix);
        properties.SetMatrix("_RigToWorld", transform.localToWorldMatrix);
        properties.SetVector("_Levels", new Vector4(Surface(Pole.Cathode).y - surfaces[0].y,
            Surface(Pole.Anode).y - surfaces[1].y, surfaces[0].y, surfaces[1].y));
        properties.SetVector("_Geometry", new Vector4(surfaces[0].x, surfaces[1].x, bendHeight, tubeRadius));
        properties.SetColor("_LiquidColor", color);
        properties.SetColor("_SpreadColor", spreadColor);
        properties.SetVector("_SpreadOrigin", spreadOrigin);
        properties.SetFloat("_SpreadRadius", spreadRadius);
        liquid.SetPropertyBlock(properties);
    }
}
