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
    [SerializeField] private Renderer liquidRenderer;
    [SerializeField] private Transform liquidTransform;
    [SerializeField] private Renderer solidRenderer;
    [SerializeField] private Transform solidTransform;
    [SerializeField] private Transform vfxSpawnPoint;

    [Header("Cấu hình nghiêng đổ nước")]
    public float tiltAngleZ = -35f;
    public float tiltDuration = 0.35f;
    public float holdDuration = 0.6f;
    public float returnDuration = 0.35f;
    [SerializeField] private float liftHeight = 0.1f;
    [SerializeField] private float liftDuration = 0.25f;
    [SerializeField] private bool useLocalSpace = true;
    private bool isHoldPouringInProgress = false;
    public bool isCleaning = false;
    private Coroutine pourRoutine;

    [Header("Phản ứng từ từ / Gradual reaction")]
    [Tooltip("Thời gian (giây) để phản ứng chuyển hóa hết lượng chất đang có, tính từ lúc điều kiện được kích hoạt.")]
    [SerializeField] private float reactionDuration = 4f;
    [Tooltip("Hệ số tăng tốc khi nhiều điều kiện cùng lúc (đun + khuấy). 1.5 = nhanh hơn 50% so với một điều kiện.")]
    [SerializeField] private float comboSpeedBonus = 1.5f;

    [Header("Trạng thái hiện tại (Read Only)")]
    [SerializeField] private float currentVolumeMl = 0f;
    [SerializeField] private ReactionCondition currentCondition = ReactionCondition.None;

    private readonly Dictionary<SubstanceData, float> substanceVolumes = new Dictionary<SubstanceData, float>();
    private Coroutine reactionCoroutine;
    private Rigidbody rb;

    // Dữ liệu nhiệm vụ: đọc trực tiếp dung dịch và ghi nhận phản ứng thực tế.
    public IReadOnlyDictionary<SubstanceData, float> Contents => substanceVolumes;
    public bool IsReactionRunning => reactionCoroutine != null;
    public ReactionData LastProducedReaction { get; private set; }
    public ReactionCondition LastProducedConditions { get; private set; }

    public void RecordProducedReaction(ReactionData reaction, ReactionCondition conditions)
    {
        LastProducedReaction = reaction;
        LastProducedConditions = conditions;
    }

    public void ForgetReactionEvidence()
    {
        LastProducedReaction = null;
        LastProducedConditions = ReactionCondition.None;
    }

    public bool isAtSinkArea;
    private void Awake()
    {
        if (reactionDatabase == null)
        {
            reactionDatabase = ReactionDatabase.Load();
        }
        rb = GetComponent<Rigidbody>();
        UpdateVisuals();
    }

    // Unity dừng coroutine khi cốc bị tắt (ví dụ khi đưa vào túi đồ).
    // Xóa cờ chạy để không chặn nộp nhiệm vụ hoặc phản ứng tiếp theo.
    // Giữ nguyên thành phần và bằng chứng phản ứng đã tạo được.
    private void OnDisable()
    {
        if (reactionCoroutine != null)
        {
            StopCoroutine(reactionCoroutine);
            reactionCoroutine = null;
        }
    }

    /// <summary>Cho phép Người dùng chọn trước lượng dung dịch muốn rót</summary>
    public void SetPourAmount(float amountMl)
    {
        defaultPourAmountMl = Mathf.Max(1f, amountMl);
        Debug.Log($"Đã chọn lượng rót: {defaultPourAmountMl} ml");
    }

    /// <summary>Thêm chất lỏng vào cốc theo thể tích chỉ định (ml).</summary>
    public void AddSubstance(SubstanceData newSubstance, float volumeMl = -1f)
    {
        if (newSubstance == null) return;
        float amountToAdd = (volumeMl > 0f) ? volumeMl : defaultPourAmountMl;
        if (currentVolumeMl + amountToAdd > maxCapacityMl)
        {
            amountToAdd = maxCapacityMl - currentVolumeMl;
            if (amountToAdd <= 0f)
            {
                Debug.LogWarning("Đã đầy! Không thể thêm dung dịch vào.");
                return;
            }
        }
        if (substanceVolumes.ContainsKey(newSubstance))
        {
            substanceVolumes[newSubstance] += amountToAdd;
        }
        else
        {
            substanceVolumes.Add(newSubstance, amountToAdd);
        }
        currentVolumeMl += amountToAdd;
        UpdateVisuals();
        // Reactions begin only while at least one condition is active.
        TryStartReaction();
    }

    /// <summary>Xóa dung dịch trong cốc</summary>
    public void ClearBeaker()
    {
        if (reactionCoroutine != null)
        {
            StopCoroutine(reactionCoroutine);
            reactionCoroutine = null;
        }
        ForgetReactionEvidence();
        substanceVolumes.Clear();
        currentVolumeMl = 0f;
        UpdateVisuals();
    }
    public void PourHorizontalTilt()
    {
        if (!isAtSinkArea)
            return;
        if (!isCleaning)
        {
            Debug.Log("Bạn chưa bật nước!");
            return;
        }
        if (pourRoutine != null)
            StopCoroutine(pourRoutine);

        pourRoutine = StartCoroutine(PourRoutine());
        ClearBeaker();
    }

    private IEnumerator PourRoutine()
    {
        bool previousKinematic = false;
        if (rb != null)
        {
            previousKinematic = rb.isKinematic;
            rb.isKinematic = true;
        }

        Vector3 startPos = useLocalSpace ? transform.localPosition : transform.position;
        Vector3 liftedPos = startPos + Vector3.up * liftHeight;
        Quaternion startRot = transform.localRotation;
        Quaternion targetRot = startRot * Quaternion.Euler(0f, 0f, tiltAngleZ);

        // 1. Nâng beaker cao lên trước khi đổ
        float t = 0f;
        while (t < liftDuration)
        {
            t += Time.deltaTime;
            float smooth = Mathf.SmoothStep(0f, 1f, t / liftDuration);
            Vector3 currentPos = Vector3.Lerp(startPos, liftedPos, smooth);
            if (useLocalSpace) transform.localPosition = currentPos;
            else transform.position = currentPos;
            yield return null;
        }
        if (useLocalSpace) transform.localPosition = liftedPos;
        else transform.position = liftedPos;

        // 2. Nghiêng đổ nước
        t = 0f;
        while (t < tiltDuration)
        {
            t += Time.deltaTime;
            float smooth = Mathf.SmoothStep(0f, 1f, t / tiltDuration);
            transform.localRotation = Quaternion.Slerp(startRot, targetRot, smooth);
            yield return null;
        }
        transform.localRotation = targetRot;
        if (holdDuration > 0f)
            yield return new WaitForSeconds(holdDuration);

        // 3. Trả góc nghiêng về ban đầu
        t = 0f;
        while (t < returnDuration)
        {
            t += Time.deltaTime;
            float smooth = Mathf.SmoothStep(0f, 1f, t / returnDuration);
            transform.localRotation = Quaternion.Slerp(targetRot, startRot, smooth);
            yield return null;
        }
        transform.localRotation = startRot;

        // 4. Hạ beaker về vị trí ban đầu
        t = 0f;
        while (t < liftDuration)
        {
            t += Time.deltaTime;
            float smooth = Mathf.SmoothStep(0f, 1f, t / liftDuration);
            Vector3 currentPos = Vector3.Lerp(liftedPos, startPos, smooth);
            if (useLocalSpace) transform.localPosition = currentPos;
            else transform.position = currentPos;
            yield return null;
        }
        if (useLocalSpace) transform.localPosition = startPos;
        else transform.position = startPos;
        if (rb != null)
        {
            rb.isKinematic = previousKinematic;
        }
        pourRoutine = null;
    }

    public void SetCondition(ReactionCondition condition, bool active)
    {
        if (active) currentCondition |= condition;
        else currentCondition &= ~condition;
        if (active) TryStartReaction();
    }

    public void SetHoldPouring(bool isPouring)
    {
        isHoldPouringInProgress = isPouring;
        if (!isHoldPouringInProgress)
        {
            TryStartReaction();
        }
    }
    public void TryStartReaction()
    {
        if (isHoldPouringInProgress) return;
        if (reactionCoroutine != null) return;
        if (reactionDatabase == null || substanceVolumes.Count == 0) return;
        var presentSubstances = new HashSet<SubstanceData>(substanceVolumes.Keys);
        ReactionData bestReaction = reactionDatabase.FindBest(presentSubstances, currentCondition);
        if (bestReaction == null) return;
        float startScale = GetLimitingReactionScale(bestReaction);
        if (startScale <= 0f || startScale == float.MaxValue) return;
        reactionCoroutine = StartCoroutine(ProgressiveReaction(bestReaction, startScale));
    }

    private IEnumerator ProgressiveReaction(ReactionData reaction, float startScale)
    {
        yield return null;
        // HUD listens to this exact log message.
        Debug.Log("Phản ứng đang xảy ra!");
        while (true)
        {
            if (currentCondition == ReactionCondition.None) break;
            if (substanceVolumes.Count == 0) break;
            int activeBits = CountActiveConditionBits();
            float speed = 1f + (comboSpeedBonus - 1f) * (activeBits - 1);
            float step = (Time.deltaTime / Mathf.Max(0.5f, reactionDuration)) * speed;
            if (step <= 0f) { yield return null; continue; }
            float limit = GetLimitingReactionScale(reaction);
            if (limit <= 0f || limit == float.MaxValue) break;
            float tickScale = Mathf.Min(startScale * step, limit);
            if (tickScale <= 0f) { yield return null; continue; }
            bool exhausted = ApplyReactionSlice(reaction, tickScale);
            RecordProducedReaction(reaction, currentCondition);
            // Capture evidence only when the engine actually produces material.
            RecalculateTotalVolume();
            UpdateVisuals();
            if (exhausted) break;
            yield return null;
        }
        reactionCoroutine = null;
        Debug.Log("Phản ứng hoàn tất!");
    }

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
                exhausted = true;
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
        float totalLiquidVolume = 0f;
        Color liquidBlendedColor = Color.clear;
        float totalColoredLiquidVolume = 0f;

        float totalSolidVolume = 0f;
        Color solidBlendedColor = Color.clear;
        float totalColoredSolidVolume = 0f;

        foreach (var kvp in substanceVolumes)
        {
            SubstanceData substance = kvp.Key;
            float volume = kvp.Value;

            if (substance == null || volume <= 0f || substance.isGas)
                continue;

            if (substance.isSolid)
            {
                totalSolidVolume += volume;
                if (!substance.isColorless)
                {
                    solidBlendedColor += substance.color * volume;
                    totalColoredSolidVolume += volume;
                }
            }
            else
            {
                totalLiquidVolume += volume;
                if (!substance.isColorless)
                {
                    liquidBlendedColor += substance.color * volume;
                    totalColoredLiquidVolume += volume;
                }
            }
        }

        if (liquidTransform != null)
        {
            float liquidFillRatio = Mathf.Clamp01(totalLiquidVolume / Mathf.Max(1f, maxCapacityMl));
            liquidTransform.gameObject.SetActive(liquidFillRatio > 0f);
            Vector3 scale = liquidTransform.localScale;
            scale.y = liquidFillRatio;
            liquidTransform.localScale = scale;
        }

        if (liquidRenderer != null && totalLiquidVolume > 0f)
        {
            if (totalColoredLiquidVolume == 0f)
            {
                liquidBlendedColor = new Color(0.9f, 0.95f, 1f, 0.3f);
            }
            else
            {
                liquidBlendedColor /= totalColoredLiquidVolume;
                liquidBlendedColor.a = 0.85f;
            }
            ApplyColor(liquidRenderer, liquidBlendedColor);
        }

        if (solidTransform != null)
        {
            float solidFillRatio = Mathf.Clamp01(totalSolidVolume / Mathf.Max(1f, maxCapacityMl));
            solidTransform.gameObject.SetActive(solidFillRatio > 0f);
            Vector3 solidScale = solidTransform.localScale;
            solidScale.y = solidFillRatio;
            solidTransform.localScale = solidScale;
        }

        if (solidRenderer != null && totalSolidVolume > 0f)
        {
            if (totalColoredSolidVolume == 0f)
            {
                solidBlendedColor = Color.white;
            }
            else
            {
                solidBlendedColor /= totalColoredSolidVolume;
            }
            solidBlendedColor.a = 1f;
            ApplyColor(solidRenderer, solidBlendedColor);
        }
    }

    private void ApplyColor(Renderer targetRenderer, Color color)
    {
        Material mat = targetRenderer.material;
        if (mat.HasProperty("_BaseColor"))
        {
            mat.SetColor("_BaseColor", color);
        }
        if (mat.HasProperty("_Color"))
        {
            mat.color = color;
        }
    }
    private float CalculateMassFromMoles(SubstanceData substance, float moles)
    {
        if (substance == null || moles <= 0f) return 0f;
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
                return 0f;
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
        electrolysis.ReceiveSolution(substanceVolumes, LastProducedReaction, LastProducedConditions);
        ClearBeaker();
    }
    private void OnTriggerExit(Collider other)
    {
        if (other.gameObject.CompareTag("BottleInSink"))
            isAtSinkArea = false;
    }
    private void OnTriggerEnter(Collider other)
    {
        if (other.gameObject.CompareTag("BottleInSink"))
            isAtSinkArea = true;
    }
}
