using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

// V3: Nộp sản phẩm khi cốc thực sự đi vào vùng Trigger.
// Không Update, FixedUpdate, OnTriggerStay, raycast hoặc dịch chuyển cốc.
[DisallowMultipleComponent]
public sealed class MissionSubmitTable : MonoBehaviour
{
    [SerializeField] private MissionBoard board;
    [Tooltip("BoxCollider dạng Trigger trên chính bàn. Giữ riêng collider va chạm của bàn.")]
    [SerializeField] private BoxCollider submissionCollider;
    [SerializeField] private LayerMask beakerLayers = ~0;
    [Header("Sự kiện tùy chọn")]
    [SerializeField] private UnityEvent onAccepted, onRejected;

    // Mỗi cốc có thể có nhiều collider vật lý. Chỉ lần chạm đầu tiên
    // của cốc được nộp; lần chạm cuối cùng rời vùng sẽ cho phép nộp lại.
    private readonly Dictionary<Collider, BeakerController> contacts = new Dictionary<Collider, BeakerController>();
    private readonly List<Collider> invalidContacts = new List<Collider>();
    private string lastResult;
    public string LastResult => lastResult;
    public void SetBoard(MissionBoard value) => board = value;

    private void OnEnable() => contacts.Clear();
    private void OnDisable() => contacts.Clear();

    private void OnTriggerEnter(Collider other)
    {
        if (!isActiveAndEnabled || submissionCollider == null ||
            submissionCollider.gameObject != gameObject ||
            !submissionCollider.enabled || !submissionCollider.isTrigger ||
            other == null || other.isTrigger) return;
        if ((beakerLayers.value & (1 << other.gameObject.layer)) == 0) return;

        BeakerController beaker = other.GetComponentInParent<BeakerController>();
        if (beaker == null || !beaker.isActiveAndEnabled) return;

        // Không quét Physics. Chỉ dọn tham chiếu cũ khi có sự kiện mới.
        // Unity có thể không gửi Exit khi collider bị hủy hoặc vô hiệu hóa.
        invalidContacts.Clear();
        foreach (var contact in contacts)
            if (contact.Key == null || !contact.Key.enabled ||
                !contact.Key.gameObject.activeInHierarchy || contact.Value == null ||
                !contact.Value.isActiveAndEnabled)
                invalidContacts.Add(contact.Key);
        foreach (var collider in invalidContacts) contacts.Remove(collider);
        invalidContacts.Clear();

        // Một Enter mới của cùng collider cũng cho phép thử lại nếu Unity
        // đã bỏ lỡ Exit trước đó (ví dụ khi cầm cốc lên và tắt collider).
        contacts.Remove(other);
        bool alreadyInside = contacts.ContainsValue(beaker);
        contacts.Add(other, beaker);
        if (alreadyInside) return;

        if (board == null)
        {
            lastResult = "Hãy chọn bảng nhiệm vụ.";
            Debug.LogWarning("[MissionSubmitTable] " + lastResult, this);
            return;
        }

        bool accepted = board.TrySubmit(beaker, out lastResult);
        if (accepted) onAccepted?.Invoke();
        else onRejected?.Invoke();
    }

    private void OnTriggerExit(Collider other)
    {
        // Không kiểm tra hóa chất khi cốc rời vùng.
        if (other != null) contacts.Remove(other);
    }

    private void OnDrawGizmosSelected()
    {
        if (submissionCollider == null) return;
        Gizmos.color = new Color(.2f, 1f, .45f, .8f);
        Gizmos.matrix = submissionCollider.transform.localToWorldMatrix;
        Gizmos.DrawWireCube(submissionCollider.center, submissionCollider.size);
        Gizmos.matrix = Matrix4x4.identity;
    }
#if UNITY_EDITOR
    public void EditorFitCollider()
    {
        if(Application.isPlaying||EditorUtility.IsPersistent(this))return;
        Undo.RecordObject(this,"Căn chỉnh vùng nộp sản phẩm");
        if(submissionCollider==null||submissionCollider.gameObject!=gameObject||!submissionCollider.isTrigger)
        {
            // Existing solid collision is never converted to a trigger.
            submissionCollider=Undo.AddComponent<BoxCollider>(gameObject);
            submissionCollider.isTrigger=true;
        }
        Undo.RecordObject(submissionCollider,"Căn chỉnh vùng nộp sản phẩm");
        Bounds b=new Bounds();bool found=false;
        foreach(var r in GetComponentsInChildren<Renderer>(true))
        {
            if(r is ParticleSystemRenderer||r.GetComponentInParent<BeakerController>()!=null)continue;
            Bounds rb=r.localBounds;
            for(int i=0;i<8;i++)
            {
                Vector3 c=rb.center+Vector3.Scale(rb.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                Vector3 p=transform.InverseTransformPoint(r.transform.TransformPoint(c));
                if(!found){b=new Bounds(p,Vector3.zero);found=true;}else b.Encapsulate(p);
            }
        }
        if(!found)b=new Bounds(Vector3.zero,new Vector3(1,1,1));
        float sy=Mathf.Max(.0001f,transform.TransformVector(Vector3.up).magnitude);
        float localHeight=.4f/sy;
        submissionCollider.center=new Vector3(b.center.x,b.max.y+localHeight*.5f,b.center.z);
        submissionCollider.size=new Vector3(Mathf.Max(.01f,b.size.x*.65f),localHeight,Mathf.Max(.01f,b.size.z*.65f));
        EditorUtility.SetDirty(this);EditorUtility.SetDirty(submissionCollider);
        PrefabUtility.RecordPrefabInstancePropertyModifications(this);PrefabUtility.RecordPrefabInstancePropertyModifications(submissionCollider);
        EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }
#endif
}
#if UNITY_EDITOR
[CustomEditor(typeof(MissionSubmitTable))]
public sealed class MissionSubmitTableInspector : Editor
{
    public override void OnInspectorGUI()
    {
        var table = (MissionSubmitTable)target;
        EditorGUILayout.HelpBox("Thả cốc vào vùng Trigger để nộp. Mỗi lần cốc đi vào chỉ kiểm tra một lần. Không tự dịch chuyển cốc. Cần collider vật lý và Rigidbody trên cốc; chỉ dùng một Trigger nộp trên bàn.", MessageType.Info);
        DrawDefaultInspector();
        if (!Application.isPlaying && GUILayout.Button("Tạo / tự căn chỉnh vùng nộp sản phẩm", GUILayout.Height(30)))
            table.EditorFitCollider();
        if (Application.isPlaying)
            EditorGUILayout.HelpBox(table.LastResult ?? "Chưa nộp sản phẩm.", MessageType.Info);
    }
}
#endif
