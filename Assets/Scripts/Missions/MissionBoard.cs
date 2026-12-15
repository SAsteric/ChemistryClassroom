using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

[DisallowMultipleComponent]
public sealed class MissionBoard : MonoBehaviour
{
    [Serializable] public sealed class Objective
    {
        public ReactionData reaction;
        [Tooltip("Ẩn các chất phản ứng sau chất đầu tiên (Dễ), hoặc ẩn tất cả (Trung bình).")]
        public bool hideFirstReactant;
        public bool hideOtherReactants = true;
        public bool hidePreparation;
    }
    [Serializable] public sealed class Mission
    {
        public string id;
        public string difficulty = "Easy";
        public List<Objective> objectives = new List<Objective>();
    }
    public enum BoardFace { NegativeZ, PositiveZ, NegativeX, PositiveX, PositiveY, NegativeY }
    [Header("Nhiệm vụ — dữ liệu phản ứng có sẵn")]
    [SerializeField] private ReactionDatabase database;
    [SerializeField] private List<Mission> reactionMissions = new List<Mission>();
    [SerializeField] private string saveSlot = "classroom";
    [Header("Kích thước bảng")]
    [SerializeField] private BoardFace face = BoardFace.NegativeZ;
    [SerializeField, Range(.1f, 1)] private float widthFit = .95f, heightFit = .92f;
    [SerializeField] private Vector2 fallbackSize = new Vector2(2, 1);
    [SerializeField] private Vector2 faceOffset;
    [SerializeField] private float surfaceOffset = .005f;
    [SerializeField] private TMP_FontAsset fontOverride;
    [SerializeField] private Color panelColor = new Color(.065f,.18f,.13f,.92f);
    [SerializeField] private Color inkColor = new Color(.96f,.96f,.88f);
    [Header("Điều khiển")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private LayerMask obstructionLayers = ~0;
    [SerializeField] private float interactionDistance = 5f;
    [SerializeField] private bool lockedCursorInteraction = true;
    [SerializeField] private bool wrapAround = true;
    [SerializeField, Min(0)] private float slideDuration = .28f;
    [SerializeField] private bool visibleResetScrew = true;
    [SerializeField] private bool enableHiddenReset = true;
    [Header("Liên kết bàn nộp sản phẩm (tùy chọn)")]
    [SerializeField] private MissionSubmitTable submissionTable;
    [Tooltip("Mặc định chỉ kiểm tra công thức sản phẩm. Bật để yêu cầu cả điều kiện phản ứng thực tế.")]
    [SerializeField] private bool requireReactionConditions = false;
    [SerializeField, HideInInspector] private Canvas generatedCanvas;
    [SerializeField, HideInInspector] private GraphicRaycaster generatedRaycaster;
    [SerializeField, HideInInspector] private RectTransform slideContent;
    [SerializeField, HideInInspector] private TextMeshProUGUI boardText;
    [SerializeField, HideInInspector] private Button leftButton, rightButton, hiddenResetButton;
    private int current, resetClicks;
    private float resetDeadline;
    private Coroutine slide;
    private string feedback = "";
    private enum SubmissionState { Waiting, Accepted, Rejected }
    private SubmissionState submissionState;
    public string SubmissionFeedback => string.IsNullOrEmpty(feedback) ? "Đang chờ nộp sản phẩm." : feedback;
    public int CurrentProgress => Progress(Active);
    public int CurrentObjectiveCount => Active?.objectives?.Count ?? 0;
    public bool CurrentMissionComplete => CurrentObjectiveCount > 0 && CurrentProgress >= CurrentObjectiveCount;
    private bool loaded;
    public int CurrentMissionIndex => current;
    public int MissionCount => reactionMissions == null ? 0 : reactionMissions.Count;
    private string Prefix => "ChemistryClassroom.MissionV3." + saveSlot + ".";
    // Không tin tiến độ cũ: phiên bản trước có nút bỏ qua kiểm tra.
    // Giữ nguyên dữ liệu cũ để có thể khôi phục bằng phiên bản cũ.
    private string ProgressKey(Mission m) => Prefix + "verifiedProgress.v1." + m.id;
    private Mission Active => current >= 0 && current < MissionCount ? reactionMissions[current] : null;
    private int Progress(Mission m) => m == null || m.objectives == null ? 0 : Mathf.Clamp(PlayerPrefs.GetInt(ProgressKey(m), 0), 0, m.objectives.Count);
    private Objective CurrentObjective => Active != null && Active.objectives != null && Progress(Active) < Active.objectives.Count ? Active.objectives[Progress(Active)] : null;
    private void Awake()
    {
        if (MissionCount == 0) AppendDatabaseMissions();
        EnsureIds();
        string saved = PlayerPrefs.GetString(Prefix + "selected", "");
        current = Mathf.Max(0, reactionMissions.FindIndex(m => m.id == saved));
        loaded = true;
        if (submissionTable != null) submissionTable.SetBoard(this);
        Refresh();
    }
    private void OnEnable()
    {
        if (leftButton != null) leftButton.onClick.AddListener(PreviousMission);
        if (rightButton != null) rightButton.onClick.AddListener(NextMission);
        if (hiddenResetButton != null) hiddenResetButton.onClick.AddListener(HiddenResetClick);
        if (loaded) Refresh();
    }
    private void OnDisable()
    {
        if (leftButton != null) leftButton.onClick.RemoveListener(PreviousMission);
        if (rightButton != null) rightButton.onClick.RemoveListener(NextMission);
        if (hiddenResetButton != null) hiddenResetButton.onClick.RemoveListener(HiddenResetClick);
        if (slide != null) StopCoroutine(slide);
        slide = null;
        if (slideContent != null) slideContent.anchoredPosition = Vector2.zero;
        if (generatedRaycaster != null) generatedRaycaster.enabled = true;
    }
    private void Update()
    {
        if (generatedCanvas == null) return;
        Camera cam = playerCamera != null ? playerCamera : Camera.main;
        generatedCanvas.worldCamera = cam;
        bool locked = Cursor.lockState == CursorLockMode.Locked;
        if (generatedRaycaster != null) generatedRaycaster.enabled = !locked;
        if (!locked || !lockedCursorInteraction || cam == null || !PressedThisFrame()) return;
        Ray ray = cam.ViewportPointToRay(new Vector3(.5f,.5f,0));
        RectTransform rect = (RectTransform)generatedCanvas.transform;
        Plane plane = new Plane(rect.forward, rect.position);
        if (Vector3.Dot(ray.direction, rect.forward) <= 0 || !plane.Raycast(ray,out float distance) || distance > interactionDistance) return;
        if (Physics.Raycast(ray, Mathf.Max(0,distance-.01f),obstructionLayers,QueryTriggerInteraction.Ignore)) return;
        Vector2 pos = cam.WorldToScreenPoint(ray.GetPoint(distance));
        if (ClickAt(leftButton,pos,cam) || ClickAt(rightButton,pos,cam)) return;
        ClickAt(hiddenResetButton,pos,cam);
    }
    private static bool ClickAt(Button b, Vector2 p, Camera cam)
    {
        if (b == null || !b.isActiveAndEnabled || !b.IsInteractable() || !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)b.transform,p,cam)) return false;
        b.onClick.Invoke(); return true;
    }
    private static bool PressedThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        return UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetMouseButtonDown(0);
