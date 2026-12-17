using UnityEngine;

/// <summary>Điều khiển ống bơm lấy dung dịch.</summary>

public class PipetController : MonoBehaviour
{
    [Header("Cấu hình Pipet")]
    [SerializeField] private float maxPipetteCapacityMl = 25f; // Dung tích tối đa của Pipet (ví dụ: 25ml)

    [Header("Trạng thái hiện tại (Read Only)")]
    [SerializeField] private SubstanceData heldSubstance;       // Chất lỏng đang giữ trong Pipet
    [SerializeField] public float heldVolumeMl = 0f;            // Thể tích đang giữ (ml)
    [SerializeField] public float defaultSuckAmount = 1f;

    [Header("Visuals")]
    [SerializeField] private Renderer pipetteLiquidRenderer;
    [SerializeField] private Transform pipetteLiquidTransform;
    private SelectBottle selected;
    private void Awake()
    {
        selected = FindAnyObjectByType<SelectBottle>();
    }
    /// <summary>
    /// Hút dung dịch từ Chai (Bottle)
    /// </summary>
    public void SuckFromBottle(BottleController bottle, float amountToSuckMl)
    {
        if (bottle == null) return;

        // Nếu Pipet đang chứa chất khác, cần xả sạch trước khi hút chất mới
        if (heldSubstance != null && heldSubstance != bottle.Substance && heldVolumeMl > 0f)
        {
            Debug.LogWarning("Pipet đang chứa hóa chất khác! Hãy xả sạch Pipet trước.");
            return;
        }

        // Tính toán khoảng không còn trống trong Pipet
        float spaceAvailable = maxPipetteCapacityMl - heldVolumeMl;
        float desiredAmount = Mathf.Min(amountToSuckMl, spaceAvailable);

        if (desiredAmount <= 0f)
        {
            Debug.LogWarning("Pipet đã đầy!");
            return;
        }

        // Thực hiện rút chất từ Chai
        float extractedAmount = bottle.ExtractLiquid(desiredAmount, out SubstanceData extractedSubstance);

        if (extractedAmount > 0f)
        {
            heldSubstance = extractedSubstance;
            heldVolumeMl += extractedAmount;
            UpdateVisuals();
            Debug.Log($"Đã hút {extractedAmount}ml {heldSubstance.DisplayName} vào ống bơm.");
        }
    }

    /// <summary>
    /// Bơm dung dịch từ Pipet vào Cốc (Beaker)
    /// </summary>
    public void DispenseToBeaker(BeakerController beaker, float amountToDispenseMl)
    {
        if (beaker == null)
        {
            Debug.LogWarning($"[{name}] DispenseToBeaker thất bại: beaker bị null.");
            return;
        }

        if (heldSubstance == null || heldVolumeMl <= 0f)
        {
            Debug.LogWarning($"[{name}] DispenseToBeaker thất bại: công cụ đang rỗng (heldVolumeMl={heldVolumeMl}).");
            return;
        }

        float actualDispensed = Mathf.Min(amountToDispenseMl, heldVolumeMl);
        beaker.AddSubstance(heldSubstance, actualDispensed);

        heldVolumeMl -= actualDispensed;
        if (heldVolumeMl <= 0.0001f)
        {
            heldVolumeMl = 0f;
            heldSubstance = null;
        }

        UpdateVisuals();
        Debug.Log($"[{name}] Đã bơm {actualDispensed}ml {heldSubstance?.DisplayName ?? ""} vào cốc. Còn lại: {heldVolumeMl}ml.");
    }

    /// <summary>
    /// Xả bỏ hoàn toàn dung dịch dư thừa ra ngoài (Làm sạch Pipet)
    /// </summary>
    public void ClearPipette()
    {
        heldSubstance = null;
        heldVolumeMl = 0f;
        UpdateVisuals();
        Vector3 pos = new Vector3(-3.55f, 1.197f, 9.8615f);
        Vector3 rot = new Vector3(0, -90, -19.058f);
        selected.SetPipetPos(pos, rot);
    }

    private void UpdateVisuals()
    {
        if (pipetteLiquidTransform != null)
        {
            float fillRatio = heldVolumeMl / maxPipetteCapacityMl;
            pipetteLiquidTransform.gameObject.SetActive(fillRatio > 0f);

            Vector3 scale = pipetteLiquidTransform.localScale;
            scale.y = fillRatio;
            pipetteLiquidTransform.localScale = scale;
        }

        if (pipetteLiquidRenderer != null)
        {
            if (heldSubstance != null)
            {
                Color liquidColor = heldSubstance.isColorless
                    ? new Color(0.9f, 0.95f, 1f, 0.3f)
                    : heldSubstance.color;

                pipetteLiquidRenderer.material.color = liquidColor;
            }
        }
    }
}