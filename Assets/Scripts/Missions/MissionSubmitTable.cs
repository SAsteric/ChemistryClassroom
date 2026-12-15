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

    [Header("Chẩn đoán vùng nộp")]
    [Tooltip("Thêm Rigidbody kinematic vào bàn lúc chạy nếu vùng Trigger chưa có Rigidbody. Bàn không bị di chuyển.")]
    [SerializeField] private bool ensurePhysicsBody = true;
    [Tooltip("Ghi một dòng Console cho mỗi lần nộp hoặc collider bị bỏ qua. Không quét liên tục.")]
    [SerializeField] private bool logTriggerEvents = true;

    private readonly Dictionary<Collider, BeakerController> contacts = new Dictionary<Collider, BeakerController>();
    private readonly List<Collider> invalidContacts = new List<Collider>();
    private string lastResult = "Chưa nộp sản phẩm.";
    private string lastContact = "Chưa có collider đi vào vùng.";
    private string physicsStatus = "Chưa kiểm tra.";
    private int enterCount, submissionCount;
    private bool ready;
    public string LastResult => lastResult;
    public string LastContact => lastContact;
    public string PhysicsStatus => physicsStatus;
    public int EnterCount => enterCount;
    public int SubmissionCount => submissionCount;
    public void SetBoard(MissionBoard value) => board = value;

    private void OnEnable()
    {
        contacts.Clear(); invalidContacts.Clear();
        enterCount = 0; submissionCount = 0;
        lastResult = "Chưa nộp sản phẩm.";
        lastContact = "Chưa có collider đi vào vùng.";
        ready = ConfigurePhysics();
        ResolveBoard();
    }
    private void OnDisable() { contacts.Clear(); invalidContacts.Clear(); ready = false; }

    private bool ConfigurePhysics()
    {
        // Sửa tham chiếu bị mất sau khi thay script, không đổi collider va chạm.
        if (submissionCollider == null || submissionCollider.gameObject != gameObject || !submissionCollider.isTrigger)
        {
            BoxCollider candidate = null;
            int count = 0;
            foreach (var c in GetComponents<BoxCollider>())
                if (c.isTrigger) { candidate = c; count++; }
            if (count == 1) submissionCollider = candidate;
            else return SetupError("Chọn đúng một BoxCollider (Is Trigger) trên cùng GameObject với MissionSubmitTable.");
        }
        if (!submissionCollider.enabled) return SetupError("BoxCollider nộp sản phẩm đang bị tắt.");
        if (submissionCollider.attachedRigidbody == null && submissionCollider.attachedArticulationBody == null && ensurePhysicsBody)
        {
            var body = gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
        }
        physicsStatus = submissionCollider.attachedRigidbody != null || submissionCollider.attachedArticulationBody != null
            ? "Trigger sẵn sàng; có thân vật lý."
            : "Trigger sẵn sàng; cốc phải có Rigidbody.";
        if (logTriggerEvents) Debug.Log("[MissionSubmitTable] " + physicsStatus, this);
        return true;
    }
    private bool SetupError(string message)
    {
        physicsStatus = message;
        Debug.LogWarning("[MissionSubmitTable] " + message, this);
        return false;
    }
    private void ResolveBoard()
    {
        if (board != null) return;
        MissionBoard only = null;
        foreach (var candidate in FindObjectsByType<MissionBoard>(FindObjectsInactive.Exclude))
        {
            if (candidate == null || candidate.gameObject.scene != gameObject.scene || !candidate.isActiveAndEnabled) continue;
            if (only != null) { Debug.LogWarning("[MissionSubmitTable] Có nhiều bảng; hãy gán Board trong Inspector.", this); return; }
            only = candidate;
        }
        board = only;
    }

    private static BeakerController FindBeaker(Collider other)
    {
        // Cốc có thể có collider trên mesh con, hoặc bộ điều khiển trên
        // một nhánh khác của cùng vật phẩm đang được thả.
        BeakerController beaker = other.GetComponentInParent<BeakerController>();
        if (beaker != null) return beaker;
        var pickup = other.GetComponentInParent<PickupItem>();
        if (pickup != null) return pickup.GetComponentInChildren<BeakerController>();
        var body = other.attachedRigidbody;
        if (body != null) return body.GetComponentInChildren<BeakerController>();
        return null;
    }
    private void OnTriggerEnter(Collider other)
    {
        if (!isActiveAndEnabled || !ready || submissionCollider == null || !submissionCollider.enabled || other == null) return;
        // Nếu bàn có nhiều trigger, chỉ nhận các collider thực sự nằm
        // trong vùng được gán. Không quét Physics hay OnTriggerStay.
        if (!submissionCollider.bounds.Intersects(other.bounds)) return;
        enterCount++;
        lastContact = other.name + " (" + LayerMask.LayerToName(other.gameObject.layer) + ")";
        if ((beakerLayers.value & (1 << other.gameObject.layer)) == 0)
        {
            Ignored("Layer không nằm trong Beaker Layers."); return;
        }
        BeakerController beaker = FindBeaker(other);
        if (beaker == null) { Ignored("Không có BeakerController trên vật phẩm."); return; }
        if (!beaker.isActiveAndEnabled) { Ignored("BeakerController đang bị tắt."); return; }

        invalidContacts.Clear();
        foreach (var contact in contacts)
            if (contact.Key == null || !contact.Key.enabled || !contact.Key.gameObject.activeInHierarchy ||
                contact.Value == null || !contact.Value.isActiveAndEnabled || !submissionCollider.bounds.Intersects(contact.Key.bounds))
                invalidContacts.Add(contact.Key);
        foreach (var collider in invalidContacts) contacts.Remove(collider);
        invalidContacts.Clear();
        // Một Enter mới sau khi Unity bỏ lỡ Exit (tắt collider khi cầm lên)
        // vẫn được phép nộp. Các collider khác của cùng cốc được gộp lại.
        contacts.Remove(other);
        bool alreadyInside = contacts.ContainsValue(beaker);
        contacts.Add(other, beaker);
        if (alreadyInside) return;

        ResolveBoard();
        if (board == null || !board.isActiveAndEnabled)
        {
            lastResult = "Chưa liên kết bảng nhiệm vụ đang hoạt động.";
            Debug.LogWarning("[MissionSubmitTable] " + lastResult, this);
            return;
        }
        submissionCount++;
        bool accepted = board.TrySubmit(beaker, out lastResult);
        if (logTriggerEvents) Debug.Log("[MissionSubmitTable] " + beaker.name + ": " + (accepted ? "ĐÚNG — " : "SAI — ") + lastResult, this);
        if (accepted) onAccepted?.Invoke();
        else onRejected?.Invoke();
    }
    private void Ignored(string reason)
    {
        lastContact += " — " + reason;
        if (logTriggerEvents) Debug.Log("[MissionSubmitTable] Bỏ qua: " + lastContact, this);
    }
    private void OnTriggerExit(Collider other)
    {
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
        EditorGUILayout.HelpBox("Thả cốc vào vùng Trigger để nộp. Mỗi lần cốc đi vào chỉ kiểm tra một lần. Không tự dịch chuyển cốc. Cần collider trên cốc và Rigidbody trên một trong hai vật thể; mặc định tự thêm Rigidbody kinematic cho bàn lúc chạy. Chỉ dùng một Trigger nộp trên bàn.", MessageType.Info);
        DrawDefaultInspector();
        if (!Application.isPlaying && GUILayout.Button("Tạo / tự căn chỉnh vùng nộp sản phẩm", GUILayout.Height(30)))
            table.EditorFitCollider();
        if (Application.isPlaying)
            {
            EditorGUILayout.HelpBox(table.PhysicsStatus, MessageType.Info);
            EditorGUILayout.LabelField("Lượt collider đi vào", table.EnterCount.ToString());
            EditorGUILayout.LabelField("Lượt nộp cốc", table.SubmissionCount.ToString());
            EditorGUILayout.HelpBox(table.LastContact, MessageType.Info);
            EditorGUILayout.HelpBox(table.LastResult, MessageType.Info);
            Repaint(); // chỉ làm mới Inspector; không quét vật lý
        }
    }
}
#endif