#else
        return false;
#endif
    }
    public void PreviousMission() => Navigate(-1);
    public void NextMission() => Navigate(1);
    private void Navigate(int direction)
    {
        if (MissionCount < 2 || slide != null) return;
        int target = current + direction;
        target = wrapAround ? (target + MissionCount) % MissionCount : Mathf.Clamp(target,0,MissionCount-1);
        if (target == current) return;
        if (slideContent == null || slideDuration <= 0) { Select(target); return; }
        slide = StartCoroutine(Slide(target,direction));
    }
    private void Select(int target)
    {
        current = target; feedback = ""; submissionState = SubmissionState.Waiting;
        PlayerPrefs.SetString(Prefix + "selected", Active.id); PlayerPrefs.Save(); Refresh();
    }
    private IEnumerator Slide(int target,int direction)
    {
        float w = Mathf.Max(1,slideContent.rect.width), half = Mathf.Max(.01f,slideDuration*.5f);
        for (float t=0;t<half;t+=Time.unscaledDeltaTime) { slideContent.anchoredPosition = Vector2.right * (-direction*w*Mathf.SmoothStep(0,1,t/half)); yield return null; }
        Select(target);
        for (float t=0;t<half;t+=Time.unscaledDeltaTime) { slideContent.anchoredPosition = Vector2.right * (direction*w*(1-Mathf.SmoothStep(0,1,t/half))); yield return null; }
        slideContent.anchoredPosition = Vector2.zero; slide = null;
    }
    public void HiddenResetClick()
    {
        if (!enableHiddenReset) return;
        if (Time.unscaledTime > resetDeadline || resetClicks == 0) { resetClicks = 0; resetDeadline = Time.unscaledTime+3; }
        if (++resetClicks >= 5) ResetSavedProgress();
    }
    public void ResetSavedProgress()
    {
        if (slide != null) StopCoroutine(slide); slide = null;
        if (slideContent != null) slideContent.anchoredPosition = Vector2.zero;
        foreach (var m in reactionMissions) if (m != null) PlayerPrefs.DeleteKey(ProgressKey(m));
        PlayerPrefs.DeleteKey(Prefix+"selected"); PlayerPrefs.Save();
        current=0; resetClicks=0; submissionState=SubmissionState.Waiting; feedback="Đã đặt lại tiến độ"; Refresh();
    }
    // Kiểm tra chính cốc được nộp. Không dùng tên HUD hay phương trình dự đoán.
    public bool TrySubmit(BeakerController beaker, out string reason)
    {
        if (slide != null) return Reject("Chờ bảng chuyển xong rồi nộp lại.", out reason);
        bool alreadyComplete = CurrentMissionComplete;
        // Nếu nhiệm vụ đã hoàn thành, vẫn đánh giá mẫu mới theo mục tiêu cuối,
        // nhưng không tăng tiến độ. Mẫu sai phải có phản hồi đỏ.
        Objective o = alreadyComplete ? Active.objectives[Active.objectives.Count - 1] : CurrentObjective;
        if (o == null || o.reaction == null) return Reject("Nhiệm vụ chưa được thiết lập.", out reason);
        if (beaker == null || !beaker.isActiveAndEnabled) return Reject("Không tìm thấy cốc thí nghiệm đang hoạt động.", out reason);
        var reaction = o.reaction;
        if (reaction.products == null || reaction.products.Count == 0 ||
            reaction.products.Any(p => p == null || p.substance == null || string.IsNullOrWhiteSpace(p.substance.Formula)))
            return Reject("Chưa thiết lập sản phẩm cần nộp.", out reason);
        var actual = beaker.Contents.Where(kv => kv.Key != null && ValidAmount(kv.Value)).ToArray();
        if (actual.Length == 0) return Reject("Cốc trống. Chưa có sản phẩm.", out reason);
        if (beaker.IsReactionRunning) return Reject("Phản ứng đang diễn ra. Hãy nộp lại khi phản ứng dừng.", out reason);
        var missing = new List<string>();
        foreach (var p in reaction.products)
            if (!actual.Any(kv => SameProduct(kv.Key, p.substance))) missing.Add(p.substance.Formula);
        string actualLabel = string.Join(", ", actual.Select(kv => kv.Key.Formula + " (" + kv.Value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) + " ml)"));
        if (missing.Count > 0)
            return Reject("Thiếu: " + string.Join(", ", missing.Distinct()) + ". Trong cốc: " + actualLabel, out reason);
        if (requireReactionConditions)
        {
            var produced = beaker.LastProducedReaction;
            if (produced == null || produced.products == null ||
                reaction.products.Any(p => !produced.products.Any(q => q != null && SameProduct(q.substance, p.substance))))
                return Reject("Chưa có bằng chứng đã tạo sản phẩm bằng phản ứng.", out reason);
            if ((beaker.LastProducedConditions & reaction.conditions) != reaction.conditions)
                return Reject("Chưa đáp ứng điều kiện phản ứng.", out reason);
        }
        if (alreadyComplete)
        {
            reason = "Mẫu đúng. Nhiệm vụ đã hoàn thành trước đó.";
            feedback = reason; submissionState = SubmissionState.Accepted; Refresh();
            return true; // mẫu đúng nhưng không tăng tiến độ đã hoàn thành
        }
        Debug.Log("[MissionBoard] Sản phẩm đã xác minh: " + actualLabel + " — " + reaction.name, this);
        beaker.ForgetReactionEvidence();
        Advance(); reason = feedback; return true;
    }
    private static bool ValidAmount(float value)
    {
        return value > 0f && !float.IsNaN(value) && !float.IsInfinity(value);
    }
    private static bool SameProduct(SubstanceData a, SubstanceData b)
    {
        return a != null && b != null && (a == b || (!string.IsNullOrWhiteSpace(a.Formula) &&
            !string.IsNullOrWhiteSpace(b.Formula) && string.Equals(a.Formula.Trim(), b.Formula.Trim(), StringComparison.Ordinal)));
    }
    private bool Reject(string message, out string reason)
    {
        reason = message; feedback = message; submissionState = SubmissionState.Rejected; Refresh(); return false;
    }
    private void Advance()
    {
        var m = Active;
        if (m == null || m.objectives == null || Progress(m) >= m.objectives.Count) return;
        int count = Progress(m) + 1;
        PlayerPrefs.SetInt(ProgressKey(m),count); PlayerPrefs.Save();
        submissionState = SubmissionState.Accepted;
        feedback = count == m.objectives.Count ? "Đã hoàn thành nhiệm vụ!" : "Đã chấp nhận! Hãy chuẩn bị sản phẩm tiếp theo.";
        Refresh();
    }
    private void Refresh()
    {
        if (boardText == null)
        {
            Transform existing = transform.Find("Mission Board UI/Mission Viewport/Slide Content/Mission Text");
            if (existing != null) boardText = existing.GetComponent<TextMeshProUGUI>();
        }
        if (boardText == null && generatedCanvas != null)
            boardText = generatedCanvas.GetComponentsInChildren<TextMeshProUGUI>(true).FirstOrDefault(t => t.name == "Mission Text");
        if (boardText == null) { if (Application.isPlaying) Debug.LogWarning("[MissionBoard] Không tìm thấy Mission Text. Hãy tạo lại bảng nhiệm vụ.", this); return; }
        boardText.richText = true;
        boardText.text = FormatMission(current, Application.isPlaying);
    }
    private string FormatMission(int index, bool runtime)
    {
        if (index < 0 || index >= MissionCount || reactionMissions[index] == null) return "CHƯA CÓ NHIỆM VỤ\nTải nhiệm vụ từ cơ sở dữ liệu phản ứng";
        var m = reactionMissions[index]; int total = m.objectives == null ? 0 : m.objectives.Count; int count = runtime ? Progress(m) : 0;
        bool complete = total > 0 && count >= total;
        string status = complete ? "<color=#9BE8B4><b>HOÀN THÀNH</b></color>" : "<color=#F0D48A><b>CHƯA HOÀN THÀNH</b></color>";
        string header = $"<b>NHIỆM VỤ {index+1:00} / {MissionCount:00}</b>   {status}\nĐộ khó: {VietnameseDifficulty(m.difficulty)}   |   Đã nộp: {count}/{total}\n";
        string result = "<color=#E0E0D4>Thả cốc vào vùng nộp sản phẩm.</color>";
        if (runtime && !string.IsNullOrEmpty(feedback))
        {
            string color = submissionState == SubmissionState.Rejected ? "#FFAAA0" : complete || submissionState == SubmissionState.Accepted ? "#9BE8B4" : "#F0D48A";
            string prefix = submissionState == SubmissionState.Accepted ? "ĐÚNG: " : submissionState == SubmissionState.Rejected ? "SAI: " : "";
            result = "<color=" + color + "><b>" + prefix + feedback + "</b></color>";
        }
        else if (complete) result = "<color=#9BE8B4>Đã nộp đủ sản phẩm.</color>";
        if (total == 0) return header + "Chưa thiết lập mục tiêu\n" + result;
        var o = m.objectives[Mathf.Min(count,total-1)];
        if (o == null || o.reaction == null) return header + "Hãy chọn dữ liệu phản ứng\n" + result;
        string left = Side(o.reaction.reactants, i => !complete && (i == 0 ? o.hideFirstReactant : o.hideOtherReactants));
        string right = Side(o.reaction.products, i => false);
        string preparation = o.reaction.reactants != null && o.reaction.reactants.Count > 1 ? "Trộn chất" : "Chuẩn bị";
        var conditions = new List<string> { o.hidePreparation && !complete ? "_____" : preparation };
        if ((o.reaction.conditions & ReactionCondition.Heat) != 0) conditions.Add("Đun nóng");
        if ((o.reaction.conditions & ReactionCondition.Electricity) != 0) conditions.Add("Điện phân");
        if ((o.reaction.conditions & ReactionCondition.Stir) != 0) conditions.Add("Khuấy");
        if (o.reaction.conditions == ReactionCondition.None) conditions.Add("Kích hoạt điều kiện (ví dụ: khuấy)");
        return header + $"\n<b>{left} = {right}</b>\n{string.Join(" + ",conditions)}\n" + (complete ? "" : $"Sản phẩm {count+1}/{total}\n") + result;
    }
    private static string VietnameseDifficulty(string difficulty)
    {
        switch ((difficulty ?? "").Trim().ToLowerInvariant())
        {
            case "easy": return "Dễ";
            case "medium": return "Trung bình";
            case "hard": return "Khó";
            case "expert": return "Nâng cao";
            default: return difficulty ?? "";
        }
    }
    private static string Side(List<SubstanceData.Amount> list,Func<int,bool> hide)
    {
        if (list==null) return "?";
        return string.Join(" + ",list.Where(x=>x!=null&&x.substance!=null).Select((x,i)=>hide(i)?"_____":(x.count>1?x.count.ToString():"")+x.substance.Formula));
    }
    private void EnsureIds()
    {
        if (reactionMissions==null) reactionMissions=new List<Mission>();
        var seen=new HashSet<string>();
        for(int i=0;i<reactionMissions.Count;i++) { if(reactionMissions[i]==null) reactionMissions[i]=new Mission(); var m=reactionMissions[i]; if(string.IsNullOrWhiteSpace(m.id)||!seen.Add(m.id)){m.id=Guid.NewGuid().ToString("N");seen.Add(m.id);} }
    }
    public void AppendDatabaseMissions()
    {
        if (database==null) database=ReactionDatabase.Load();
        if (database==null || database.reactions==null) return;
        if (reactionMissions==null) reactionMissions=new List<Mission>();
        var all=database.reactions.Where(r=>r!=null&&r.reactants!=null&&r.reactants.Count>0&&r.products!=null&&r.products.Count>0&&r.reactants.All(a=>a!=null&&a.substance!=null)&&r.products.All(a=>a!=null&&a.substance!=null)).OrderBy(r=>r.name,StringComparer.Ordinal).ToList();
        ReactionData Find(string prefix)=>all.Find(r=>r.name.StartsWith(prefix,StringComparison.Ordinal));
        var chosen=new List<ReactionData>();
        var first=Find("010"); if(first!=null) chosen.Add(first);
        var second=all.Find(r=>(r.conditions&ReactionCondition.Electricity)!=0&&r.reactants.Count>=2)??Find("020")??all.Find(r=>(r.conditions&ReactionCondition.Electricity)!=0);
        if(second!=null&&!chosen.Contains(second)) chosen.Add(second);
        // Mix database reaction categories instead of generating twelve heating puzzles.
        foreach(var r in all.Where(r=>r.conditions==ReactionCondition.None&&r.reactants.Count>=2).Take(3)) if(!chosen.Contains(r)) chosen.Add(r);
        foreach(var r in all.Where(r=>(r.conditions&ReactionCondition.Stir)!=0).Take(2)) if(!chosen.Contains(r)) chosen.Add(r);
        foreach(var r in all.Where(r=>(r.conditions&ReactionCondition.Electricity)!=0).Take(2)) if(!chosen.Contains(r)) chosen.Add(r);
        foreach(var id in new[]{"005","016","062","006","007","008","009","011","018","019","069","070"}) {var r=Find(id);if(r!=null&&!chosen.Contains(r))chosen.Add(r);}
        foreach(var r in all) if(chosen.Count<12&&!chosen.Contains(r))chosen.Add(r);
        var singles=chosen.Take(12).ToList();
        for(int i=0;i<singles.Count;i++) AddPreset("db_"+singles[i].name,i==1||i>=5?"Medium":"Easy",new[]{singles[i]},i==1||i>=5);
        for(int i=0;i+1<singles.Count&&i<6;i+=2) AddPreset("multi_"+singles[i].name,"Hard",new[]{singles[i],singles[i+1]},true);
        if(singles.Count>=9) AddPreset("triple_"+singles[6].name,"Expert",singles.Skip(6).Take(3),true);
        EnsureIds();
    }
    private void AddPreset(string id,string difficulty,IEnumerable<ReactionData> reactions,bool hidden)
    {
        if(reactionMissions.Any(m=>m!=null&&m.id==id))return;
        var m=new Mission{id=id,difficulty=difficulty};
        foreach(var r in reactions) m.objectives.Add(new Objective{reaction=r,hideFirstReactant=hidden,hideOtherReactants=true,hidePreparation=hidden});
        reactionMissions.Add(m);
    }
