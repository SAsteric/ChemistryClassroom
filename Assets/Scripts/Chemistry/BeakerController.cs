using System.Collections.Generic;
using UnityEngine;

public class BeakerController : MonoBehaviour
{
    [Header("Cấu hình Database")]
    [SerializeField] private ReactionDatabase reactionDatabase;

    [Header("Cấu hình Thể Tích (ml)")]
    [SerializeField] private float maxCapacityMl = 250f;

    [Tooltip("Lượng dung dịch mặc định cho mỗi lần rót/click (ml)")]
    [SerializeField] private float defaultPourAmountMl = 50f;

    [Header("Hiển thị & Visuals")]
    [SerializeField] private Renderer liquidRenderer;        // MeshRenderer chất lỏng
    [SerializeField] private Transform liquidTransform;       // Transform mực nước (Scale Y)
    [SerializeField] private Transform vfxSpawnPoint;

    [Header("Trạng thái hiện tại (Read Only)")]
    [SerializeField] private float currentVolumeMl = 0f;      // Tổng thể tích hiện tại (ml)
    [SerializeField] private ReactionCondition currentCondition = ReactionCondition.None;

    // Cấu trúc lưu trữ chi tiết: Chất nào -> Chiếm bao nhiêu ml trong cốc
    private readonly Dictionary<SubstanceData, float> substanceVolumes = new Dictionary<SubstanceData, float>();

    private void Awake()
    {
        if (reactionDatabase == null)
        {
            reactionDatabase = ReactionDatabase.Load();
        }

        UpdateVisuals();
    }

    //Các Thao Tác Tương Tác & Chọn Thể Tích

    /// <summary>
    /// Cho phép Người dùng chọn trước lượng dung dịch muốn rót
    /// </summary>
    public void SetPourAmount(float amountMl)
    {
        defaultPourAmountMl = Mathf.Max(1f, amountMl); // nếu ko chọn thì rót 1ml
        Debug.Log($"Đã chọn lượng rót: {defaultPourAmountMl} ml");
    }

    /// <summary>
    /// Thêm chất lỏng vào cốc theo thể tích chỉ định (ml).
    /// Nếu không truyền volumeMl, sẽ lấy mặc định từ defaultPourAmountMl.
    /// </summary>
    public void AddSubstance(SubstanceData newSubstance, float volumeMl = -1f)
    {
        if (newSubstance == null) return;

        // Nếu không truyền thể tích cụ thể, lấy thể tích mặc định người dùng đã chọn
        float amountToAdd = (volumeMl > 0f) ? volumeMl : defaultPourAmountMl;

        // Kiểm tra xem cốc có bị tràn không
        if (currentVolumeMl + amountToAdd > maxCapacityMl)
        {
            amountToAdd = maxCapacityMl - currentVolumeMl; // Chỉ thêm phần còn trống
            if (amountToAdd <= 0f)
            {
                Debug.LogWarning("Đã đầy! Không thể thêm dung dịch vào.");
                return;
            }
        }

        // 1. Thêm hoặc cộng dồn thể tích của chất vào Dictionary
        if (substanceVolumes.ContainsKey(newSubstance))
        {
            substanceVolumes[newSubstance] += amountToAdd;
        }
        else
        {
            substanceVolumes.Add(newSubstance, amountToAdd);
        }

        // Cập nhật thể tích
        currentVolumeMl += amountToAdd;

        // Cập nhật hiển thị (Scale mực nước & Trộn màu)
        UpdateVisuals();

        // Kiểm tra phản ứng hóa học
        CheckAndExecuteReaction();
    }

    /// <summary>
    /// Xóa dung dịch trong cốc
    /// </summary>
    public void ClearBeaker()
    {
        substanceVolumes.Clear();
        currentVolumeMl = 0f;
        UpdateVisuals();
    }

    public void SetCondition(ReactionCondition condition, bool active)
    {
        if (active) currentCondition |= condition;
        else currentCondition &= ~condition;

        CheckAndExecuteReaction();
    }

    //Logic Phản Ứng & Hiển Thị (Visuals)

    private void CheckAndExecuteReaction()
    {
        if (reactionDatabase == null || substanceVolumes.Count == 0) return;

        // Lấy danh sách các chất đang có mặt trong cốc
        var presentSubstances = new HashSet<SubstanceData>(substanceVolumes.Keys);

        ReactionData bestReaction = reactionDatabase.FindBest(presentSubstances, currentCondition);

        if (bestReaction != null)
        {
            ExecuteReaction(bestReaction);
        }
    }

