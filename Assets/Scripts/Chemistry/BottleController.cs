using UnityEngine;

/// <summary>Hiển thị dung dịch có trong bình chứa.</summary>
public class BottleController : MonoBehaviour
{
    [Header("Cấu hình Hóa chất")]
    [SerializeField] private SubstanceData substanceData; // File Asset ScriptableObject của chất
    [SerializeField] private float maxCapacityMl = 1000f; // Dung tích tối đa của chai (ml)
    [SerializeField] private float currentVolumeMl = 1000f; // Thể tích hiện có (ml)

    [Header("Hiển thị Visuals")]
    [SerializeField] private Renderer liquidRenderer;     // Mesh chất lỏng bên trong chai
    [SerializeField] private Transform liquidTransform;    // Transform để scale mực nước Y

    private void Start()
    {
        UpdateVisuals();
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

    public void UpdateVisuals()
    {
        if (liquidTransform != null)
        {
            float fillBottle = maxCapacityMl > 0f ? currentVolumeMl / maxCapacityMl : 0f;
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
            Debug.Log($"Màu hiện tại là "+liquidColor+" Material hien tai la"+mat);
        }
    }

    // Property trợ giúp truy xuất thông tin
    public SubstanceData Substance => substanceData;
    public float CurrentVolume => currentVolumeMl;
}