#if UNITY_EDITOR
    public bool HasGeneratedBoard => generatedCanvas != null;
    public void EditorPreview(int index) { if (!Application.isPlaying && boardText!=null) { Undo.RecordObject(boardText,"Xem trước nhiệm vụ");boardText.text=FormatMission(index,false);EditorUtility.SetDirty(boardText); } }
    public void EditorAppend() { Undo.RecordObject(this,"Nhập nhiệm vụ phản ứng");AppendDatabaseMissions();EditorUtility.SetDirty(this); }
    public void EditorLinkTable() { if(submissionTable==null)return; Undo.RecordObject(submissionTable,"Liên kết bảng nhiệm vụ");submissionTable.SetBoard(this);EditorUtility.SetDirty(submissionTable); }
    // Giữ tên cũ cho UnityEvent đã serialize, nhưng tuyệt đối không bỏ qua kiểm tra.
    public void EditorTestComplete() { Debug.LogWarning("[MissionBoard] Đã tắt chức năng bỏ qua kiểm tra.", this); }
    public void EditorBuildBoard()
    {
        if (Application.isPlaying || EditorUtility.IsPersistent(this)) return;
        TMP_FontAsset font = fontOverride != null ? fontOverride :
            (TMP_Settings.instance != null ? TMP_Settings.defaultFontAsset : null);
        if (font == null)
        {
            EditorUtility.DisplayDialog("Thiếu phông chữ TextMeshPro", "Nhập TMP Essential Resources (Window > TextMeshPro), hoặc chọn Font Override hỗ trợ tiếng Việt rồi tạo lại bảng.", "OK");
            return;
        }
        if (MissionCount == 0) AppendDatabaseMissions();
        EnsureIds();
        // Build into the selected object's local coordinate system, not global axes.
        Vector3 normal, up;
        switch (face)
        {
            case BoardFace.PositiveZ: normal = Vector3.forward; up = Vector3.up; break;
            case BoardFace.NegativeX: normal = Vector3.left; up = Vector3.up; break;
            case BoardFace.PositiveX: normal = Vector3.right; up = Vector3.up; break;
            case BoardFace.PositiveY: normal = Vector3.up; up = Vector3.forward; break;
            case BoardFace.NegativeY: normal = Vector3.down; up = Vector3.forward; break;
            default: normal = Vector3.back; up = Vector3.up; break;
        }
        Quaternion rotation = Quaternion.LookRotation(-normal, up);
        Vector3 right = rotation * Vector3.right;
        Vector3 vertical = rotation * Vector3.up;
        Vector3 min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 max = -min;
        bool found = false;
        foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null || (generatedCanvas != null && filter.transform.IsChildOf(generatedCanvas.transform))) continue;
            Bounds b = filter.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 local = transform.InverseTransformPoint(filter.transform.TransformPoint(corner));
                Vector3 projected = new Vector3(Vector3.Dot(local, right), Vector3.Dot(local, vertical), Vector3.Dot(local, normal));
                min = Vector3.Min(min, projected); max = Vector3.Max(max, projected); found = true;
            }
        }
        foreach (SpriteRenderer sprite in GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (sprite.sprite == null || (generatedCanvas != null && sprite.transform.IsChildOf(generatedCanvas.transform))) continue;
            Bounds b = sprite.localBounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 local = transform.InverseTransformPoint(sprite.transform.TransformPoint(corner));
                Vector3 projected = new Vector3(Vector3.Dot(local, right), Vector3.Dot(local, vertical), Vector3.Dot(local, normal));
                min = Vector3.Min(min, projected); max = Vector3.Max(max, projected); found = true;
            }
        }
        if (!found)
        {
            min = new Vector3(-fallbackSize.x / 2, -fallbackSize.y / 2, 0);
            max = new Vector3(fallbackSize.x / 2, fallbackSize.y / 2, 0);
        }
        float sx = transform.TransformVector(right).magnitude;
        float sy = transform.TransformVector(vertical).magnitude;
        float sz = transform.TransformVector(normal).magnitude;
        if (Mathf.Min(sx, sy, sz) < 0.000001f) { Debug.LogError("Bảng có trục tỷ lệ bằng 0.", this); return; }
        float width = Mathf.Max(0.01f, (max.x - min.x) * widthFit * sx);
        float height = Mathf.Max(0.01f, (max.y - min.y) * heightFit * sy);
        Vector3 pos = right * ((min.x + max.x) / 2 + faceOffset.x) + vertical * ((min.y + max.y) / 2 + faceOffset.y) + normal * (max.z + surfaceOffset / sz);
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Tạo bảng nhiệm vụ");
        Undo.RecordObject(this, "Tạo bảng nhiệm vụ");
        if (generatedCanvas != null) Undo.DestroyObjectImmediate(generatedCanvas.gameObject);
        else { Transform old = transform.Find("Mission Board UI"); if (old != null && old.GetComponent<Canvas>() != null) Undo.DestroyObjectImmediate(old.gameObject); }
        RectTransform root = CreateRect("Mission Board UI", transform);
        root.localPosition = pos;
        root.localRotation = rotation;
        float unit = width / 1000f;
        root.localScale = new Vector3(unit / sx, unit / sy, unit / sz);
        root.sizeDelta = new Vector2(1000f, 1000f * height / width);
        generatedCanvas = Undo.AddComponent<Canvas>(root.gameObject);
        generatedCanvas.renderMode = RenderMode.WorldSpace;
        generatedCanvas.worldCamera = playerCamera != null ? playerCamera : Camera.main;
        generatedRaycaster = Undo.AddComponent<GraphicRaycaster>(root.gameObject);
        generatedRaycaster.blockingObjects = GraphicRaycaster.BlockingObjects.ThreeD;
        generatedRaycaster.blockingMask = obstructionLayers;
        RectTransform bg = CreateRect("Board Surface", root);
        Anchor(bg, Vector2.zero, Vector2.one);
        Image bgImage = Undo.AddComponent<Image>(bg.gameObject);
        bgImage.color = panelColor; bgImage.raycastTarget = false;
        RectTransform viewport = CreateRect("Mission Viewport", root);
        Anchor(viewport, new Vector2(0.13f, 0.08f), new Vector2(0.87f, 0.92f));
        Undo.AddComponent<RectMask2D>(viewport.gameObject);
        slideContent = CreateRect("Slide Content", viewport);
        Anchor(slideContent, Vector2.zero, Vector2.one);
        boardText = CreateText("Mission Text", slideContent, font, inkColor, 64, true);
        boardText.text = FormatMission(0, false);
        float buttonWidth = Mathf.Min(.105f, .24f * height / width);
        leftButton = CreateButton("Previous Mission", root, font, "<", new Vector2(.025f,.38f), new Vector2(.025f+buttonWidth,.62f), false);
        rightButton = CreateButton("Next Mission", root, font, ">", new Vector2(.975f-buttonWidth,.38f), new Vector2(.975f,.62f), false);
        hiddenResetButton = CreateButton("Hidden Reset", root, font, visibleResetScrew ? "-" : "", new Vector2(0.945f, 0.91f), new Vector2(0.985f, 0.985f), true);
        hiddenResetButton.interactable = enableHiddenReset;
        EnsureEventSystem();
        EditorUtility.SetDirty(this);
        PrefabUtility.RecordPrefabInstancePropertyModifications(this);
        EditorSceneManager.MarkSceneDirty(gameObject.scene);
        Undo.CollapseUndoOperations(group);
    }

    private RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(go, "Create " + name);
        Undo.SetTransformParent(go.transform, parent, "Parent " + name);
        go.layer = gameObject.layer;
        RectTransform rt = (RectTransform)go.transform;
        rt.localScale = Vector3.one; rt.localRotation = Quaternion.identity;
        rt.localPosition = Vector3.zero;
        return rt;
    }

    private static void Anchor(RectTransform rt, Vector2 min, Vector2 max)
    {
        rt.anchorMin = min; rt.anchorMax = max;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
    }

    private static TextMeshProUGUI CreateText(string name, RectTransform parent, TMP_FontAsset font, Color color, float maxSize, bool rich)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(go, "Create " + name);
        Undo.SetTransformParent(go.transform, parent, "Parent " + name);
        go.layer = parent.gameObject.layer;
        RectTransform rt = (RectTransform)go.transform;
        rt.localScale = Vector3.one; rt.localRotation = Quaternion.identity; rt.localPosition = Vector3.zero;
        Anchor(rt, Vector2.zero, Vector2.one);
        TextMeshProUGUI t = Undo.AddComponent<TextMeshProUGUI>(go);
        t.font = font; t.color = color; t.alignment = TextAlignmentOptions.Center;
        t.enableAutoSizing = true; t.fontSizeMin = 6; t.fontSizeMax = maxSize; t.fontSize = maxSize;
        t.richText = rich; t.raycastTarget = false;
        return t;
    }

    private Button CreateButton(string name, RectTransform root, TMP_FontAsset font, string label, Vector2 min, Vector2 max, bool reset)
    {
        RectTransform rt = CreateRect(name, root); Anchor(rt, min, max);
        Image image = Undo.AddComponent<Image>(rt.gameObject);
        image.color = reset ? (visibleResetScrew ? new Color(0.52f, 0.53f, 0.46f, 0.5f) : Color.clear) : new Color(0.9f, 0.9f, 0.8f, 0.18f);
        Button button = Undo.AddComponent<Button>(rt.gameObject);
        button.targetGraphic = image;
        button.transition = reset ? Selectable.Transition.None : Selectable.Transition.ColorTint;
        Navigation nav = button.navigation; nav.mode = Navigation.Mode.None; button.navigation = nav;
        TextMeshProUGUI text = CreateText("Symbol", rt, font, inkColor, reset ? 25 : 64, false);
        text.text = label;
        return button;
    }

    private void EnsureEventSystem()
    {
        // Do not add another EventSystem if the project already has one.
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            if (root.GetComponentInChildren<EventSystem>(true) != null) return;
        // Prefab Stage scenes must not receive a global EventSystem as a side effect.
        if (UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage() != null) return;
        GameObject go = new GameObject("Mission Board EventSystem");
        Undo.RegisterCreatedObjectUndo(go, "Create EventSystem");
        if (go.scene != gameObject.scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, gameObject.scene);
        Undo.AddComponent<EventSystem>(go);
#if ENABLE_INPUT_SYSTEM
        var module = Undo.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>(go);
        if (module.actionsAsset == null) module.AssignDefaultActions();
#elif ENABLE_LEGACY_INPUT_MANAGER
        Undo.AddComponent<StandaloneInputModule>(go);
#endif
    }
