using UnityEngine;

/// <summary>Điều khiển cả pipet và thìa múc chất rắn, mỗi công cụ giữ lượng chất riêng.</summary>
public class PipetController : MonoBehaviour
{
    [Header("Cấu hình Pipet")]
    [SerializeField] private float maxPipetteCapacityMl = 25f;

    [Header("Trạng thái hiện tại (Read Only)")]
    [SerializeField] private SubstanceData heldSubstance;
    [SerializeField] public float heldVolumeMl = 0f;
    [SerializeField] public float defaultSuckAmount = 1f;

    [Header("Visuals")]
    [SerializeField] private Renderer pipetteLiquidRenderer;
    [SerializeField] private Transform pipetteLiquidTransform;
    private SelectBottle selected;
    private Vector3 initialVisualScale;
    private bool visualScaleCaptured;
    private Material fallbackMaterial;
    public SubstanceData HeldSubstance => heldSubstance;
    private AudioManager audio;

    private void Awake()
    {
        selected = FindAnyObjectByType<SelectBottle>();
        CaptureVisualScale();
        audio = FindAnyObjectByType<AudioManager>();
    }
    private void Start() 
    {
        if(audio == null)
            audio = FindAnyObjectByType<AudioManager>();
        UpdateVisuals(); 
    }
    private static bool ValidAmount(float v) => v > 0f && !float.IsNaN(v) && !float.IsInfinity(v);

    // Preserve existing public UnityEvent / script APIs.
    public void SuckFromBottle(BottleController bottle, float amountToSuckMl)
    {
        if (!TrySuckFromBottle(bottle, amountToSuckMl, out _, out string message)) Debug.LogWarning(message, this);
    }
    public bool TrySuckFromBottle(BottleController bottle, float amount, out float extracted, out string message)
    {
        extracted = 0f;
        if (bottle == null || bottle.Substance == null)
        { message = "Chai chưa được chọn hoặc chưa có hóa chất!"; return false; }
        if (!ValidAmount(amount)) { message = "Lượng hút/múc không hợp lệ!"; return false; }
        if (heldSubstance != null && heldSubstance != bottle.Substance && heldVolumeMl > 0f)
        { message = "Công cụ đang chứa hóa chất khác! Hãy xả sạch trước."; return false; }
        if (bottle.CurrentVolume <= 0f) { message = "Chai đã hết hóa chất!"; return false; }
        float desired = Mathf.Min(amount, maxPipetteCapacityMl - heldVolumeMl);
        if (!ValidAmount(desired)) { message = "Công cụ đã đầy!"; return false; }
        extracted = bottle.ExtractLiquid(desired, out SubstanceData substance);
        if (!ValidAmount(extracted) || substance == null)
        { extracted = 0f; message = "Không lấy được hóa chất từ chai!"; return false; }
        heldSubstance = substance;
        heldVolumeMl += extracted;
        UpdateVisuals();
        message = $"Đã hút/múc {extracted:0.##}ml {heldSubstance.DisplayName} bằng {name}.";
        Debug.Log(message, this);
        return true;
    }
    public void DispenseToBeaker(BeakerController beaker, float amountToDispenseMl)
    {
        if (!TryDispenseToBeaker(beaker, amountToDispenseMl, out _, out string message)) Debug.LogWarning(message, this);
        audio.PlayLiqidSound();
    }
    public bool TryDispenseToBeaker(BeakerController beaker, float amount, out float transferred, out string message)
    {
        transferred = 0f;
        if (beaker == null || !beaker.isActiveAndEnabled)
        { message = "Đặt cốc pha chế lên bàn trước!"; return false; }
        if (heldSubstance == null || !ValidAmount(heldVolumeMl))
        { message = "Công cụ trống! HÚT trước."; return false; }
        if (!ValidAmount(amount)) { message = "Lượng bơm không hợp lệ!"; return false; }
        float requested = Mathf.Min(amount, heldVolumeMl);
        // AddSubstance clamps to remaining beaker capacity; subtract only what was accepted.
        // Both the repository beaker and the chapter-update beaker expose Contents.
        beaker.Contents.TryGetValue(heldSubstance, out float before);
        beaker.AddSubstance(heldSubstance, requested);
        beaker.Contents.TryGetValue(heldSubstance, out float after);
        transferred = Mathf.Clamp(after - before, 0f, requested);
        if (transferred <= 0f) { message = "Cốc không nhận thêm hóa chất!"; return false; }
        heldVolumeMl = Mathf.Max(0f, heldVolumeMl - transferred);
        if (heldVolumeMl <= 0.00001f) { heldVolumeMl = 0f; heldSubstance = null; }
        UpdateVisuals();
        message = $"Đã bơm {transferred:0.##}ml vào cốc bằng {name}.";
        Debug.Log(message, this);
        return true;
    }
    public void ClearPipette()
    {
        heldSubstance = null;
        heldVolumeMl = 0f;
        UpdateVisuals();
        if (selected == null) selected = FindAnyObjectByType<SelectBottle>();
        if (selected != null) selected.ResetToolPosition(this);
    }
    private void CaptureVisualScale()
    {
        if (visualScaleCaptured || pipetteLiquidTransform == null) return;
        initialVisualScale = pipetteLiquidTransform.localScale;
        visualScaleCaptured = true;
    }
    private void UpdateVisuals()
    {
        float fill = Mathf.Clamp01(heldVolumeMl / Mathf.Max(0.001f, maxPipetteCapacityMl));
        bool visible = heldSubstance != null && fill > 0f;
        CaptureVisualScale();
        if (pipetteLiquidTransform != null)
        {
            // Never disable the tool root itself if a scene reference is incorrect.
            if (pipetteLiquidTransform != transform) pipetteLiquidTransform.gameObject.SetActive(visible);
            VesselLiquidLevel level = pipetteLiquidTransform.GetComponent<VesselLiquidLevel>();
            if (level != null)
            {
                if (visualScaleCaptured) pipetteLiquidTransform.localScale = initialVisualScale;
                level.HeightPercent = fill * 100f;
            }
            else if (pipetteLiquidTransform != transform && visualScaleCaptured)
            {
                Vector3 scale = initialVisualScale;
                scale.y *= fill;
                pipetteLiquidTransform.localScale = scale;
            }
        }
        if (pipetteLiquidRenderer == null || !visible) return;
        Color c = heldSubstance.isColorless ? new Color(0.9f, 0.95f, 1f, 0.3f) : heldSubstance.color;
        if (heldSubstance.isSolid) c.a = 1f;
        // The current Map scene has an empty material array on the spoon contents.
        // Recover without affecting the original model/material when one is assigned.
        if (pipetteLiquidRenderer.sharedMaterial == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader != null)
            {
                if (fallbackMaterial == null) fallbackMaterial = new Material(shader) { name = "Runtime tool contents" };
                pipetteLiquidRenderer.sharedMaterial = fallbackMaterial;
            }
        }
        if (pipetteLiquidRenderer.sharedMaterial == null) return;
        LiquidTint tint = pipetteLiquidRenderer.GetComponent<LiquidTint>();
        if (tint != null) { tint.LiquidColor = c; return; }
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        pipetteLiquidRenderer.GetPropertyBlock(block);
        Material material = pipetteLiquidRenderer.sharedMaterial;
        if (material.HasProperty("_BaseColor")) block.SetColor("_BaseColor", c);
        if (material.HasProperty("_Color")) block.SetColor("_Color", c);
        pipetteLiquidRenderer.SetPropertyBlock(block);
    }
    private void OnDestroy()
    {
        if (fallbackMaterial != null) Destroy(fallbackMaterial);
    }
}
