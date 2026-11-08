using UnityEngine;

/// Animated fire for the heat lamp: flickers the two particle systems and
/// the point light. The station switches the whole GameObject on/off with
/// SetActive - this script only animates while it is active.
public class LabFlame : MonoBehaviour
{
    [Tooltip("Main flame particles.")]
    public ParticleSystem fire;
    [Tooltip("Bright core particles at the base of the flame.")]
    public ParticleSystem core;
    [Tooltip("Point light driven with the flicker.")]
    public Light flameLight;

    [Tooltip("How fast the flame flickers.")]
    public float flickerSpeed = 8f;

    private float baseIntensity;
    private bool hasLight;

    private void Awake()
    {
        if (fire == null || core == null)
        {
            ParticleSystem[] parts = GetComponentsInChildren<ParticleSystem>(true);
            if (parts.Length > 0 && fire == null) fire = parts[0];
            if (parts.Length > 1 && core == null) core = parts[1];
        }
        if (flameLight == null) flameLight = GetComponent<Light>();

        hasLight = flameLight != null;
        if (hasLight) baseIntensity = flameLight.intensity;
    }

    private void Update()
    {
        float t = Time.time;
        // Two smooth pseudo-random flicker channels from noise.
        float f1 = Mathf.PerlinNoise(t * flickerSpeed * 0.55f, 0.3f) * 2f - 1f;
        float f2 = Mathf.PerlinNoise(t * flickerSpeed * 0.85f + 7.7f, 4.1f) * 2f - 1f;

        if (fire != null)
        {
            var em = fire.emission;
            em.rateOverTimeMultiplier = 0.9f + 0.35f * f1;
        }
        if (core != null)
        {
            var em = core.emission;
            em.rateOverTimeMultiplier = 0.9f + 0.45f * f2;
        }
        if (hasLight)
            flameLight.intensity = baseIntensity * (0.80f + 0.30f * f1);
    }
}