#endif
}
#if UNITY_EDITOR
[CustomEditor(typeof(MissionBoard))]
public sealed class MissionBoardInspector : Editor
{
    private int preview;
    public override void OnInspectorGUI()
    {
        var b=(MissionBoard)target;
        EditorGUILayout.HelpBox("Bảng nhiệm vụ trong không gian 3D, sử dụng dữ liệu phản ứng hiện có. Không thêm HUD hoặc phụ thuộc vào bồn rửa.",MessageType.Info);
        DrawDefaultInspector();
        if(!Application.isPlaying)
        {
            if(GUILayout.Button(b.HasGeneratedBoard?"Tạo lại bảng nhiệm vụ":"Tạo bảng nhiệm vụ",GUILayout.Height(32))) b.EditorBuildBoard();
            if(GUILayout.Button("Thêm nhiệm vụ từ cơ sở dữ liệu")) b.EditorAppend();
            if(GUILayout.Button("Liên kết bàn nộp sản phẩm đã chọn")) b.EditorLinkTable();
            if(b.HasGeneratedBoard&&b.MissionCount>0){int next=EditorGUILayout.IntSlider("Xem trước nhiệm vụ",preview+1,1,b.MissionCount)-1;if(next!=preview){preview=next;b.EditorPreview(preview);}if(GUILayout.Button("Cập nhật bản xem trước"))b.EditorPreview(preview);}
        }
        else
        {
            EditorGUILayout.LabelField("Nhiệm vụ hiện tại",(b.CurrentMissionIndex+1).ToString());
            EditorGUILayout.LabelField("Đã nộp", b.CurrentProgress + "/" + b.CurrentObjectiveCount);
            EditorGUILayout.HelpBox(b.SubmissionFeedback, MessageType.Info);
            if(GUILayout.Button("Trước"))b.PreviousMission();if(GUILayout.Button("Tiếp theo"))b.NextMission();
            if(GUILayout.Button("Đặt lại tiến độ đã lưu")&&EditorUtility.DisplayDialog("Đặt lại nhiệm vụ?","Xóa tiến độ nhiệm vụ của bảng này?","Đặt lại","Hủy"))b.ResetSavedProgress();
        }
    }
    [MenuItem("GameObject/Chemistry Classroom/Generate Mission Board",false,10)]
    private static void Build(){var go=Selection.activeGameObject;if(go==null)return;var b=go.GetComponent<MissionBoard>()??Undo.AddComponent<MissionBoard>(go);b.EditorBuildBoard();}
    [MenuItem("GameObject/Chemistry Classroom/Generate Mission Board",true)]
    private static bool CanBuild()=>Selection.activeGameObject!=null&&!Application.isPlaying;
}
#endif
