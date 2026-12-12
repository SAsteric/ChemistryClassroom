using System.Collections;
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

    [Header("Phản ứng từ từ / Gradual reaction")]
    [Tooltip("Thời gian (giây) để phản ứng chuyển hóa hết lượng chất đang có, tính từ lúc điều kiện được kích hoạt.")]
    [SerializeField] private float reactionDuration = 4f;
    [Tooltip("Hệ số tăng tốc khi nhiều điều kiện cùng lúc (đun + khuấy). 1.5 = nhanh hơn 50% so với một điều kiện.")]
    [SerializeField] private float comboSpeedBonus = 1.5f;

    [Header("Trạng thái hiện tại (Read Only)")]
    [SerializeField] private float currentVolumeMl = 0f;      // Tổng thể tích hiện tại (ml)
    [SerializeField] private ReactionCondition currentCondition = ReactionCondition.None;

    private readonly Dictionary<SubstanceData, float> substanceVolumes = new Dictionary<SubstanceData, float>();

    // Phản ứng đang chạy từ từ (null = không có phản ứng nào đang chạy)
    private Coroutine reactionCoroutine;

    private void Awake()
    {
        if (reactionDatabase == null)
        {
            reactionDatabase = ReactionDatabase.Load();
        }

        UpdateVisuals();
    }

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

        // Trộn riêng KHÔNG tự phản ứng nữa: phản ứng chỉ bắt đầu khi một
        // điều kiện đang BẬT. Đổ chất cuối vào khi đèn đang bật -> phản
        // ứng bắt đầu ngay; đổ khi chưa bật gì -> đứng yên, chờ khuấy/đun.
        TryStartReaction();
    }

    /// <summary>
    /// Xóa dung dịch trong cốc
    /// </summary>
    public void ClearBeaker()
    {
        if (reactionCoroutine != null)
        {
            StopCoroutine(reactionCoroutine);
            reactionCoroutine = null;
        }
        substanceVolumes.Clear();
        currentVolumeMl = 0f;
        UpdateVisuals();
    }

    public void SetCondition(ReactionCondition condition, bool active)
    {
        if (active) currentCondition |= condition;
        else currentCondition &= ~condition;

        // Bật một điều kiện = cò kích hoạt phản ứng. Tắt điều kiện không
        // cần xử lý gì thêm: phản ứng đang chạy sẽ tự tạm dừng ở tick kế
        // tiếp khi currentCondition rỗng (màu giữ nguyên giữa chừng, bật
        // lại thì tiếp tục chuyển hóa phần còn lại).
        if (active) TryStartReaction();
    }

    //Logic Phản Ứng & Hiển Thị (Visuals)

    private void TryStartReaction()
    {
        if (reactionCoroutine != null) return;   // đã có phản ứng đang chạy
        if (reactionDatabase == null || substanceVolumes.Count == 0) return;
        if (currentCondition == ReactionCondition.None) return;   // chưa có cò kích hoạt

        var presentSubstances = new HashSet<SubstanceData>(substanceVolumes.Keys);
        ReactionData bestReaction = reactionDatabase.FindBest(presentSubstances, currentCondition);
        if (bestReaction == null) return;

        // Lượng tối đa có thể chuyển hóa, tính lúc kích hoạt. Mỗi tick chỉ
        // chuyển hóa một phần của lượng này nên màu đổi DẦN, không nhảy cóc.
        float startScale = GetLimitingReactionScale(bestReaction);
        if (startScale <= 0f || startScale == float.MaxValue) return;

        reactionCoroutine = StartCoroutine(ProgressiveReaction(bestReaction, startScale));
    }

    private IEnumerator ProgressiveReaction(ReactionData reaction, float startScale)
    {
        // Nhường một frame để phép gán reactionCoroutine ở TryStartReaction
        // hoàn tất trước khi logic chạy (tránh kẹt cờ nếu phản ứng kết thúc
        // ngay trong tick đầu tiên).
        yield return null;

        // Giữ nguyên dòng log này: HUD đang nghe đúng dòng này để bắn toast.
        Debug.Log("Phản ứng đang xảy ra!");

        while (true)
        {
            // Hết điều kiện (khuấy xong, tắt đèn): tạm dừng. Màu giữ nguyên
            // giữa chừng; lần bật điều kiện kế tiếp sẽ tiếp tục phần còn lại.
            if (currentCondition == ReactionCondition.None) break;
            if (substanceVolumes.Count == 0) break;

            // Nhiều điều kiện cùng lúc (đun + khuấy) -> nhanh hơn.
            int activeBits = CountActiveConditionBits();
            float speed = 1f + (comboSpeedBonus - 1f) * (activeBits - 1);

            float step = (Time.deltaTime / Mathf.Max(0.5f, reactionDuration)) * speed;
            if (step <= 0f) { yield return null; continue; }

            // Lượng tối đa CÒN LẠI chuyển hóa được ở tick này (chất đã hao
            // bớt từ các tick trước, hoặc người chơi vừa đổ thêm).
            float limit = GetLimitingReactionScale(reaction);
            if (limit <= 0f || limit == float.MaxValue) break;   // hết reactant

            float tickScale = Mathf.Min(startScale * step, limit);
            if (tickScale <= 0f) { yield return null; continue; }

            bool exhausted = ApplyReactionSlice(reaction, tickScale);

            RecalculateTotalVolume();
            UpdateVisuals();   // << mỗi tick màu lại tiến thêm một bước về màu sản phẩm

            if (exhausted) break;   // hết chất tham gia -> hoàn tất

            yield return null;
        }

        reactionCoroutine = null;

        if (currentCondition == ReactionCondition.None)
            Debug.Log("Tạm dừng phản ứng - bật điều kiện (khuấy/đun/điện phân) để tiếp tục.");
        else
            Debug.Log("Phản ứng hoàn tất!");
    }

    // Tiêu hao `scale` của mỗi reactant và sinh sản phẩm theo đúng tỉ lệ
    // hệ số (cùng công thức với ExecuteReaction cũ, nhưng chỉ MỘT PHẦN).
    // Trả về true nếu sau lát này đã cạn chất tham gia.
    private bool ApplyReactionSlice(ReactionData reaction, float scale)
    {
        bool exhausted = false;
        List<SubstanceData> keysToRemove = new List<SubstanceData>();

        foreach (var reactant in reaction.reactants)
        {
            SubstanceData sub = reactant.substance;
            if (sub == null) continue;

            int coef = Mathf.Max(1, reactant.count);
            float consumedMass = CalculateMassFromMoles(sub, scale * coef);

            if (substanceVolumes.ContainsKey(sub))
            {
                substanceVolumes[sub] -= consumedMass;
                if (substanceVolumes[sub] <= 0.001f)
                {
                    keysToRemove.Add(sub);
                    exhausted = true;
                }
            }
            else
            {
                exhausted = true;   // chất biến mất giữa chừng
            }
        }

        foreach (var key in keysToRemove)
        {
            substanceVolumes.Remove(key);
        }

        foreach (var product in reaction.products)
        {
            if (product.substance == null) continue;

            int coef = Mathf.Max(1, product.count);
            float producedMass = CalculateMassFromMoles(product.substance, scale * coef);

            if (substanceVolumes.ContainsKey(product.substance))
            {
                substanceVolumes[product.substance] += producedMass;
            }
            else
            {
                substanceVolumes.Add(product.substance, producedMass);
            }
        }

        return exhausted;
    }

    private int CountActiveConditionBits()
    {
        int v = (int)currentCondition, n = 0;
        while (v != 0) { n += v & 1; v >>= 1; }
        return Mathf.Max(1, n);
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
    public void TransferAllToElectrolysis(ElectrolysisVisual electrolysis)
    {
        if (electrolysis == null)
            electrolysis = FindAnyObjectByType<ElectrolysisVisual>();

        if (electrolysis == null || substanceVolumes.Count == 0)
            return;

        if (reactionCoroutine != null)
        {
            StopCoroutine(reactionCoroutine);
            reactionCoroutine = null;
        }

        electrolysis.ReceiveSolution(substanceVolumes);
        ClearBeaker();
    }
}