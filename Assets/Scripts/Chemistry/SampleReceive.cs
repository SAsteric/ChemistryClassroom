using UnityEngine;

public class SampleReceive : MonoBehaviour
{
    [SerializeField] public SubstanceData substanceData;
    [SerializeField] public float currentVolumeMl ;

    [Header("Hiển thị Visuals")]
    [SerializeField] private Renderer liquidRenderer; 
    [SerializeField] private Transform liquidTransform;

    [Header("Điểm neo trên TableSide2")]
    [SerializeField] private Transform gasBottleSpot;
    [SerializeField] private Transform sampleDishSpot;
    [SerializeField] private float snapDuration = 0.35f;

    private Coroutine snapRoutine;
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

    private void OnCollisionEnter(Collision collision)
    {
        if (!collision.gameObject.CompareTag("TableSide2"))
            return;

        Transform targetSpot = null;
        if (CompareTag("SampleGasBottle"))
        {
            targetSpot = gasBottleSpot;
        }
        else if (CompareTag("SampleDish"))
        {
            targetSpot = sampleDishSpot;
        }

        if (targetSpot == null)
            return;

        if (transform.parent != null)
        {
            transform.SetParent(null, true);
        }

        transform.SetPositionAndRotation(targetSpot.position, targetSpot.rotation);

        if (TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            if (!rb.isKinematic)
            {
                #if UNITY_6000_0_OR_NEWER
                rb.linearVelocity = Vector3.zero;
                #else
                rb.velocity = Vector3.zero;
                #endif
                rb.angularVelocity = Vector3.zero;
            }
            rb.isKinematic = true;
        }
    }
}