    private void ExecuteReaction(ReactionData reaction)
    {
        // 1. GỌI HÀM SO SÁNH SỐ MOL ĐỂ TÌM CHẤT HẾT VÀ TỈ LỆ PHẢN ỨNG
        float reactionScale = GetLimitingReactionScale(reaction);

        // Nếu <= 0 nghĩa là không đủ chất để phản ứng
        if (reactionScale <= 0f || reactionScale == float.MaxValue)
        {
            return;
        }

        Debug.Log("Phản ứng đang xảy ra!");

        // 2. TRỪ CHẤT THAM GIA ĐÃ BỊ TIÊU THỤ (Lượng dư tự động giữ nguyên)
        List<SubstanceData> keysToRemove = new List<SubstanceData>();

        foreach (var reactant in reaction.reactants)
        {
            SubstanceData sub = reactant.substance;
            int coef = Mathf.Max(1, reactant.count);

            // Số mol bị tiêu thụ = Tỉ lệ giới hạn * Hệ số phương trình
            float consumedMoles = reactionScale * coef;

            // Quy đổi mol về lại khối lượng để trừ
            float consumedMass = CalculateMassFromMoles(sub, consumedMoles);
            substanceVolumes[sub] -= consumedMass;

            // Dọn dẹp các chất đã phản ứng hết sạch (sai số float)
            if (substanceVolumes[sub] <= 0.001f)
            {
                keysToRemove.Add(sub);
            }
        }

        foreach (var key in keysToRemove)
        {
            substanceVolumes.Remove(key);
        }

        // 3. CỘNG THÊM SẢN PHẨM SINH RA TỪ PHẢN ỨNG
        foreach (var product in reaction.products)
        {
            if (product.substance == null) continue;

            int coef = Mathf.Max(1, product.count);

            // Số mol sinh ra = Tỉ lệ giới hạn * Hệ số phương trình
            float producedMoles = reactionScale * coef;
            float producedMass = CalculateMassFromMoles(product.substance, producedMoles);

            if (substanceVolumes.ContainsKey(product.substance))
            {
                substanceVolumes[product.substance] += producedMass;
            }
            else
            {
                substanceVolumes.Add(product.substance, producedMass);
            }
        }

        // 4. Cập nhật lại UI hiển thị
        RecalculateTotalVolume();
        UpdateVisuals();
    }

    private void UpdateVisuals()
    {
        // 1. Scale chiều cao mực nước chính xác theo tỉ lệ ml / maxCapacityMl
        if (liquidTransform != null)
        {
            float fillRatio = currentVolumeMl / maxCapacityMl;
            liquidTransform.gameObject.SetActive(fillRatio > 0f);

            Vector3 scale = liquidTransform.localScale;
            scale.y = fillRatio;
            liquidTransform.localScale = scale;
        }

        // 2. Trộn màu sắc dựa trên TỈ LỆ THỂ TÍCH (Weighted Average)
        if (liquidRenderer != null && substanceVolumes.Count > 0)
        {
            Color blendedColor = Color.clear;
            float totalColoredVolume = 0f;

            foreach (var kvp in substanceVolumes)
            {
                SubstanceData substance = kvp.Key;
                float volume = kvp.Value;

                if (!substance.isColorless)
                {
                    // Trộn màu theo tỉ lệ thể tích chất đó chiếm trong cốc
                    blendedColor += substance.color * volume;
                    totalColoredVolume += volume;
                }
            }

            if (totalColoredVolume == 0f)
            {
                blendedColor = new Color(0.9f, 0.95f, 1f, 0.3f); // Màu nước trong suốt
            }
            else
            {
                blendedColor /= totalColoredVolume; // Chia cho tổng thể tích các chất có màu
                blendedColor.a = 0.85f;
            }

            liquidRenderer.material.color = blendedColor;
        }
    }
    //Nhận Biết Hạt Nước Tự Động (Particle Physics)

    private void OnParticleCollision(GameObject other)
    {
        var source = other.GetComponentInParent<ParticleEmitterSource>();
        //if (source != null && source.chemicalData != null)
        {
            // Mỗi hạt nước chạm vào tương đương với 1ml (hoặc cấu hình tùy ý)
            //AddSubstance(source.chemicalData, 1f);
        }
    }
    private float CalculateMassFromMoles(SubstanceData substance, float moles)
    {
        if (substance == null || moles <= 0f) return 0f;

        // m = n * M
        return moles * Mathf.Max(1f, substance.molarMass);
    }
    private void RecalculateTotalVolume()
    {
        currentVolumeMl = 0f;
        foreach (var kvp in substanceVolumes)
        {
            currentVolumeMl += kvp.Value;
        }
    }
    private float GetLimitingReactionScale(ReactionData reaction)
    {
        float maxReactionScale = float.MaxValue;

        foreach (var reactant in reaction.reactants)
        {
            if (reactant.substance == null) continue;

            if (substanceVolumes.TryGetValue(reactant.substance, out float volumeMl))
            {
                // Tính số mol từ thể tích ml (Giả định D = 1g/ml -> m = V)
                float moles = CalculateMoles(reactant.substance, volumeMl);
                int coef = Mathf.Max(1, reactant.count);

                float possibleScale = moles / coef;

                if (possibleScale < maxReactionScale)
                {
                    maxReactionScale = possibleScale;
                }
            }
            else
            {
                return 0f; // Thiếu chất tham gia
            }
        }

        return (maxReactionScale == float.MaxValue) ? 0f : maxReactionScale;
    }
    private float CalculateMoles(SubstanceData substance, float volumeOrMass)
    {
        if (substance == null || volumeOrMass <= 0f) return 0f;

        if (substance.molarMass <= 0f)
        {
            Debug.LogWarning($"Chất {substance.DisplayName} chưa được cấu hình molarMass (M)!");
            return 0f;
        }

        float massGrams = volumeOrMass;
        return massGrams / substance.molarMass;
    }
}