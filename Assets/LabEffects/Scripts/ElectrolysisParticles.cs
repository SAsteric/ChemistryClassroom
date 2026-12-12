using UnityEngine;
using Pole = ElectrolysisVisual.Pole;

public sealed class ElectrolysisParticles : MonoBehaviour
{
    [SerializeField] private ElectrolysisLiquid liquid;
    [SerializeField] private ParticleSystem bubble;
    [SerializeField] private ParticleSystem surface;
    [SerializeField] private ParticleSystem vapor;
    [SerializeField] private ParticleSystem precipitate;
    [SerializeField] private Transform[] outlets;
    [SerializeField] private Transform sediment;

    private readonly float[] bubbleRate = new float[2];
    private readonly float[] surfaceRate = new float[2];
    private readonly float[] gasRate = new float[2];
    private readonly float[] bubbleTime = new float[2];
    private readonly float[] surfaceTime = new float[2];
    private readonly float[] gasTime = new float[2];
    private readonly Color[] gasColor = new Color[2];
    private float precipitateRate;
    private float precipitateTime;
    private float settlingSpeed;
    private float sedimentAmount;
    private Color precipitateColor;
    private MaterialPropertyBlock sedimentProperties;

    private void Awake()
    {
        if (!bubble || !bubble.TryGetComponent<ParticleSystemRenderer>(out var renderer))
            return;

        var properties = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(properties);
        properties.SetColor("_BaseColor", new Color(1.8f, 1.95f, 2f, 1f));
        renderer.SetPropertyBlock(properties);
    }

    public void Configure(ElectrolysisLiquid solution, ParticleSystem bubbles, ParticleSystem ripples,
        ParticleSystem gas, ParticleSystem solids, Transform[] vents, Transform deposit)
    {
        liquid = solution;
        bubble = bubbles;
        surface = ripples;
        vapor = gas;
        precipitate = solids;
        outlets = vents;
        sediment = deposit;
    }

    public void SetBubbles(Pole pole, float intensity) => bubbleRate[(int)pole] = Mathf.Clamp01(intensity) * 24;
    public void SetSurfaceEffects(Pole pole, float intensity) => surfaceRate[(int)pole] = Mathf.Clamp01(intensity) * 7;

    public void SetGasRelease(Pole pole, Color color, float intensity)
    {
        gasColor[(int)pole] = color;
        gasRate[(int)pole] = Mathf.Clamp01(intensity) * 15;
    }

    public void SetPrecipitate(Color color, float intensity, float speed)
    {
        precipitateColor = color;
        precipitateRate = Mathf.Clamp01(intensity) * 34;
        settlingSpeed = Mathf.Clamp(speed, 0, 4);
    }

    public void StopEmission()
    {
        System.Array.Clear(bubbleRate, 0, 2);
        System.Array.Clear(surfaceRate, 0, 2);
        System.Array.Clear(gasRate, 0, 2);
        precipitateRate = 0;
    }

    public void Clear()
    {
        bubble.Clear();
        surface.Clear();
        vapor.Clear();
        precipitate.Clear();
        System.Array.Clear(bubbleTime, 0, 2);
        System.Array.Clear(surfaceTime, 0, 2);
        System.Array.Clear(gasTime, 0, 2);
        precipitateTime = 0;
        sedimentAmount = 0;
        sediment.gameObject.SetActive(false);
    }

    private void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.1f);
        float radius = liquid.TubeRadius;
        for (int index = 0; index < 2; index++)
        {
            Pole pole = (Pole)index;
            Vector3 top = liquid.Surface(pole);
            Vector3 tip = liquid.Tip(pole);
            int bubbles = Count(bubbleRate[index], ref bubbleTime[index], dt);
            for (int i = 0; i < bubbles && top.y > tip.y; i++)
            {
                Vector2 jitter = Random.insideUnitCircle * radius * 0.34f;
                Vector3 offset = new Vector3(jitter.x, 0, jitter.y);
                float life = Random.Range(0.4f, 1.15f);
                Emit(bubble, tip + offset, (top - tip) / life, life, radius * Random.Range(0.42f, 0.72f), Color.white);
            }

            int rings = Count(surfaceRate[index], ref surfaceTime[index], dt);
            for (int i = 0; i < rings; i++)
            {
                Emit(surface, top, Vector3.zero, 0.34f, radius * 1.45f, new Color(1, 1, 1, 0.55f));
                Emit(bubble, top, Vector3.up * radius * 1.8f, 0.16f, radius * 0.24f, Color.white);
            }

            int clouds = Count(gasRate[index], ref gasTime[index], dt);
            for (int i = 0; i < clouds; i++)
            {
                Vector3 drift = (Vector3.up * 3 + Random.insideUnitSphere) * radius;
                Emit(vapor, transform.InverseTransformPoint(outlets[index].position),
                    drift, 1.2f, radius * 1.8f, gasColor[index]);
            }
        }

        int grains = Count(precipitateRate, ref precipitateTime, dt);
        for (int i = 0; i < grains; i++)
        {
            Pole pole = (Pole)Random.Range(0, 2);
            Vector3 top = liquid.Surface(pole);
            Vector3 tip = liquid.Tip(pole);
            Vector3 start = Vector3.Lerp(top, tip, Random.Range(0.2f, 0.85f));
            start.x += Random.Range(-0.4f, 0.4f) * radius;
            start.z += Random.Range(-0.4f, 0.4f) * radius;
            float life = settlingSpeed > 0
                ? Mathf.Clamp((start.y - tip.y + radius) / (settlingSpeed * radius * 2), 0.25f, 2.6f) : 2.6f;
            Vector3 fall = settlingSpeed > 0
                ? Vector3.down * Mathf.Max(0, start.y - tip.y + radius * 0.65f) / life : Vector3.zero;
            Emit(precipitate, start, fall, life, radius * Random.Range(0.09f, 0.18f), precipitateColor);
        }

        if (precipitateRate > 0 && settlingSpeed > 0)
            GrowSediment(dt, radius);
    }

    private void GrowSediment(float dt, float radius)
    {
        sedimentAmount = Mathf.Clamp01(sedimentAmount + dt * settlingSpeed * precipitateRate / 240f);
        sediment.gameObject.SetActive(true);
        sediment.localScale = new Vector3(2.5f, Mathf.Lerp(0.05f, 0.42f, sedimentAmount), 1.42f) * radius;
        sedimentProperties ??= new MaterialPropertyBlock();
        sedimentProperties.SetColor("_BaseColor", precipitateColor);
        sediment.GetComponent<Renderer>().SetPropertyBlock(sedimentProperties);
    }

    private static int Count(float rate, ref float time, float dt)
    {
        time += rate * dt;
        int count = Mathf.FloorToInt(time);
        time -= count;
        return count;
    }

    private static void Emit(ParticleSystem system, Vector3 position, Vector3 velocity, float lifetime,
        float size, Color color)
    {
        var particle = new ParticleSystem.EmitParams
        {
            position = position,
            velocity = velocity,
            startLifetime = lifetime,
            startSize = size,
            startColor = color
        };
        system.Emit(particle, 1);
    }
}
