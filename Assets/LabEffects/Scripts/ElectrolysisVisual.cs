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
        [Min(0)] public float voltage=6;
        [Range(0,1)] public float cathodeBubbles=.8f;
        [Range(0,1)] public float anodeBubbles=.4f;
    }
    [SerializeField] private ElectrolysisParticles particles;
    [SerializeField] private ElectrolysisLiquid liquid;
    [SerializeField] private ElectrolysisElectrodes electrodes;
    [SerializeField] private Renderer powerLight;
    [SerializeField] private TMP_Text voltageDisplay;
    [SerializeField] private Profile defaultProfile = new Profile();
    private readonly Dictionary<SubstanceData,float> solutionVolumes=new Dictionary<SubstanceData,float>();
    [SerializeField] private float maxCapacityMl=250f;
    [SerializeField] private float colorTransitionDuration=.5f;
    [Header("Phản ứng điện phân")]
    [SerializeField] private ReactionDatabase reactionDatabase;
    [SerializeField] private float reactionDuration=4f;
    [SerializeField] private ReactionCondition electrolysisCondition=ReactionCondition.Electricity;
    private Coroutine electrolysisCoroutine;
    private ReactionData lastProducedReaction;
    private ReactionCondition lastProducedConditions;
    public IReadOnlyDictionary<SubstanceData,float> SolutionVolumes=>solutionVolumes;
    public bool IsReactionRunning=>electrolysisCoroutine!=null;
    private AudioManager audio;
    [Header("Hiệu ứng bám điện cực")]
    [SerializeField,Min(.1f)] private float maxSolidDepositMass=50f;
    public void Configure(ElectrolysisParticles particleEffects,ElectrolysisLiquid liquidEffects,ElectrolysisElectrodes electrodeEffects,Renderer indicator,TMP_Text display)
    {particles=particleEffects;liquid=liquidEffects;electrodes=electrodeEffects;powerLight=indicator;voltageDisplay=display;}
    private void Awake(){if(reactionDatabase==null)reactionDatabase=ReactionDatabase.Load();audio = FindAnyObjectByType<AudioManager>(); }
    private void Start()=>ResetVisuals();
    private void OnDisable()=>StopElectrolysisReaction();
    public void Play()=>Play(defaultProfile);
    public void Play(Profile profile)
    {
        if(profile==null)return;
        SetPowerDisplay(true,profile.voltage);SetBubbles(Pole.Cathode,profile.cathodeBubbles);SetBubbles(Pole.Anode,profile.anodeBubbles);
        SetSurfaceEffects(Pole.Cathode,profile.cathodeBubbles);SetSurfaceEffects(Pole.Anode,profile.anodeBubbles);StartElectrolysisReaction(electrolysisCondition);audio.PlayElectrolysisLoop();
    }
    public void Stop(){StopElectrolysisReaction();if(particles!=null)particles.StopEmission();if(liquid!=null)liquid.FreezeColor();SetPowerDisplay(false,0);audio.StopElectrolysisLoop(); }
    public void ResetVisuals(){Stop();ClearSolution();if(particles!=null)particles.Clear();if(liquid!=null)liquid.ResetLiquid();if(electrodes!=null)electrodes.ResetElectrodes();}
    public void SetBubbles(Pole pole,float intensity){if(particles!=null)particles.SetBubbles(pole,intensity);}
    public void SetSurfaceEffects(Pole pole,float intensity){if(particles!=null)particles.SetSurfaceEffects(pole,intensity);}
    public void SetGasRelease(Pole pole,SubstanceData substance,float intensity){if(particles!=null)particles.SetGasRelease(pole,ResolveSubstanceColor(substance,new Color(.8f,.72f,.35f,.55f)),intensity);}
    public void SetPrecipitate(SubstanceData substance,float intensity,float settlingSpeed){if(particles!=null)particles.SetPrecipitate(ResolveSubstanceColor(substance,new Color(.85f,.6f,.27f)),intensity,settlingSpeed);}
    public void SetLiquidColor(SubstanceData substance,float duration){if(liquid!=null)liquid.SetLiquidColor(ResolveSubstanceColor(substance,Color.white),duration);}
    public void SpreadLiquidColor(Pole pole,SubstanceData substance,float duration){if(liquid!=null)liquid.SpreadLiquidColor(pole,ResolveSubstanceColor(substance,Color.white),duration);}
    public void SetLiquidLevels(float cathodeLevel,float anodeLevel){if(liquid!=null)liquid.SetLevels(cathodeLevel,anodeLevel);}
    public void SetMetalDeposit(Pole pole,float amount){if(electrodes!=null)electrodes.SetMetalDeposit(pole,amount);}
    public void SetDepositColor(Pole pole, SubstanceData substance)
    {
        if (electrodes != null)
            electrodes.SetDepositColor(pole, ResolveSubstanceColor(substance, Color.white));
    }
    public void SetElectrodeCorrosion(Pole pole,float amount){if(electrodes!=null)electrodes.SetElectrodeCorrosion(pole,amount);}
    public void SetCrystalGrowth(Pole pole,float amount){if(electrodes!=null)electrodes.SetCrystalGrowth(pole,amount);}
    private static Color ResolveSubstanceColor(SubstanceData substance,Color fallback)=>substance==null?fallback:substance.isColorless?new Color(1f,1f,1f,.15f):substance.color;
    public void SetPowerDisplay(bool isOn,float voltage){if(powerLight!=null)powerLight.enabled=isOn;if(voltageDisplay!=null)voltageDisplay.text=isOn?$"{Mathf.Max(0,voltage):0.0} V":string.Empty;}
    public void ReceiveSolution(IReadOnlyDictionary<SubstanceData,float> incomingSubstances)=>ReceiveSolution(incomingSubstances,null,ReactionCondition.None);
    public void ReceiveSolution(IReadOnlyDictionary<SubstanceData,float> incomingSubstances,ReactionData incomingReaction,ReactionCondition incomingConditions)
    {
        if(incomingSubstances==null)return;
        StopElectrolysisReaction();
        lastProducedReaction=incomingReaction;lastProducedConditions=incomingConditions;
        foreach(var kvp in incomingSubstances)
        {
            if(kvp.Key==null||kvp.Value<=0f||float.IsNaN(kvp.Value)||float.IsInfinity(kvp.Value))continue;
            if(solutionVolumes.ContainsKey(kvp.Key))solutionVolumes[kvp.Key]+=kvp.Value;else solutionVolumes.Add(kvp.Key,kvp.Value);
        }
        RefreshSolutionVisuals();
    }
    public void ClearSolution(){StopElectrolysisReaction();solutionVolumes.Clear();lastProducedReaction=null;lastProducedConditions=ReactionCondition.None;SetLiquidLevels(0f,0f);if(liquid!=null)liquid.ResetLiquid();}
    public void AddAllToBeaker(BeakerController beaker)
    {
        if(beaker==null)beaker=FindAnyObjectByType<BeakerController>();if(beaker==null||solutionVolumes.Count==0)return;
        StopElectrolysisReaction();var snapshot=new List<KeyValuePair<SubstanceData,float>>(solutionVolumes);bool transferredAny=false;
        foreach(var kvp in snapshot){SubstanceData substance=kvp.Key;float amount=kvp.Value;if(substance==null||amount<=0f||substance.isGas)continue;beaker.AddSubstance(substance,amount);transferredAny=true;}
        if(transferredAny)beaker.RecordProducedReaction(lastProducedReaction,lastProducedConditions);ClearSolution();
    }
    private bool IsProducedElectrolysisProduct(SubstanceData substance)
    {
        return substance!=null&&lastProducedReaction!=null&&lastProducedReaction.products!=null&&(lastProducedConditions&ReactionCondition.Electricity)!=0&&lastProducedReaction.products.Exists(p=>p!=null&&p.substance==substance);
    }

    // Original UnityEvent entry points are preserved.
    public void AddGasToSample() { TryCollectProduct(true, out _); }
    public void AddSolidToSample() { TryCollectProduct(false, out _); }

    // Returns a real transfer result, not a guessed difference in one object's volume.
    public bool TryCollectProduct(bool gas, out string message)
    {
        string phase = gas ? "khí" : "rắn";
        string tag = gas ? "SampleGasBottle" : "SampleDish";
        if (IsReactionRunning)
            return CollectionFailed("Phản ứng đang diễn ra. Hãy chờ hoàn tất.", out message);
        if (lastProducedReaction == null || (lastProducedConditions & ReactionCondition.Electricity) == 0)
            return CollectionFailed("Chưa có sản phẩm điện phân hợp lệ.", out message);

        var products = new List<KeyValuePair<SubstanceData,float>>();
        foreach (var kvp in solutionVolumes)
        {
            SubstanceData sub = kvp.Key;
            if (sub == null || kvp.Value <= 0f || float.IsNaN(kvp.Value) || float.IsInfinity(kvp.Value)) continue;
            if ((gas ? sub.isGas : sub.isSolid && !sub.isGas) && IsProducedElectrolysisProduct(sub))
                products.Add(kvp);
        }
        if (products.Count == 0)
            return CollectionFailed($"Không còn sản phẩm {phase} để thu.", out message);
        products.Sort((a,b) => b.Value.CompareTo(a.Value));

        GameObject[] containers;
        try { containers = GameObject.FindGameObjectsWithTag(tag); }
        catch (UnityException)
        { return CollectionFailed($"Thiếu tag {tag} trong Project Settings.", out message); }
        var receivers = new List<SampleReceive>();
        bool foundTagged = false;
        foreach (GameObject container in containers)
        {
            if (container == null || container.scene != gameObject.scene) continue;
            foundTagged = true;
            // Prefer the tagged object, then its own children. Do not search unrelated scene roots.
            foreach (SampleReceive receiver in container.GetComponentsInChildren<SampleReceive>(false))
                if (receiver != null && receiver.isActiveAndEnabled && !receivers.Contains(receiver))
                    receivers.Add(receiver);
        }
        if (!foundTagged)
            return CollectionFailed($"Không tìm thấy {tag} đang hoạt động. Đặt bình/chén mẫu ra bàn.", out message);
        if (receivers.Count == 0)
            return CollectionFailed($"{tag} thiếu SampleReceive hoặc component đang tắt. Kiểm tra Inspector.", out message);

        // Prefer an existing compatible sample, then an empty receiver; never mix different
        // products or overwrite mission provenance to force a collection.
        for (int pass = 0; pass < 2; pass++)
        foreach (var product in products)
        foreach (SampleReceive receiver in receivers)
        {
            bool occupied = receiver.currentVolumeMl > 0f;
            if ((pass == 0 && !occupied) || (pass == 1 && occupied)) continue;
            if (occupied && (receiver.substanceData != product.Key ||
                receiver.ProducedReaction != lastProducedReaction ||
                receiver.ProducedConditions != lastProducedConditions)) continue;
            if (!receiver.TryReceiveProducedSample(product.Key, product.Value, lastProducedReaction, lastProducedConditions)) continue;

            // Remove only after the receiver accepted the sample.
            solutionVolumes.Remove(product.Key);
            if (gas)
            {
                if (particles != null) particles.StopEmission();
            }
            else if (electrodes != null)
            {
                bool remainingSolid = false;
                foreach (var item in solutionVolumes)
                    if (item.Key != null && item.Key.isSolid && !item.Key.isGas && item.Value > 0f && IsProducedElectrolysisProduct(item.Key))
                    { remainingSolid = true; break; }
                if (!remainingSolid)
                {
                    electrodes.SetMetalDeposit(Pole.Cathode,0f); electrodes.SetMetalDeposit(Pole.Anode,0f);
                    electrodes.SetCrystalGrowth(Pole.Cathode,0f); electrodes.SetCrystalGrowth(Pole.Anode,0f);
                }
            }
            RefreshSolutionVisuals();
            message = $"Đã thu {phase}: {product.Key.Formula} ({product.Value:0.###}).";
            Debug.Log($"[Electrolysis collection] {message} -> {receiver.name}; sample total={receiver.currentVolumeMl:0.###}", receiver);
            return true;
        }
        return CollectionFailed($"Bình/chén mẫu không tương thích với sản phẩm {phase}. Dùng mẫu trống phù hợp.", out message);
    }

    private bool CollectionFailed(string reason, out string message)
    {
        message = reason;
        Debug.LogWarning("[Electrolysis collection] " + reason, this);
        return false;
    }

    // Virtual molten mode; wire an existing UI Toggle to this public method if required.
    public void SetMoltenMode(bool enabled){if(IsReactionRunning)return;electrolysisCondition=enabled?ReactionCondition.Heat|ReactionCondition.Electricity:ReactionCondition.Electricity;}
    public void ConfigureModeForCurrentFeed()
    {
        if(IsReactionRunning)return;
        if(reactionDatabase==null)reactionDatabase=ReactionDatabase.Load();
        bool molten=false;
        if(reactionDatabase!=null&&reactionDatabase.reactions!=null)
            foreach(var r in reactionDatabase.reactions)
            {
                if(r==null||r.reactants==null||(r.conditions&(ReactionCondition.Heat|ReactionCondition.Electricity))!=(ReactionCondition.Heat|ReactionCondition.Electricity))continue;
                if(r.reactants.Count!=solutionVolumes.Count)continue;
                bool exact=true;
                foreach(var a in r.reactants)if(a==null||a.substance==null||!solutionVolumes.TryGetValue(a.substance,out float amount)||amount<=0f){exact=false;break;}
                if(exact){molten=true;break;}
            }
        SetMoltenMode(molten);
    }
    public void StartElectrolysisReaction(ReactionCondition condition)
    {
        if(electrolysisCoroutine!=null)return;if(reactionDatabase==null)reactionDatabase=ReactionDatabase.Load();
        if(reactionDatabase==null||solutionVolumes.Count==0||(condition&ReactionCondition.Electricity)==0)return;
        var present=new HashSet<SubstanceData>(solutionVolumes.Keys);
        var matches=reactionDatabase.GetMatches(present,condition);
        matches.Sort((a,b)=>b.reactants.Count.CompareTo(a.reactants.Count));
        foreach(ReactionData reaction in matches)
        {
            if(reaction==null||(reaction.conditions&ReactionCondition.Electricity)==0)continue;
            float startScale=GetLimitingReactionScale(reaction);if(startScale<=0f||float.IsNaN(startScale)||float.IsInfinity(startScale)||startScale==float.MaxValue)continue;
            electrolysisCoroutine=StartCoroutine(ElectrolysisReactionRoutine(reaction,startScale,condition));return;
        }
        Debug.LogWarning("Không tìm thấy phản ứng điện phân phù hợp.");
    }
    public void StopElectrolysisReaction(){if(electrolysisCoroutine!=null){StopCoroutine(electrolysisCoroutine);electrolysisCoroutine=null;}}
    private IEnumerator ElectrolysisReactionRoutine(ReactionData reaction, float startScale, ReactionCondition actualCondition)
    {
        yield return null;
        Debug.Log("Phản ứng điện phân đang xảy ra!");

        SubstanceData solidProduct = null;
        foreach (var product in reaction.products)
        {
            if (product.substance != null && product.substance.isSolid && !product.substance.isGas)
            {
                solidProduct = product.substance;
                break;
            }
        }
        bool producesSolid = solidProduct != null;
        if (producesSolid)
        {
            SetDepositColor(Pole.Cathode, solidProduct);
        }

        float totalElapsed = 0f, duration = Mathf.Max(.5f, reactionDuration);
        while (true)
        {
            if (solutionVolumes.Count == 0) break;
            float step = Time.deltaTime / duration;
            if (step <= 0f) { yield return null; continue; }
            float limit = GetLimitingReactionScale(reaction);
            if (limit <= 0f || float.IsInfinity(limit)) break;
            float tickScale = Mathf.Min(startScale * step, limit);
            if (tickScale <= 0f) break;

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
            if (exhausted) break;
            yield return null;
        }

        if (producesSolid)
        {
            SetMetalDeposit(Pole.Cathode, 1f);
            SetCrystalGrowth(Pole.Cathode, 1f);
        }
        electrolysisCoroutine = null;
        Debug.Log("Phản ứng điện phân hoàn tất.");
        foreach (var item in solutionVolumes)
            if (item.Key != null && item.Value > 0f && IsProducedElectrolysisProduct(item.Key))
                Debug.Log($"[Electrolysis product] {item.Key.Formula}: {item.Value:0.###}; solid={item.Key.isSolid}; gas={item.Key.isGas}", this);
    }
    private bool ApplyReactionSlice(ReactionData reaction,float scale)
    {
        bool exhausted=false;var keysToRemove=new List<SubstanceData>();
        foreach(var reactant in reaction.reactants)
        {
            SubstanceData sub=reactant.substance;if(sub==null)continue;float consumedMass=scale*Mathf.Max(1,reactant.count)*Mathf.Max(1f,sub.molarMass);
            if(solutionVolumes.TryGetValue(sub,out float currentVolume)){float remaining=currentVolume-consumedMass;if(remaining<=.001f){keysToRemove.Add(sub);exhausted=true;}else solutionVolumes[sub]=remaining;}else exhausted=true;
        }
        foreach(var key in keysToRemove)solutionVolumes.Remove(key);
        foreach(var product in reaction.products)
        {
            if(product.substance==null)continue;float producedMass=scale*Mathf.Max(1,product.count)*Mathf.Max(1f,product.substance.molarMass);
            if(solutionVolumes.ContainsKey(product.substance))solutionVolumes[product.substance]+=producedMass;else solutionVolumes.Add(product.substance,producedMass);
        }
        return exhausted;
    }
    private float GetLimitingReactionScale(ReactionData reaction)
    {
        float minScale=float.MaxValue;
        foreach(var reactant in reaction.reactants){SubstanceData sub=reactant.substance;if(sub==null)continue;if(sub.molarMass<=0f)return 0f;if(!solutionVolumes.TryGetValue(sub,out float volumeMl)||volumeMl<=0f)return 0f;float scale=volumeMl/sub.molarMass/Mathf.Max(1,reactant.count);if(scale<minScale)minScale=scale;}
        return minScale==float.MaxValue?0f:minScale;
    }
    private void RefreshSolutionVisuals()
    {
        float totalLiquidVolume=0f,maxLiquidVolume=-1f;SubstanceData dominantLiquid=null;
        foreach(var kvp in solutionVolumes){SubstanceData sub=kvp.Key;float vol=kvp.Value;if(sub==null||vol<=0f||sub.isGas)continue;totalLiquidVolume+=vol;if(!sub.isSolid&&vol>maxLiquidVolume){maxLiquidVolume=vol;dominantLiquid=sub;}}
        float levelRatio=Mathf.Clamp01(totalLiquidVolume/Mathf.Max(1f,maxCapacityMl));SetLiquidLevels(levelRatio,levelRatio);if(dominantLiquid!=null)SetLiquidColor(dominantLiquid,colorTransitionDuration);
    }
}
