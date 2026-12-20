using UnityEngine;

public class SampleReceive : MonoBehaviour
{
    [SerializeField] public SubstanceData substanceData;
    [SerializeField] public float currentVolumeMl;
    [Header("Hiển thị Visuals")]
    [SerializeField] private Renderer liquidRenderer;
    [SerializeField] private Transform liquidTransform;
    [Header("Điểm neo trên TableSide2")]
    [SerializeField] private Transform gasBottleSpot;
    [SerializeField] private Transform sampleDishSpot;
    [SerializeField] private float snapDuration = 0.35f;

    public ReactionData ProducedReaction { get; private set; }
    public ReactionCondition ProducedConditions { get; private set; }
    public bool HasSample => substanceData != null && currentVolumeMl > 0f
        && !float.IsInfinity(currentVolumeMl);

    // Same anchors used by OnCollisionEnter when TableSide2 snaps a sample home.
    public bool AtSampleSpot
    {
        get
        {
            Transform spot = CompareTag("SampleGasBottle") ? gasBottleSpot :
                CompareTag("SampleDish") ? sampleDishSpot : null;
            return isActiveAndEnabled && spot != null &&
                (transform.position - spot.position).sqrMagnitude <= 0.05f * 0.05f;
        }
    }
    private void Start()=>ClearSample();
    public bool TryReceiveProducedSample(SubstanceData substance,float amount,ReactionData reaction,ReactionCondition conditions)
    {
        if(substance==null||amount<=0f||float.IsNaN(amount)||float.IsInfinity(amount)||reaction==null||reaction.products==null)return false;
        if(!reaction.products.Exists(p=>p!=null&&p.substance==substance))return false;
        if(currentVolumeMl>0f&&(substanceData!=substance||ProducedReaction!=reaction||ProducedConditions!=conditions))return false;
        substanceData=substance;currentVolumeMl+=amount;ProducedReaction=reaction;ProducedConditions=conditions;UpdateVisuals();return true;
    }
    public void UpdateVisuals()
    {
        bool hasSample=substanceData!=null&&currentVolumeMl>0f;
        if(liquidRenderer==null)return;
        liquidRenderer.enabled=hasSample;if(!hasSample)return;
        Color displayColor=substanceData.isColorless?new Color(.9f,.95f,1f,.3f):substanceData.color;
        if(substanceData.isSolid)displayColor.a=1f;
        Material mat=liquidRenderer.material;
        if(mat.HasProperty("_BaseColor"))mat.SetColor("_BaseColor",displayColor);
        if(mat.HasProperty("_Color"))mat.color=displayColor;
    }
    public void ClearSample(){substanceData=null;currentVolumeMl=0f;ProducedReaction=null;ProducedConditions=ReactionCondition.None;UpdateVisuals();}

    // Restored from current repository. The old scene's assigned snap references remain valid.
    private void OnCollisionEnter(Collision collision)
    {
        if (!collision.gameObject.CompareTag("TableSide2")) return;
        Transform targetSpot = null;
        if (CompareTag("SampleGasBottle")) targetSpot = gasBottleSpot;
        else if (CompareTag("SampleDish")) targetSpot = sampleDishSpot;
        if (targetSpot == null) return;
        if (transform.parent != null) transform.SetParent(null,true);
        transform.SetPositionAndRotation(targetSpot.position,targetSpot.rotation);
        if (TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero; // Unity 6000.6.5f1
                rb.angularVelocity = Vector3.zero;
            }
            rb.isKinematic = true;
        }
    }
}
