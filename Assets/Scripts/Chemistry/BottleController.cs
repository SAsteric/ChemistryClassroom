using UnityEngine;

/// <summary>Quản lý lượng hóa chất và hiển thị chất trong chai.</summary>
public class BottleController : MonoBehaviour
{
    [Header("Cấu hình Hóa chất")]
    [SerializeField] private SubstanceData substanceData; // File Asset ScriptableObject của chất
    [SerializeField] private float maxCapacityMl = 1000f; // Dung tích tối đa của chai (ml)
    [SerializeField] private float currentVolumeMl = 1000f; // Thể tích hiện có (ml)

    [Header("Hiển thị Visuals")]
    [SerializeField] private Renderer liquidRenderer;     // Mesh chất lỏng bên trong chai
    [SerializeField] private Transform liquidTransform;    // Transform để scale mực nước Y

    [Header("Bơm Hold sang Beaker")]
    [SerializeField] private BeakerController targetBeaker;
    [SerializeField] private float holdRateMlPerSec = 1f;
    [SerializeField] private float stepChunkMl = 0.1f;

    private bool isHoldingPour = false;
    private float accumulatedMl = 0f;

    private void Start()
    {
        UpdateVisuals();
    }

    private void Update()
    {
        if (!isHoldingPour) return;

        if (targetBeaker == null)
            targetBeaker = FindAnyObjectByType<BeakerController>();

        if (targetBeaker == null || currentVolumeMl <= 0f)
        {
            StopHoldPour();
            return;
        }

        accumulatedMl += holdRateMlPerSec * Time.deltaTime;

        while (accumulatedMl >= stepChunkMl && currentVolumeMl > 0f)
        {
            accumulatedMl -= stepChunkMl;
            float extracted = ExtractLiquid(stepChunkMl, out SubstanceData sub);
            if (extracted > 0f && sub != null)
            {
                targetBeaker.AddSubstance(sub, extracted);
            }
            else
            {
                StopHoldPour();
                break;
            }
        }
    }

    /// <summary>
    /// Bắt đầu giữ để bơm 1ml/giây sang Beaker
    /// </summary>
    public void StartHoldPour()
    {
        if (targetBeaker == null)
            targetBeaker = FindAnyObjectByType<BeakerController>();

        isHoldingPour = true;

        if (targetBeaker != null)
            targetBeaker.SetHoldPouring(true);
    }

    public void StopHoldPour()
    {
        if (accumulatedMl > 0.001f && currentVolumeMl > 0f)
        {
            if (targetBeaker == null)
                targetBeaker = FindAnyObjectByType<BeakerController>();

            float remaining = Mathf.Min(accumulatedMl, currentVolumeMl);
            float extracted = ExtractLiquid(remaining, out SubstanceData sub);
            if (extracted > 0f && sub != null && targetBeaker != null)
            {
                targetBeaker.AddSubstance(sub, extracted);
            }
        }

        accumulatedMl = 0f;
        isHoldingPour = false;
        UpdateVisuals();

        if (targetBeaker != null)
        {
            targetBeaker.SetHoldPouring(false); // Bên trong đã tự gọi TryStartReaction() sau khi mở khóa
        }
    }

    /// <summary>
    /// Cho phép Pipet rút một lượng dung dịch ra khỏi chai
    /// </summary>
    public float ExtractLiquid(float requestedAmountMl, out SubstanceData outSubstance)
    {
        outSubstance = substanceData;

        if (currentVolumeMl <= 0f || substanceData == null)
        {
            Debug.LogWarning($"Chai {substanceData.vietnameseName} đã hết dung dịch!");
            return 0f;
        }

        // Nếu chai còn ít hơn số lượng Pipet yêu cầu, chỉ lấy phần còn lại
        float actualExtracted = Mathf.Min(requestedAmountMl, currentVolumeMl);
        currentVolumeMl -= actualExtracted;

        UpdateVisuals();
        return actualExtracted;
    }

    /// <summary>
    /// Nạp thêm dung dịch vào chai (nếu cần)
    /// </summary>
    public void Refill(float amountMl)
    {
        currentVolumeMl = Mathf.Min(currentVolumeMl + amountMl, maxCapacityMl);
        UpdateVisuals();
    }

    public float FillFraction => maxCapacityMl > 0f ? Mathf.Clamp01(currentVolumeMl / maxCapacityMl) : 0f;

    public void UpdateVisuals()
    {
        if (liquidTransform && liquidTransform.TryGetComponent(out BottleLiquidLevel contents)
            && contents.Source == this)
        {
            contents.Refresh();
            return;
        }

        if (liquidTransform != null)
        {
            float fillBottle = FillFraction;
            liquidTransform.gameObject.SetActive(fillBottle > 0f);

            Vector3 scale = liquidTransform.localScale;
            scale.y = fillBottle;
            liquidTransform.localScale = scale;
        }

        if (liquidRenderer != null && substanceData != null)
        {
            Color liquidColor = substanceData.isColorless
                ? new Color(0.9f, 0.95f, 1f, 0.3f)
                : substanceData.color;

            Material mat = liquidRenderer.material;
            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", liquidColor);
            }
            if (mat.HasProperty("_Color"))
            {
                mat.color = liquidColor;
            }
        }
    }

    // Property trợ giúp truy xuất thông tin
    public SubstanceData Substance => substanceData;
    public float CurrentVolume => currentVolumeMl;
}