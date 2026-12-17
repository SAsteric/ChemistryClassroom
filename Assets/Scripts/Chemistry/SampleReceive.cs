using UnityEngine;

public class SampleReceive : MonoBehaviour
{
    [SerializeField] public SubstanceData substanceData;
    [SerializeField] public float currentVolumeMl ;

    [Header("Hiển thị Visuals")]
    [SerializeField] private Renderer liquidRenderer; 
    [SerializeField] private Transform liquidTransform;
    private void Start()
    {
        ClearSample();
    }
    public void UpdateVisuals()
    {
        if (liquidRenderer != null && substanceData != null)
        {
            Color displayColor = substanceData.isColorless ? new Color(0.9f, 0.95f, 1f, 0.3f)
                                : substanceData.color;

            if (substanceData.isSolid)
            {
                displayColor.a = 1f; // Đảm bảo chất rắn đục hoàn toàn
            }

            Material mat = liquidRenderer.material;
            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", displayColor);
            }
            if (mat.HasProperty("_Color"))
            {
                mat.color = displayColor;
            }
        }
    }
    public void ClearSample()
    {
        substanceData = null;
        currentVolumeMl = 0f;
        UpdateVisuals();
    }
}
