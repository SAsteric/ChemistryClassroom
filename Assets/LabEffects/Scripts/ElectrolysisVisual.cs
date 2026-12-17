using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class ElectrolysisVisual : MonoBehaviour
{
    public enum Pole { Cathode, Anode }

    [System.Serializable]
    public sealed class Profile
    {
        [Min(0)] public float voltage = 6;
        [Range(0, 1)] public float cathodeBubbles = 0.8f;
        [Range(0, 1)] public float anodeBubbles = 0.4f;
    }

    [SerializeField] private ElectrolysisParticles particles;
    [SerializeField] private ElectrolysisLiquid liquid;
    [SerializeField] private ElectrolysisElectrodes electrodes;
    [SerializeField] private Renderer powerLight;
    [SerializeField] private TMP_Text voltageDisplay;
    [SerializeField] private Profile defaultProfile = new Profile();
    private readonly Dictionary<SubstanceData, float> solutionVolumes = new Dictionary<SubstanceData, float>();
    [SerializeField] private float maxCapacityMl = 250f;
    [SerializeField] private float colorTransitionDuration = 0.5f;

    [Header("Phản ứng điện phân")]
    [SerializeField] private ReactionDatabase reactionDatabase;
    [SerializeField] private float reactionDuration = 4f;
    [SerializeField] private ReactionCondition electrolysisCondition = ReactionCondition.Electricity;
    private Coroutine electrolysisCoroutine;

    // Mission V3: reaction evidence travels with the actual solution.
    private ReactionData lastProducedReaction;
    private ReactionCondition lastProducedConditions;
    public IReadOnlyDictionary<SubstanceData, float> SolutionVolumes => solutionVolumes;
    public bool IsReactionRunning => electrolysisCoroutine != null;
    [Header("Hiệu ứng bám điện cực")]
    [SerializeField, Min(0.1f)] private float maxSolidDepositMass = 50f;

    public void Configure(ElectrolysisParticles particleEffects, ElectrolysisLiquid liquidEffects,
        ElectrolysisElectrodes electrodeEffects, Renderer indicator, TMP_Text display)
    {
        particles = particleEffects;
        liquid = liquidEffects;
        electrodes = electrodeEffects;
        powerLight = indicator;
        voltageDisplay = display;
    }

    private void Awake()
    {
        if (reactionDatabase == null)
        {
            reactionDatabase = ReactionDatabase.Load();
        }
    }
    private void Start() => ResetVisuals();
    private void OnDisable() => StopElectrolysisReaction();
    public void Play() => Play(defaultProfile);

    public void Play(Profile profile)
    {
        if (profile == null)
            return;
        SetPowerDisplay(true, profile.voltage);
        SetBubbles(Pole.Cathode, profile.cathodeBubbles);
        SetBubbles(Pole.Anode, profile.anodeBubbles);
        SetSurfaceEffects(Pole.Cathode, profile.cathodeBubbles);
        SetSurfaceEffects(Pole.Anode, profile.anodeBubbles);
        StartElectrolysisReaction(electrolysisCondition);
    }

    public void Stop()
    {
        StopElectrolysisReaction();
        if (particles != null) particles.StopEmission();
        if (liquid != null) liquid.FreezeColor();
        SetPowerDisplay(false, 0);
    }

    public void ResetVisuals()
    {
        Stop();
        ClearSolution();
        if (particles != null) particles.Clear();
        if (liquid != null) liquid.ResetLiquid();
        if (electrodes != null) electrodes.ResetElectrodes();
    }

    /// <summary>Sủi bọt khí.</summary>
    public void SetBubbles(Pole pole, float intensity)
    {
        if (particles != null) particles.SetBubbles(pole, intensity);
    }
    /// <summary>Hiệu ứng bề mặt.</summary>
    public void SetSurfaceEffects(Pole pole, float intensity)
    {
        if (particles != null) particles.SetSurfaceEffects(pole, intensity);
    }
    /// <summary>Màu khí thoát ra qua ống.</summary>
    public void SetGasRelease(Pole pole, SubstanceData substance, float intensity)
    {
        if (particles != null)
            particles.SetGasRelease(pole, ResolveSubstanceColor(substance, new Color(0.8f, 0.72f, 0.35f, 0.55f)), intensity);
    }
    /// <summary>Màu kết tủa.</summary>
    public void SetPrecipitate(SubstanceData substance, float intensity, float settlingSpeed)
    {
        if (particles != null)
            particles.SetPrecipitate(ResolveSubstanceColor(substance, new Color(0.85f, 0.6f, 0.27f)), intensity, settlingSpeed);
    }
    /// <summary>Màu dung dịch trong bình.</summary>
    public void SetLiquidColor(SubstanceData substance, float duration)
    {
        if (liquid != null)
            liquid.SetLiquidColor(ResolveSubstanceColor(substance, Color.white), duration);
    }
    /// <summary>Màu chảy ra từ vòi.</summary>
    public void SpreadLiquidColor(Pole pole, SubstanceData substance, float duration)
    {
        if (liquid != null)
            liquid.SpreadLiquidColor(pole, ResolveSubstanceColor(substance, Color.white), duration);
    }
    /// <summary>Mực nước.</summary>
    public void SetLiquidLevels(float cathodeLevel, float anodeLevel)
    {
        if (liquid != null) liquid.SetLevels(cathodeLevel, anodeLevel);
    }
    /// <summary>Màu chất rắn bám vào điện cực.</summary>
    public void SetMetalDeposit(Pole pole, float amount)
    {
        if (electrodes != null) electrodes.SetMetalDeposit(pole, amount);
    }
    /// <summary>Mức độ ăn mòn điện cực.</summary>
    public void SetElectrodeCorrosion(Pole pole, float amount)
    {
        if (electrodes != null) electrodes.SetElectrodeCorrosion(pole, amount);
    }
    /// <summary>Mức độ kết tinh / bám tinh thể trên điện cực.</summary>
    public void SetCrystalGrowth(Pole pole, float amount)
    {
        if (electrodes != null) electrodes.SetCrystalGrowth(pole, amount);
    }

    private static Color ResolveSubstanceColor(SubstanceData substance, Color fallback)
    {
        if (substance == null) return fallback;
        if (substance.isColorless) return new Color(1f, 1f, 1f, 0.15f);
        return substance.color;
    }

    public void SetPowerDisplay(bool isOn, float voltage)
    {
        if (powerLight != null) powerLight.enabled = isOn;
        if (voltageDisplay != null) voltageDisplay.text = isOn ? $"{Mathf.Max(0, voltage):0.0} V" : string.Empty;
    }

    // Retain the original signature for existing callers.
    public void ReceiveSolution(IReadOnlyDictionary<SubstanceData, float> incomingSubstances) =>
        ReceiveSolution(incomingSubstances, null, ReactionCondition.None);

    public void ReceiveSolution(IReadOnlyDictionary<SubstanceData, float> incomingSubstances,
        ReactionData incomingReaction, ReactionCondition incomingConditions)
    {
        if (incomingSubstances == null)
            return;
        lastProducedReaction = incomingReaction;
        lastProducedConditions = incomingConditions;
        foreach (var kvp in incomingSubstances)
        {
            if (kvp.Key == null || kvp.Value <= 0f)
                continue;
            if (solutionVolumes.ContainsKey(kvp.Key))
                solutionVolumes[kvp.Key] += kvp.Value;
            else
                solutionVolumes.Add(kvp.Key, kvp.Value);
        }
        RefreshSolutionVisuals();
    }

    public void ClearSolution()
    {
        StopElectrolysisReaction();
        solutionVolumes.Clear();
        lastProducedReaction = null;
        lastProducedConditions = ReactionCondition.None;
        SetLiquidLevels(0f, 0f);
        if (liquid != null)
        {
            liquid.ResetLiquid();
        }
    }

    public void AddAllToBeaker(BeakerController beaker)
    {
        if (beaker == null)
            beaker = FindAnyObjectByType<BeakerController>();
        if (beaker == null || solutionVolumes.Count == 0)
            return;

        StopElectrolysisReaction();
        var snapshot = new List<KeyValuePair<SubstanceData, float>>(solutionVolumes);
        bool transferredAny = false;

        foreach (var kvp in snapshot)
        {
            SubstanceData substance = kvp.Key;
            float amount = kvp.Value;

            if (substance == null || amount <= 0f)
                continue;

            if (substance.isGas)
                continue;

            beaker.AddSubstance(substance, amount);
            transferredAny = true;
        }

        if (transferredAny)
        {
            beaker.RecordProducedReaction(lastProducedReaction, lastProducedConditions);
        }

        ClearSolution();
    }
    /// <summary>
    /// Đẩy chất khí (isGas) thu được từ quá trình điện phân sang SampleReceive.
    /// </summary>
    /// <summary>
    /// Đẩy chất khí (isGas) thu được từ quá trình điện phân sang SampleReceive mang tag SampleGas.
    /// </summary>
    public void AddGasToSample()
    {
        GameObject sample = GameObject.FindWithTag("SampleGasBottle");
        if (sample == null)
            return;

        SampleReceive targetSample = sample.GetComponent<SampleReceive>();
        if (targetSample == null || solutionVolumes.Count == 0)
            return;

        StopElectrolysisReaction();

        // Tìm chất khí có thể tích lớn nhất trong bình điện phân
        SubstanceData selectedGas = null;
        float maxVolume = 0f;

        foreach (var kvp in solutionVolumes)
        {
            SubstanceData sub = kvp.Key;
            float vol = kvp.Value;

            if (sub != null && vol > 0f && sub.isGas)
            {
                if (vol > maxVolume)
                {
                    maxVolume = vol;
                    selectedGas = sub;
                }
            }
        }

        if (selectedGas == null)
            return;

        // Nếu ống thu khí đang chứa chất khác thì không trộn đè
        if (targetSample.substanceData != null && targetSample.currentVolumeMl > 0f && targetSample.substanceData != selectedGas)
            return;

        targetSample.substanceData = selectedGas;
        targetSample.currentVolumeMl += maxVolume;
        targetSample.UpdateVisuals();

        // Xóa chất khí đã thu khỏi bình điện phân và tắt hiệu ứng thoát khí (nếu có)
        solutionVolumes.Remove(selectedGas);
        if (particles != null)
        {
            particles.StopEmission();
        }
        RefreshSolutionVisuals();
        Debug.Log("Đã chuyển chất khí sang bình!");
    }

    /// <summary>
    /// Đẩy chất rắn (isSolid) thu được sau điện phân sang SampleReceive mang tag SampleDish.
    /// </summary>
    public void AddSolidToSample()
    {
        GameObject sample = GameObject.FindWithTag("SampleDish");
        if (sample == null)
            return;

        SampleReceive targetSample = sample.GetComponent<SampleReceive>();
        if (targetSample == null || solutionVolumes.Count == 0)
            return;

        StopElectrolysisReaction();

        SubstanceData selectedSolid = null;
        float solidAmount = 0f;

        foreach (var kvp in solutionVolumes)
        {
            SubstanceData sub = kvp.Key;
            float amount = kvp.Value;

            if (sub != null && amount > 0f && sub.isSolid)
            {
                if (amount > solidAmount)
                {
                    solidAmount = amount;
                    selectedSolid = sub;
                }
            }
        }

        if (selectedSolid == null)
            return;

        // Nếu khay/ống mẫu đang chứa chất khác thì không trộn đè
        if (targetSample.substanceData != null && targetSample.currentVolumeMl > 0f && targetSample.substanceData != selectedSolid)
            return;

        targetSample.substanceData = selectedSolid;
        targetSample.currentVolumeMl += solidAmount;
        targetSample.UpdateVisuals();

        // Xóa chất rắn đã lấy khỏi bình điện phân và reset phần kim loại bám trên điện cực
        solutionVolumes.Remove(selectedSolid);
        if (electrodes != null)
        {
            electrodes.SetMetalDeposit(Pole.Cathode, 0f);
            electrodes.SetMetalDeposit(Pole.Anode, 0f);
            electrodes.SetCrystalGrowth(Pole.Cathode, 0f);
            electrodes.SetCrystalGrowth(Pole.Anode, 0f);
        }
        RefreshSolutionVisuals();
        Debug.Log("Đã chuyển chất rắn sang chén!");
    }
    public void StartElectrolysisReaction(ReactionCondition condition)
    {
        if (electrolysisCoroutine != null)
            return;
        if (reactionDatabase == null)
            reactionDatabase = ReactionDatabase.Load();
        if (reactionDatabase == null || solutionVolumes.Count == 0)
            return;
        var presentSubstances = new HashSet<SubstanceData>(solutionVolumes.Keys);
        ReactionData bestReaction = reactionDatabase.FindBest(presentSubstances, condition);
        if (bestReaction == null)
            return;
        float startScale = GetLimitingReactionScale(bestReaction);
        if (startScale <= 0f || float.IsInfinity(startScale))
            return;
        electrolysisCoroutine = StartCoroutine(ElectrolysisReactionRoutine(bestReaction, startScale, condition));
    }

    public void StopElectrolysisReaction()
    {
        if (electrolysisCoroutine != null)
        {
            StopCoroutine(electrolysisCoroutine);
            electrolysisCoroutine = null;
        }
    }

    private IEnumerator ElectrolysisReactionRoutine(ReactionData reaction, float startScale, ReactionCondition actualCondition)
    {
        yield return null;
        Debug.Log("Phản ứng điện phân đang xảy ra!");

        bool producesSolid = false;
        foreach (var product in reaction.products)
        {
            if (product.substance != null && product.substance.isSolid)
            {
                producesSolid = true;
                break;
            }
        }

        float totalElapsed = 0f;
        float duration = Mathf.Max(0.5f, reactionDuration);

        while (true)
        {
            if (solutionVolumes.Count == 0)
                break;

            float step = Time.deltaTime / duration;
            if (step <= 0f)
            {
                yield return null;
                continue;
            }

            float limit = GetLimitingReactionScale(reaction);
            if (limit <= 0f || float.IsInfinity(limit))
                break;

            float tickScale = Mathf.Min(startScale * step, limit);
            if (tickScale <= 0f)
            {
                yield return null;
                continue;
            }

            bool exhausted = ApplyReactionSlice(reaction, tickScale);
            lastProducedReaction = reaction;
            lastProducedConditions = actualCondition;

            if (producesSolid)
            {
                totalElapsed += Time.deltaTime;
                float depositProgress = Mathf.Clamp01(totalElapsed / duration);

                SetMetalDeposit(Pole.Cathode, depositProgress);
                SetCrystalGrowth(Pole.Cathode, depositProgress);
            }

            RefreshSolutionVisuals();

            if (exhausted)
                break;

            yield return null;
        }

        if (producesSolid)
        {
            SetMetalDeposit(Pole.Cathode, 1f);
            SetCrystalGrowth(Pole.Cathode, 1f);
        }

        electrolysisCoroutine = null;
        Debug.Log("Phản ứng điện phân hoàn tất.");
    }

    private bool ApplyReactionSlice(ReactionData reaction, float scale)
    {
        bool exhausted = false;
        List<SubstanceData> keysToRemove = new List<SubstanceData>();
        foreach (var reactant in reaction.reactants)
        {
            SubstanceData sub = reactant.substance;
            if (sub == null)
                continue;
            int coef = Mathf.Max(1, reactant.count);
            float consumedMass = scale * coef * Mathf.Max(1f, sub.molarMass);
            if (solutionVolumes.TryGetValue(sub, out float currentVolume))
            {
                float remaining = currentVolume - consumedMass;
                if (remaining <= 0.001f)
                {
                    keysToRemove.Add(sub);
                    exhausted = true;
                }
                else
                {
                    solutionVolumes[sub] = remaining;
                }
            }
            else
            {
                exhausted = true;
            }
        }
        foreach (var key in keysToRemove)
        {
            solutionVolumes.Remove(key);
        }
        foreach (var product in reaction.products)
        {
            if (product.substance == null)
                continue;
            int coef = Mathf.Max(1, product.count);
            float producedMass = scale * coef * Mathf.Max(1f, product.substance.molarMass);
            if (solutionVolumes.ContainsKey(product.substance))
                solutionVolumes[product.substance] += producedMass;
            else
                solutionVolumes.Add(product.substance, producedMass);
        }
        return exhausted;
    }

    private float GetLimitingReactionScale(ReactionData reaction)
    {
        float minScale = float.MaxValue;
        foreach (var reactant in reaction.reactants)
        {
            SubstanceData sub = reactant.substance;
            if (sub == null)
                continue;
            if (sub.molarMass <= 0f)
                return 0f;
            if (!solutionVolumes.TryGetValue(sub, out float volumeMl) || volumeMl <= 0f)
                return 0f;
            int coef = Mathf.Max(1, reactant.count);
            float moles = volumeMl / sub.molarMass;
            float scale = moles / coef;
            if (scale < minScale)
                minScale = scale;
        }
        return minScale == float.MaxValue ? 0f : minScale;
    }

    private void RefreshSolutionVisuals()
    {
        float totalLiquidVolume = 0f;
        SubstanceData dominantLiquid = null;
        float maxLiquidVolume = -1f;

        foreach (var kvp in solutionVolumes)
        {
            SubstanceData sub = kvp.Key;
            float vol = kvp.Value;

            if (sub == null || vol <= 0f || sub.isGas)
                continue;

            totalLiquidVolume += vol;

            if (!sub.isSolid && vol > maxLiquidVolume)
            {
                maxLiquidVolume = vol;
                dominantLiquid = sub;
            }
        }

        float levelRatio = Mathf.Clamp01(totalLiquidVolume / Mathf.Max(1f, maxCapacityMl));
        SetLiquidLevels(levelRatio, levelRatio);

        if (dominantLiquid != null)
        {
            SetLiquidColor(dominantLiquid, colorTransitionDuration);
        }
    }
}
