using UnityEngine;

/// <summary>Quản lý lượng hóa chất và hiển thị chất trong chai.</summary>
public class BottleController : MonoBehaviour
{
    [Header("Cấu hình Hóa chất")]
    [SerializeField] private SubstanceData substanceData;
    [SerializeField] private float maxCapacityMl = 1000f;
    [SerializeField] private float currentVolumeMl = 1000f;

    [Header("Hiển thị Visuals")]
    [SerializeField] private Renderer liquidRenderer;
    [SerializeField] private Transform liquidTransform;

    [Header("Bơm Hold sang Beaker")]
    [SerializeField] private BeakerController targetBeaker;
    [SerializeField] private float holdRateMlPerSec = 1f;
    [SerializeField] private float stepChunkMl = 0.1f;
    private bool isHoldingPour = false;
    private float accumulatedMl = 0f;
    private AudioManager audio;

    private void Awake()
    {
        audio = FindAnyObjectByType<AudioManager>();
    }
    private void Start() 
    {
        if(audio == null)
            audio = FindAnyObjectByType<AudioManager>();
        UpdateVisuals(); 
    }
    private void Update()
    {
        if (!isHoldingPour) return;
        if (targetBeaker == null) targetBeaker = FindAnyObjectByType<BeakerController>();
        if (targetBeaker == null || currentVolumeMl <= 0f)
        { StopHoldPour(); return; }
        accumulatedMl += holdRateMlPerSec * Time.deltaTime;
        float step = Mathf.Max(0.001f, stepChunkMl);
        while (accumulatedMl >= step && currentVolumeMl > 0f)
        {
            accumulatedMl -= step;
            float extracted = ExtractLiquid(step, out SubstanceData sub);
            if (extracted > 0f && sub != null) targetBeaker.AddSubstance(sub, extracted);
            else { StopHoldPour(); break; }
        }
    }
    public void StartHoldPour()
    {
        if (targetBeaker == null) targetBeaker = FindAnyObjectByType<BeakerController>();
        isHoldingPour = true;
        if (targetBeaker != null) targetBeaker.SetHoldPouring(true);
    }
    public void StopHoldPour()
    {
        if (accumulatedMl > 0.001f && currentVolumeMl > 0f)
        {
            if (targetBeaker == null) targetBeaker = FindAnyObjectByType<BeakerController>();
            if (targetBeaker != null)
            {
                float remaining = Mathf.Min(accumulatedMl, currentVolumeMl);
                float extracted = ExtractLiquid(remaining, out SubstanceData sub);
                if (extracted > 0f && sub != null) targetBeaker.AddSubstance(sub, extracted);
            }
        }
        accumulatedMl = 0f;
        isHoldingPour = false;
        UpdateVisuals();
        if (targetBeaker != null) targetBeaker.SetHoldPouring(false);
    }
    public float ExtractLiquid(float requestedAmountMl, out SubstanceData outSubstance)
    {
        outSubstance = substanceData;
        if (substanceData == null)
        {
            Debug.LogWarning($"Chai {name} chưa được gán Substance Data!", this);
            return 0f;
        }
        if (currentVolumeMl <= 0f)
        {
            Debug.LogWarning($"Chai {substanceData.vietnameseName} đã hết dung dịch!", this);
            return 0f;
        }
        if (requestedAmountMl <= 0f || float.IsNaN(requestedAmountMl) || float.IsInfinity(requestedAmountMl)) return 0f;
        float actualExtracted = Mathf.Min(requestedAmountMl, currentVolumeMl);
        currentVolumeMl -= actualExtracted;
        UpdateVisuals();
        return actualExtracted;
    }
    public void Refill(float amountMl)
    {
        if (float.IsNaN(amountMl) || float.IsInfinity(amountMl)) return;
        currentVolumeMl = Mathf.Clamp(currentVolumeMl + amountMl, 0f, Mathf.Max(0f, maxCapacityMl));
        UpdateVisuals();
    }
    public float FillFraction => maxCapacityMl > 0f ? Mathf.Clamp01(currentVolumeMl / maxCapacityMl) : 0f;
    public void UpdateVisuals()
    {
        if (liquidTransform && liquidTransform.TryGetComponent(out BottleLiquidLevel contents) && contents.Source == this)
        {
            contents.Refresh();
            return;
        }
        if (liquidTransform != null && liquidTransform != transform)
        {
            float fillBottle = FillFraction;
            liquidTransform.gameObject.SetActive(fillBottle > 0f);
            Vector3 scale = liquidTransform.localScale;
            scale.y = fillBottle;
            liquidTransform.localScale = scale;
        }
        if (liquidRenderer != null && substanceData != null && liquidRenderer.sharedMaterial != null)
        {
            Color liquidColor = substanceData.isColorless ? new Color(0.9f, 0.95f, 1f, 0.3f) : substanceData.color;
            Material mat = liquidRenderer.material;
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", liquidColor);
            if (mat.HasProperty("_Color")) mat.color = liquidColor;
        }
    }
    public SubstanceData Substance => substanceData;
    public float CurrentVolume => currentVolumeMl;
}
