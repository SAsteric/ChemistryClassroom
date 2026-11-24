using UnityEngine;

public class HeatLamp : MonoBehaviour
{
    [SerializeField] private Light lampLight;
    [SerializeField] private GameObject flameVfx;
    [SerializeField] private Color flameColor = new Color(1f, 0.55f, 0.2f);
    [SerializeField] private float lightRange = 4f;
    [SerializeField] private float lightIntensity = 2.5f;

    private ConditionController condition;
    private bool isLight;

    public void TurnLight()
    {
        isLight = !isLight;
        EnsureVisuals();
        ApplyState();
        if (condition == null) condition = FindAnyObjectByType<ConditionController>();
        if (condition != null) condition.SetConditionHeat();
    }

    // Finds the light/flame, or CREATES them so the button always shows something.
    private void EnsureVisuals()
    {
        if (lampLight == null) lampLight = GetComponentInChildren<Light>(true);
        if (lampLight == null && transform.parent != null)
            lampLight = transform.parent.GetComponentInChildren<Light>(true);
        if (lampLight == null)
        {
            GameObject g = new GameObject("HeatLampLight");
            g.transform.SetParent(transform, false);
            g.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            lampLight = g.AddComponent<Light>();
            lampLight.type = LightType.Point;
            lampLight.color = flameColor;
            lampLight.range = lightRange;
            lampLight.intensity = lightIntensity;
            lampLight.shadows = LightShadows.None;
        }

        if (flameVfx == null)
        {
            ParticleSystem ps = GetComponentInChildren<ParticleSystem>(true);
            if (ps != null) flameVfx = ps.gameObject;
        }
        if (flameVfx == null)
        {
            // no particle asset: a tiny emissive core so a flame is always visible
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            g.name = "HeatLampFlame";
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(lampLight.transform, false);
            g.transform.localPosition = Vector3.zero;
            g.transform.localScale = Vector3.one * 0.06f;
            Renderer r = g.GetComponent<Renderer>();
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            if (sh != null && r != null)
            {
                r.sharedMaterial = new Material(sh);
                if (r.sharedMaterial.HasProperty("_BaseColor")) r.sharedMaterial.SetColor("_BaseColor", flameColor);
                if (r.sharedMaterial.HasProperty("_Color")) r.sharedMaterial.SetColor("_Color", flameColor);
                r.sharedMaterial.EnableKeyword("_EMISSION");
                r.sharedMaterial.SetColor("_EmissionColor", flameColor * 3f);
            }
            flameVfx = g;
        }
    }

    private void ApplyState()
    {
        if (lampLight != null)
        {
            if (lampLight.gameObject != gameObject) lampLight.gameObject.SetActive(isLight);
            lampLight.enabled = isLight;
        }
        if (flameVfx != null && flameVfx != gameObject) flameVfx.SetActive(isLight);
    }
}