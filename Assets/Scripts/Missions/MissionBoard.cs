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
    public enum SubmissionType { Beaker, SampleDish, SampleGasBottle }
    [Serializable] public sealed class Objective
    {
        public ReactionData reaction;
        public ReactionData previousReaction;
        public List<SubstanceData> requiredProducts = new List<SubstanceData>();
        public SubmissionType submissionType = SubmissionType.Beaker;
        [Min(.001f)] public float minimumAmount = .01f;
        public bool hideFirstReactant;
        public bool hideOtherReactants;
        public bool hidePreparation;
    }
    [Serializable] public sealed class Mission
    {
        public string id;
        public string difficulty = "Easy";
        [TextArea(2,4)] public string observation;
        public List<Objective> objectives = new List<Objective>();
    }
    public enum BoardFace { NegativeZ, PositiveZ, NegativeX, PositiveX, PositiveY, NegativeY }
    [Header("Nhiệm vụ — dữ liệu phản ứng có sẵn")]
    [SerializeField] private ReactionDatabase database;
    [SerializeField] private List<Mission> reactionMissions = new List<Mission>();
    [SerializeField] private string saveSlot = "classroom";
    [SerializeField, HideInInspector] private int documentCurriculumVersion;
    [Header("Kích thước bảng")]
    [SerializeField] private BoardFace face = BoardFace.NegativeZ;
    [SerializeField, Range(.1f,1)] private float widthFit=.95f,heightFit=.92f;
    [SerializeField] private Vector2 fallbackSize=new Vector2(2,1);
    [SerializeField] private Vector2 faceOffset;
    [SerializeField] private float surfaceOffset=.005f;
    [SerializeField] private TMP_FontAsset fontOverride;
    [SerializeField] private Color panelColor=new Color(.065f,.18f,.13f,.92f);
    [SerializeField] private Color inkColor=new Color(.96f,.96f,.88f);
    [Header("Điều khiển")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private LayerMask obstructionLayers=~0;
    [SerializeField] private float interactionDistance=5f;
    [SerializeField] private bool lockedCursorInteraction=true;
    [SerializeField] private bool wrapAround=true;
    [SerializeField, Min(0)] private float slideDuration=.28f;
    [SerializeField] private bool visibleResetScrew=true;
    [SerializeField] private bool enableHiddenReset=true;
    [Header("Liên kết bàn nộp sản phẩm (tùy chọn)")]
    [SerializeField] private MissionSubmitTable submissionTable;
    [SerializeField, HideInInspector] private Canvas generatedCanvas;
    [SerializeField, HideInInspector] private GraphicRaycaster generatedRaycaster;
    [SerializeField, HideInInspector] private RectTransform slideContent;
    [SerializeField, HideInInspector] private TextMeshProUGUI boardText;
    [SerializeField, HideInInspector] private Button leftButton,rightButton,hiddenResetButton;
    private int current,resetClicks;
    // The flat serialized list remains the same. Chapter lists are views of those mission IDs.
    private static readonly string[] ChapterIds = { "T", "Al", "Fe", "Cu", "Ag", "K", "Na", "Mg", "Zn", "Au" };
    private static readonly string[] ChapterNames = { "Tutorial", "Chương 1 — Al", "Chương 2 — Fe", "Chương 3 — Cu", "Chương 4 — Ag", "Chương 5 — K", "Chương 6 — Na", "Chương 7 — Mg", "Chương 8 — Zn", "Chương 9 — Au" };
    private int activeChapter = -1;
    private RectTransform chapterMenu;
    private Button chapterBackButton;
    private readonly List<Button> chapterButtons = new List<Button>();
    private readonly List<TextMeshProUGUI> chapterLabels = new List<TextMeshProUGUI>();
    private RectTransform missionViewport;
    private Vector2 originalViewportMax;
    public bool IsChoosingChapter => activeChapter < 0;
    public string CurrentChapterName => IsChoosingChapter ? "Chọn chương" : ChapterNames[activeChapter];
    private float resetDeadline;
    private Coroutine slide;
    private string feedback="";
    private enum SubmissionState { Waiting, Accepted, Rejected }
    private SubmissionState submissionState;
    private bool loaded;
    public string SubmissionFeedback => string.IsNullOrEmpty(feedback)?"Đang chờ nộp sản phẩm.":feedback;
    public int CurrentProgress => Progress(Active);
    public int CurrentObjectiveCount => Active?.objectives?.Count ?? 0;
    public bool CurrentMissionComplete => CurrentObjectiveCount>0 && CurrentProgress>=CurrentObjectiveCount;
    public int CurrentMissionIndex => current;
    public int MissionCount => reactionMissions==null?0:reactionMissions.Count;
    private string Prefix => "ChemistryClassroom.MissionV4."+saveSlot+".";
    private string ProgressKey(Mission m)=>Prefix+"verifiedProgress.v1."+m.id;
    private Mission Active=>!IsChoosingChapter&&current>=0&&current<MissionCount?reactionMissions[current]:null;
    private int CompletedMask(Mission m)=>m==null?0:PlayerPrefs.GetInt(ProgressKey(m),0);
    private bool IsObjectiveComplete(Mission m,int i)=>i>=0&&i<30&&(CompletedMask(m)&(1<<i))!=0;
    private int Progress(Mission m)
    {
        if(m?.objectives==null)return 0;
        int count=0;
        for(int i=0;i<m.objectives.Count&&i<30;i++)if(IsObjectiveComplete(m,i))count++;
        return count;
    }
    private void Awake()
    {
        EnsureIds();
        current=0;
        activeChapter=-1; // always start at chapter selection; stored chapter positions are restored on entry.
        loaded=true;
        if(submissionTable==null)
        {
            var tables=gameObject.scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<MissionSubmitTable>(true)).ToArray();
            if(tables.Length==1)submissionTable=tables[0];
        }
        if(submissionTable!=null)submissionTable.SetBoard(this);
        EnsureChapterControls();
        Refresh();
    }
    private void OnEnable()
    {
        if(leftButton!=null)leftButton.onClick.AddListener(PreviousMission);
        if(rightButton!=null)rightButton.onClick.AddListener(NextMission);
        if(hiddenResetButton!=null)hiddenResetButton.onClick.AddListener(HiddenResetClick);
        if(loaded)Refresh();
    }
    private void OnDisable()
    {
        if(leftButton!=null)leftButton.onClick.RemoveListener(PreviousMission);
        if(rightButton!=null)rightButton.onClick.RemoveListener(NextMission);
        if(hiddenResetButton!=null)hiddenResetButton.onClick.RemoveListener(HiddenResetClick);
        if(slide!=null)StopCoroutine(slide);
        slide=null;
        if(slideContent!=null)slideContent.anchoredPosition=Vector2.zero;
        if(generatedRaycaster!=null)generatedRaycaster.enabled=true;
    }
    private void Update()
    {
        if (PauseMenu.BlocksGameplayInput) return;
        if(generatedCanvas==null)return;
        Camera cam=playerCamera!=null?playerCamera:Camera.main;
        generatedCanvas.worldCamera=cam;
        bool locked=Cursor.lockState==CursorLockMode.Locked;
        if(generatedRaycaster!=null)generatedRaycaster.enabled=!locked;
        if(!locked||!lockedCursorInteraction||cam==null||!PressedThisFrame())return;
        Vector2 screenPoint=new Vector2(Screen.width*.5f,Screen.height*.5f);
#if ENABLE_INPUT_SYSTEM
        var touch=UnityEngine.InputSystem.Touchscreen.current;
        if(touch!=null&&touch.primaryTouch.press.wasPressedThisFrame)screenPoint=touch.primaryTouch.position.ReadValue();
#endif
        Ray ray=cam.ScreenPointToRay(screenPoint);
        RectTransform rect=(RectTransform)generatedCanvas.transform;
        Plane plane=new Plane(rect.forward,rect.position);
        if(Vector3.Dot(ray.direction,rect.forward)<=0||!plane.Raycast(ray,out float distance)||distance>interactionDistance)return;
        if(Physics.Raycast(ray,Mathf.Max(0,distance-.01f),obstructionLayers,QueryTriggerInteraction.Ignore))return;
        Vector2 pos=cam.WorldToScreenPoint(ray.GetPoint(distance));
        if (IsChoosingChapter)
        {
            foreach (Button button in chapterButtons) if (ClickAt(button,pos,cam)) return;
        }
        else if(ClickAt(chapterBackButton,pos,cam)||ClickAt(leftButton,pos,cam)||ClickAt(rightButton,pos,cam))return;
        ClickAt(hiddenResetButton,pos,cam);
    }
    private static bool ClickAt(Button b,Vector2 p,Camera cam)
    {
        if(b==null||!b.isActiveAndEnabled||!b.IsInteractable()||!RectTransformUtility.RectangleContainsScreenPoint((RectTransform)b.transform,p,cam))return false;
        b.onClick.Invoke();return true;
    }
    private static bool PressedThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        var mouse=UnityEngine.InputSystem.Mouse.current;
        var touch=UnityEngine.InputSystem.Touchscreen.current;
        return (mouse!=null&&mouse.leftButton.wasPressedThisFrame)||(touch!=null&&touch.primaryTouch.press.wasPressedThisFrame);
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetMouseButtonDown(0);
#else
        return false;
#endif
    }
    public void PreviousMission()=>Navigate(-1);
    public void NextMission()=>Navigate(1);
    private void Navigate(int direction)
    {
        if(IsChoosingChapter||slide!=null)return;
        List<int> chapter=ChapterMissionIndices(activeChapter);
        if(chapter.Count<2)return;
        int local=chapter.IndexOf(current);
        if(local<0)return;
        int next=local+direction;
        next=wrapAround?(next+chapter.Count)%chapter.Count:Mathf.Clamp(next,0,chapter.Count-1);
        int target=chapter[next];
        if(target==current)return;
        if(slideContent==null||slideDuration<=0){Select(target);return;}
        slide=StartCoroutine(Slide(target,direction));
    }
    private void Select(int target)
    {
        current=target;feedback="";submissionState=SubmissionState.Waiting;
        if(Active!=null)
        {
            PlayerPrefs.SetString(Prefix+"selected",Active.id);
            PlayerPrefs.SetString(Prefix+"chapter."+ChapterIds[activeChapter],Active.id);
            PlayerPrefs.Save();
        }
        Refresh();
    }
    private IEnumerator Slide(int target,int direction)
    {
        float w=Mathf.Max(1,slideContent.rect.width),half=Mathf.Max(.01f,slideDuration*.5f);
        for(float t=0;t<half;t+=Time.unscaledDeltaTime){slideContent.anchoredPosition=Vector2.right*(-direction*w*Mathf.SmoothStep(0,1,t/half));yield return null;}
        Select(target);
        for(float t=0;t<half;t+=Time.unscaledDeltaTime){slideContent.anchoredPosition=Vector2.right*(direction*w*(1-Mathf.SmoothStep(0,1,t/half)));yield return null;}
        slideContent.anchoredPosition=Vector2.zero;slide=null;
    }
    public void HiddenResetClick()
    {
        if(!enableHiddenReset)return;
        if(Time.unscaledTime>resetDeadline||resetClicks==0){resetClicks=0;resetDeadline=Time.unscaledTime+3;}
        if(++resetClicks>=5)ResetSavedProgress();
    }
    public void ResetSavedProgress()
    {
        if(slide!=null)StopCoroutine(slide);slide=null;
        if(slideContent!=null)slideContent.anchoredPosition=Vector2.zero;
        foreach(var m in reactionMissions)if(m!=null)PlayerPrefs.DeleteKey(ProgressKey(m));
        PlayerPrefs.DeleteKey(Prefix+"selected");
        foreach(string id in ChapterIds)PlayerPrefs.DeleteKey(Prefix+"chapter."+id);
        PlayerPrefs.Save();
        current=0;activeChapter=-1;resetClicks=0;submissionState=SubmissionState.Waiting;feedback="Đã đặt lại tiến độ";Refresh();
    }
    public bool TrySubmit(BeakerController beaker,out string reason)
    {
        if(beaker==null||!beaker.isActiveAndEnabled)return Reject("Không tìm thấy cốc thí nghiệm.",out reason);
        if(beaker.IsReactionRunning)return Reject("Phản ứng đang diễn ra. Hãy chờ hoàn tất.",out reason);
        return ValidateSubmission(SubmissionType.Beaker,beaker.Contents,beaker.LastProducedReaction,beaker.LastProducedConditions,beaker.PreviousProducedReaction,beaker.PreviousProducedConditions,out reason);
    }
    public bool TrySubmit(SampleReceive sample,out string reason)
    {
        if(sample==null||!sample.isActiveAndEnabled||sample.substanceData==null||!ValidAmount(sample.currentVolumeMl))return Reject("Mẫu thí nghiệm đang trống.",out reason);
        SubmissionType type;
        if(sample.CompareTag("SampleDish"))type=SubmissionType.SampleDish;
        else if(sample.CompareTag("SampleGasBottle"))type=SubmissionType.SampleGasBottle;
        else return Reject("Dụng cụ chứa mẫu không hợp lệ.",out reason);
        var contents=new Dictionary<SubstanceData,float>{{sample.substanceData,sample.currentVolumeMl}};
        return ValidateSubmission(type,contents,sample.ProducedReaction,sample.ProducedConditions,null,ReactionCondition.None,out reason);
    }
    private static ReactionCondition RequiredCondition(ReactionData reaction)=>reaction==null?ReactionCondition.None:reaction.conditions==ReactionCondition.None?ReactionCondition.Stir:reaction.conditions;
    private bool ValidateSubmission(SubmissionType type,IReadOnlyDictionary<SubstanceData,float> contents,ReactionData producedReaction,ReactionCondition producedConditions,ReactionData previousReaction,ReactionCondition previousConditions,out string reason)
    {
        if(slide!=null)return Reject("Chờ bảng chuyển nhiệm vụ.",out reason);
        if(IsChoosingChapter){reason="Hãy chọn chương và nhiệm vụ trước khi nộp.";return false;}
        Mission mission=Active;
        if(mission?.objectives==null||mission.objectives.Count==0||mission.objectives.Count>30)return Reject("Nhiệm vụ chưa được thiết lập.",out reason);
        if(contents==null||contents.Count==0)return Reject("Dụng cụ chứa mẫu đang trống.",out reason);
        int oldMask=CompletedMask(mission),newMask=oldMask;
        bool matched=false;
        string rejectionReason="Sản phẩm hoặc dụng cụ không đúng.";
        for(int i=0;i<mission.objectives.Count;i++)
        {
            Objective o=mission.objectives[i];
            if(o==null||o.reaction==null||o.requiredProducts==null||o.requiredProducts.Count==0||o.submissionType!=type)continue;
            if(!o.requiredProducts.All(p=>p!=null&&contents.Any(a=>SameProduct(a.Key,p)&&ValidAmount(a.Value)&&a.Value>=Mathf.Max(.001f,o.minimumAmount)))){rejectionReason="Chưa có đủ sản phẩm yêu cầu.";continue;}
            if(producedReaction!=o.reaction||o.reaction.products==null||!o.requiredProducts.All(p=>o.reaction.products.Any(q=>q!=null&&SameProduct(q.substance,p)))){rejectionReason="Sản phẩm chưa được tạo bằng phản ứng yêu cầu.";continue;}
            ReactionCondition required=RequiredCondition(o.reaction);
            if((producedConditions&required)!=required){rejectionReason="Chưa đáp ứng điều kiện phản ứng.";continue;}
            if(o.previousReaction!=null)
            {
                if(previousReaction!=o.previousReaction){rejectionReason="Chưa thực hiện phản ứng trung gian.";continue;}
                ReactionCondition prior=RequiredCondition(o.previousReaction);
                if((previousConditions&prior)!=prior){rejectionReason="Sai điều kiện phản ứng trung gian.";continue;}
            }
            matched=true;newMask|=1<<i;
        }
        if(!matched)return Reject(rejectionReason,out reason);
        int fullMask=(1<<mission.objectives.Count)-1;
        if(newMask!=oldMask){PlayerPrefs.SetInt(ProgressKey(mission),newMask);PlayerPrefs.Save();}
        submissionState=SubmissionState.Accepted;
        feedback=newMask==fullMask?(newMask==oldMask?"Nhiệm vụ đã hoàn thành.":"Đã hoàn thành nhiệm vụ!"):(newMask==oldMask?"Sản phẩm này đã được nộp.":"Đúng! Hãy nộp các sản phẩm còn lại.");
        Refresh();reason=feedback;return true;
    }
    private static bool ValidAmount(float value)=>value>0f&&!float.IsNaN(value)&&!float.IsInfinity(value);
    private static bool SameProduct(SubstanceData a,SubstanceData b)=>a!=null&&b!=null&&(a==b||(!string.IsNullOrWhiteSpace(a.Formula)&&!string.IsNullOrWhiteSpace(b.Formula)&&string.Equals(a.Formula.Trim(),b.Formula.Trim(),StringComparison.Ordinal)));
    private bool Reject(string message,out string reason){reason=message;feedback=message;submissionState=SubmissionState.Rejected;Refresh();return false;}
    private void Refresh()
    {
        if(boardText==null){Transform existing=transform.Find("Mission Board UI/Mission Viewport/Slide Content/Mission Text");if(existing!=null)boardText=existing.GetComponent<TextMeshProUGUI>();}
        if(boardText==null&&generatedCanvas!=null)boardText=generatedCanvas.GetComponentsInChildren<TextMeshProUGUI>(true).FirstOrDefault(t=>t.name=="Mission Text");
        if(boardText==null){if(Application.isPlaying)Debug.LogWarning("[MissionBoard] Không tìm thấy Mission Text. Hãy tạo lại bảng nhiệm vụ.",this);return;}
        boardText.richText=true;
        if(Application.isPlaying)
        {
            EnsureChapterControls();
            if(chapterMenu!=null)
            {
                bool menu=IsChoosingChapter;
                chapterMenu.gameObject.SetActive(menu);
                boardText.gameObject.SetActive(!menu);
                if(leftButton!=null)leftButton.gameObject.SetActive(!menu);
                if(rightButton!=null)rightButton.gameObject.SetActive(!menu);
                if(chapterBackButton!=null)chapterBackButton.gameObject.SetActive(!menu);
                if(missionViewport!=null)missionViewport.anchorMax=new Vector2(originalViewportMax.x,menu?originalViewportMax.y:Mathf.Min(originalViewportMax.y,.83f));
                if(menu){RefreshChapterLabels();return;}
            }
        }
        boardText.text=FormatMission(current,Application.isPlaying);
    }
    private List<int> ChapterMissionIndices(int chapter)
    {
        var result=new List<int>();
        if(chapter<0||chapter>=ChapterIds.Length||reactionMissions==null)return result;
        string prefix=ChapterIds[chapter]+"-";
        for(int i=0;i<reactionMissions.Count;i++)
            if(reactionMissions[i]!=null&&!string.IsNullOrEmpty(reactionMissions[i].id)&&reactionMissions[i].id.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))result.Add(i);
        return result;
    }
    private int ChapterForMission(Mission m)
    {
        if(m==null||string.IsNullOrEmpty(m.id))return -1;
        for(int i=0;i<ChapterIds.Length;i++)if(m.id.StartsWith(ChapterIds[i]+"-",StringComparison.OrdinalIgnoreCase))return i;
        return -1;
    }
    public void OpenChapter(int index)
    {
        if(!isActiveAndEnabled||index<0||index>=ChapterIds.Length||slide!=null)return;
        var indices=ChapterMissionIndices(index);
        if(indices.Count==0)return;
        string saved=PlayerPrefs.GetString(Prefix+"chapter."+ChapterIds[index],"");
        int target=indices[0];
        foreach(int i in indices)if(reactionMissions[i].id==saved){target=i;break;}
        activeChapter=index;
        Select(target);
    }
    public void ShowChapterMenu()
    {
        if(!isActiveAndEnabled)return;
        if(slide!=null)StopCoroutine(slide);
        slide=null;
        if(slideContent!=null)slideContent.anchoredPosition=Vector2.zero;
        activeChapter=-1;
        feedback="";submissionState=SubmissionState.Waiting;
        Refresh();
    }
    private RectTransform RuntimeRect(string name,Transform parent,Vector2 min,Vector2 max)
    {
        var go=new GameObject(name,typeof(RectTransform));go.layer=parent.gameObject.layer;
        var rt=(RectTransform)go.transform;rt.SetParent(parent,false);
        rt.anchorMin=min;rt.anchorMax=max;rt.pivot=new Vector2(.5f,.5f);
        rt.offsetMin=rt.offsetMax=Vector2.zero;
        return rt;
    }
    private TextMeshProUGUI RuntimeLabel(string name,RectTransform parent,TMP_FontAsset font,string value,float size)
    {
        RectTransform rt=RuntimeRect(name,parent,Vector2.zero,Vector2.one);
        rt.offsetMin=new Vector2(6f,2f);rt.offsetMax=new Vector2(-6f,-2f);
        var t=rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.font=font;t.color=inkColor;t.alignment=TextAlignmentOptions.Center;
        t.enableAutoSizing=true;t.fontSizeMin=6;t.fontSizeMax=size;t.fontSize=size;t.raycastTarget=false;t.richText=true;t.text=value;
        return t;
    }
    private Button RuntimeChapterButton(string name,RectTransform parent,TMP_FontAsset font,string value,Vector2 min,Vector2 max,UnityEngine.Events.UnityAction action,out TextMeshProUGUI label)
    {
        RectTransform rt=RuntimeRect(name,parent,min,max);
        Image image=rt.gameObject.AddComponent<Image>();image.color=new Color(.9f,.9f,.8f,.18f);
        Button b=rt.gameObject.AddComponent<Button>();b.targetGraphic=image;b.transition=Selectable.Transition.ColorTint;
        Navigation nav=b.navigation;nav.mode=Navigation.Mode.None;b.navigation=nav;
        b.onClick.AddListener(action);label=RuntimeLabel("Label",rt,font,value,44);
        return b;
    }
    private void EnsureChapterControls()
    {
        if(!Application.isPlaying||chapterMenu!=null||generatedCanvas==null||boardText==null)return;
        TMP_FontAsset font=boardText.font!=null?boardText.font:fontOverride;
        if(font==null)return;
        RectTransform parent=generatedCanvas.transform as RectTransform;
        if(parent==null)return;
        missionViewport=slideContent!=null?slideContent.parent as RectTransform:null;
        if(missionViewport!=null)originalViewportMax=missionViewport.anchorMax;
        chapterMenu=RuntimeRect("Chapter Menu",parent,new Vector2(.10f,.07f),new Vector2(.90f,.93f));
        RectTransform header=RuntimeRect("Heading",chapterMenu,new Vector2(0,.86f),Vector2.one);
        RuntimeLabel("Title",header,font,"<b>CHỌN CHƯƠNG</b>",56);
        chapterButtons.Clear();chapterLabels.Clear();
        for(int i=0;i<ChapterIds.Length;i++)
        {
            int index=i;int column=i%2,row=i/2;
            float left=column==0?.01f:.51f,right=column==0?.49f:.99f;
            float top=.84f-row*.165f,bottom=top-.145f;
            var button=RuntimeChapterButton("Chapter "+ChapterIds[i],chapterMenu,font,ChapterNames[i],new Vector2(left,bottom),new Vector2(right,top),()=>OpenChapter(index),out var label);
            chapterButtons.Add(button);chapterLabels.Add(label);
        }
        chapterBackButton=RuntimeChapterButton("Back to Chapters",parent,font,"< CHƯƠNG",new Vector2(.02f,.86f),new Vector2(.23f,.98f),ShowChapterMenu,out _);
    }
    private void RefreshChapterLabels()
    {
        for(int i=0;i<chapterButtons.Count;i++)
        {
            var indices=ChapterMissionIndices(i);
            int complete=indices.Count(idx=>reactionMissions[idx].objectives!=null&&reactionMissions[idx].objectives.Count>0&&Progress(reactionMissions[idx])>=reactionMissions[idx].objectives.Count);
            chapterButtons[i].interactable=indices.Count>0;
            chapterLabels[i].text=ChapterNames[i]+"  <size=75%>"+complete+"/"+indices.Count+"</size>";
        }
    }
    private string FormatMission(int index,bool runtime)
    {
        if(index<0||index>=MissionCount||reactionMissions[index]==null)return "CHƯA CÓ NHIỆM VỤ\nThiết lập nhiệm vụ trong Inspector.";
        Mission m=reactionMissions[index];int total=m.objectives?.Count??0,count=runtime?Progress(m):0;
        bool complete=total>0&&count>=total;
        int chapter=ChapterForMission(m);
        var indices=ChapterMissionIndices(chapter);
        int local=indices.IndexOf(index)+1;
        string chapterName=chapter>=0?ChapterNames[chapter]:"Nhiệm vụ";
        string status=complete?"<color=#9BE8B4><b>HOÀN THÀNH</b></color>":"<color=#F0D48A><b>CHƯA HOÀN THÀNH</b></color>";
        // Original board's centered mission title, completion status, and submission count.
        string result=$"<b>{chapterName} — {m.id} ({local:00}/{indices.Count:00})</b>   {status}\nĐã nộp: {count}/{total}\n";
        if(total==0)return result+"\nChưa thiết lập mục tiêu.";
        var displayed=new HashSet<ReactionData>();
        foreach(Objective o in m.objectives)
        {
            if(o?.reaction==null)continue;
            if(o.previousReaction!=null&&displayed.Add(o.previousReaction))result+="\n<b>Giai đoạn 1:</b>\n"+FormatObjectiveReaction(o.previousReaction,o,complete);
            if(displayed.Add(o.reaction))result+=(o.previousReaction!=null?"\n<b>Giai đoạn 2:</b>\n":"\n")+FormatObjectiveReaction(o.reaction,o,complete);
        }
        if(!string.IsNullOrWhiteSpace(m.observation))result+="\n<b>Hiện tượng:</b> "+m.observation+"\n";
        result+="\n<b>Sản phẩm yêu cầu:</b>\n";
        for(int i=0;i<total;i++)
        {
            Objective o=m.objectives[i];if(o?.requiredProducts==null)continue;
            string mark=runtime&&IsObjectiveComplete(m,i)?"<color=#9BE8B4>[OK]</color>":"[ ]";
            result+=$"{mark} {string.Join(" + ",o.requiredProducts.Where(p=>p!=null).Select(p=>p.Formula))} — {ContainerName(o.submissionType)}\n";
        }
        if(runtime&&!string.IsNullOrEmpty(feedback)){string color=submissionState==SubmissionState.Rejected?"#FFAAA0":submissionState==SubmissionState.Accepted?"#9BE8B4":"#F0D48A";result+=$"\n<color={color}><b>{feedback}</b></color>";}
        else if(complete)result+="\n<color=#9BE8B4>Đã nộp đủ sản phẩm.</color>";
        else result+="\nThả mẫu vào vùng nộp sản phẩm.";
        return result;
    }
    private string FormatObjectiveReaction(ReactionData r,Objective o,bool complete)=>$"<b>{Side(r.reactants,i=>!complete&&(i==0?o.hideFirstReactant:o.hideOtherReactants))} → {Side(r.products,i=>false)}</b>\nCơ chế: {(o.hidePreparation&&!complete?"_____":ConditionName(RequiredCondition(r)))}\n";
    private static string ContainerName(SubmissionType type)=>type==SubmissionType.SampleDish?"Khay mẫu":type==SubmissionType.SampleGasBottle?"Bình mẫu khí":"Cốc thí nghiệm";
    private static string ConditionName(ReactionCondition c){var names=new List<string>();if((c&ReactionCondition.Stir)!=0)names.Add("Khuấy");if((c&ReactionCondition.Heat)!=0)names.Add("Nung");if((c&ReactionCondition.Electricity)!=0)names.Add("Điện phân");return names.Count>0?string.Join(" + ",names):"Trộn chất";}
    private static string Side(List<SubstanceData.Amount> list,Func<int,bool> hide)=>list==null?"?":string.Join(" + ",list.Where(x=>x!=null&&x.substance!=null).Select((x,i)=>hide(i)?"_____":(x.count>1?x.count.ToString():"")+x.substance.Formula));
    private void EnsureIds()
    {
        if(reactionMissions==null)reactionMissions=new List<Mission>();
        var seen=new HashSet<string>();
        for(int i=0;i<reactionMissions.Count;i++){if(reactionMissions[i]==null)reactionMissions[i]=new Mission();var m=reactionMissions[i];if(string.IsNullOrWhiteSpace(m.id)||!seen.Add(m.id)){m.id=Guid.NewGuid().ToString("N");seen.Add(m.id);}}
    }
#if UNITY_EDITOR
    private sealed class Target
    {
        public readonly string Formula, Container;
        public Target(string value) { var p = value.Split('@'); Formula = p[0]; Container = p[1]; }
    }
    private sealed class Recipe
    {
        public readonly string Equation;
        public readonly ReactionCondition Condition;
        public readonly Dictionary<string, int> Reactants, Products;
        public Recipe(string equation, string condition)
        {
            Equation = equation.Trim();
            Condition = (ReactionCondition)Enum.Parse(typeof(ReactionCondition), condition.Replace('|', ','));
            var sides = Equation.Split(new[] { "->" }, StringSplitOptions.None);
            Reactants = ParseSide(sides[0]); Products = ParseSide(sides[1]);
        }
        private static Dictionary<string, int> ParseSide(string side)
        {
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var part in side.Split('+'))
            {
                var token = part.Trim(); int i = 0;
                while (i < token.Length && char.IsDigit(token[i])) i++;
                int n = i == 0 ? 1 : int.Parse(token.Substring(0, i));
                string formula = token.Substring(i).Trim();
                result.Add(formula, n);
            }
            return result;
        }
        private static bool Same(List<SubstanceData.Amount> side, Dictionary<string, int> expected)
        {
            return side != null && side.Count == expected.Count && side.All(a => a != null && a.substance != null && expected.TryGetValue(a.substance.Formula, out int n) && n == a.count);
        }
        public bool SameEquation(ReactionData r) => r != null && Same(r.reactants, Reactants) && Same(r.products, Products);
        public ReactionData Find(ReactionDatabase db) => db == null ? null : db.reactions.FirstOrDefault(r => SameEquation(r) && r.conditions == Condition);
    }
    private sealed class Entry
    {
        public readonly string Id, Observation;
        public readonly Recipe[] Stages;
        public readonly Target[] Targets;
        public Entry(string id, string equations, string conditions, string targets, string observation)
        {
            Id = id; Observation = observation;
            var eq = equations.Split(';'); var modes = conditions.Split(',');
            Stages = eq.Select((e, i) => new Recipe(e, modes[i])).ToArray();
            Targets = targets.Split(',').Select(t => new Target(t)).ToArray();
        }
    }
    private static readonly Entry[] Entries = {
        new Entry("T-01", "CuSO4 + 2NaOH -> Cu(OH)2 + Na2SO4", "Stir", "Cu(OH)2@Beaker", "Dùng pipet hút CuSO4 (xanh lam) và NaOH(không màu) nhỏ vào cốc, khuấy tạo kết tủa xanh lam."),
        new Entry("T-02", "FeCl2 + 2NaOH -> Fe(OH)2 + 2NaCl", "Stir", "Fe(OH)2@Beaker", "Tạo chất rắn màu lục nhạt"),
        new Entry("T-03", "Cu(OH)2 -> CuO + H2O", "Heat", "CuO@Beaker", "Chuyển mẫu Cu(OH)2 lên đèn cồn, đun cho đến khi rắn chuyển hẳn sang màu đen CuO."),
        new Entry("T-04", "2Al + 3CuSO4 -> Al2(SO4)3 + 3Cu", "Heat", "Al2(SO4)3@Beaker", "Dung dịch nhạt dần thành không màu"),
        new Entry("T-05", "2CuSO4 + 2H2O -> 2Cu + O2 + 2H2SO4", "Electricity", "Cu@SampleDish,O2@SampleGasBottle", "Đổ dung dịch CuSO4 và H2O vào máy điện phân, bật nguồn. Hoàn thành khi rắn Cu đỏ đồng bám cực âm được chuyển vào SampleDish và khí O2 chuyển vào SampleGasBottle."),
        new Entry("T-06", "FeCl2 -> Fe + Cl2", "Electricity", "Fe@SampleDish", "Cho dd FeCl2 vào máy điện phân. Khi bật máy điện phân thì kim loại Fe màu xám bám vào điện cực âm."),
        new Entry("Al-1", "2Al + 6HCl -> 2AlCl3 + 3H2", "Stir", "AlCl3@Beaker", "AlCl3"),
        new Entry("Al-2", "2Al + 2NaOH + 2H2O -> 2NaAlO2 +3H2", "Stir", "NaAlO2@Beaker", "NaAlO2"),
        new Entry("Al-3", "AlCl3 + 3NaOH -> Al(OH)3 + 3NaCl", "Stir", "Al(OH)3@Beaker", "Al(OH)3 kết tủa trắng"),
        new Entry("Al-4", "2Al(OH)3 -> Al2O3 + 3H2O", "Heat", "Al2O3@Beaker", "Al2O3 bột trắng"),
        new Entry("Al-5", "2Al2O3 -> 4Al + 3O2", "Heat|Electricity", "Al@SampleDish", "Thu Al trắng bạc"),
        new Entry("Fe-1", "Fe + 2HCl -> FeCl2 + H2", "Stir", "FeCl2@Beaker", "FeCl2 lục nhạt"),
        new Entry("Fe-2", "FeSO4 + 2NaOH -> Fe(OH)2 + Na2SO4", "Stir", "Fe(OH)2@Beaker", "Fe(OH)2"),
        new Entry("Fe-3", "FeCl3 + 3NaOH -> Fe(OH)3 + 3NaCl", "Stir", "Fe(OH)3@Beaker", "Fe(OH)3"),
        new Entry("Fe-4", "2Fe(OH)3 -> Fe2O3 + 3H2O", "Heat", "Fe2O3@Beaker", "Fe2O3"),
        new Entry("Fe-5", "2FeSO4 + 2H2O -> 2Fe + O2 + 2H2SO4", "Electricity", "O2@SampleGasBottle", "O2 khí"),
        new Entry("Cu-1", "Fe + CuSO4 -> FeSO4 + Cu", "Stir", "FeSO4@Beaker,Cu@Beaker", "FeSO4 + Cu"),
        new Entry("Cu-2", "CuO + H2SO4 -> CuSO4 + H2O", "Stir", "CuSO4@Beaker", "CuSO4"),
        new Entry("Cu-3", "CuSO4 + 2NaOH -> Cu(OH)2 + Na2SO4;Cu(OH)2 -> CuO + H2O", "Stir,Heat", "CuO@Beaker", "CuO"),
        new Entry("Cu-4", "CuCl2 -> Cu + Cl2", "Electricity", "Cl2@SampleGasBottle", "Cl2"),
        new Entry("Cu-5", "2CuSO4 + 2H2O -> 2Cu + O2 + 2H2SO4", "Electricity", "Cu@SampleDish,O2@SampleGasBottle", "Cu + O2"),
        new Entry("Ag-1", "AgNO3 + NaCl -> AgCl + NaNO3", "Stir", "AgCl@Beaker", "AgCl"),
        new Entry("Ag-2", "Cu + 2AgNO3 -> Cu(NO3)2 + 2Ag", "Stir", "Ag@Beaker", "Ag dưới đáy"),
        new Entry("Ag-3", "2AgNO3 + 2NaOH -> Ag2O + 2NaNO3 + H2O", "Stir", "Ag2O@Beaker", "Ag2O"),
        new Entry("Ag-4", "2AgNO3 -> 2Ag + 2NO2 + O2", "Heat", "Ag@Beaker", "Ag"),
        new Entry("Ag-5", "4AgNO3 + 2H2O -> 4Ag + O2 + 4HNO3", "Electricity", "Ag@SampleDish,O2@SampleGasBottle", "Ag + O2"),
        new Entry("K-1", "2K + 2H2O -> 2KOH + H2", "Stir", "KOH@Beaker", "KOH"),
        new Entry("K-2", "2KMnO4 -> K2MnO4 + MnO2 + O2", "Heat", "K2MnO4@Beaker,MnO2@Beaker", "Chất rắn tím chuyển sang xanh lục đen K2MnO4 + MnO2"),
        new Entry("K-3", "KCl + AgNO3 -> AgCl + KNO3", "Stir", "AgCl@Beaker", "Kết tủa AgCl"),
        new Entry("K-4", "2KNO3 -> 2KNO2 + O2", "Heat", "KNO2@Beaker", "KNO2"),
        new Entry("K-5", "2KCl -> 2K + Cl2", "Heat|Electricity", "Cl2@SampleGasBottle,K@SampleDish", "Cl2 + K"),
        new Entry("Na-1", "2 Na + 2H2O -> 2NaOH + H2", "Stir", "NaOH@Beaker", "NaOH"),
        new Entry("Na-2", "2NaOH + CuSO4 -> Cu(OH)2 + Na2SO4", "Stir", "Cu(OH)2@Beaker", "Cu(OH)2 kết tủa xanh"),
        new Entry("Na-3", "3NaOH + FeCl3 -> Fe(OH)3 + 3NaCl", "Stir", "Fe(OH)3@Beaker", "Fe(OH)3"),
        new Entry("Na-4", "4Na + O2 -> 2Na2O", "Heat", "Na2O@Beaker", "Màu vàng nhạt"),
        new Entry("Na-5", "2NaCl -> 2Na + Cl2", "Heat|Electricity", "Na@SampleDish,Cl2@SampleGasBottle", "Na + Cl"),
        new Entry("Mg-1", "Mg + 2HCl -> MgCl2 + H2", "Stir", "MgCl2@Beaker", "MgCl2"),
        new Entry("Mg-2", "MgSO4 + 2NaOH -> Mg(OH)2 + Na2SO4", "Stir", "Mg(OH)2@Beaker", "Mg(OH)2"),
        new Entry("Mg-3", "Mg(OH)2 -> MgO +H2O", "Heat", "MgO@Beaker", "MgO"),
        new Entry("Mg-4", "MgO +H2SO4 -> MgSO4 +H2O", "Stir", "MgSO4@Beaker", "Dd trong suốt MgSO4"),
        new Entry("Mg-5", "MgCl2 -> Mg + Cl2", "Heat|Electricity", "Mg@SampleDish", "Mg"),
        new Entry("Zn-1", "Zn + CuSO4 -> ZnSO4 + Cu", "Stir", "ZnSO4@Beaker", "Từ dung dịch xanh lam thành ZnSO4 ko màu"),
        new Entry("Zn-2", "Zn + 2AgNO3 -> Zn(NO3)2 +2Ag", "Stir", "Ag@Beaker", "Dd ko màu sang màu xám đục do có Ag"),
        new Entry("Zn-3", "ZnSO4 + 2NaOH -> Zn(OH)2 + Na2SO4", "Stir", "Zn(OH)2@Beaker", "Kết tủa ZN(OH)2"),
        new Entry("Zn-4", "Zn(OH)2 -> ZnO + H2O", "Heat", "ZnO@Beaker", "ZnO"),
        new Entry("Zn-5", "2ZnSO4 + 2H2O -> 2Zn + O2 + 2H2SO4", "Electricity", "Zn@SampleDish,O2@SampleGasBottle", "Zn + O2"),
        new Entry("Au-1", "Au + 4HCl + HNO3 -> HAuCl4 + NO + 2H2O", "Stir", "HAuCl4@Beaker", "HAuCl4 màu cam"),
        new Entry("Au-2", "2AuCl3 + 3Zn -> 3ZnCl2 + 2Au", "Stir", "Au@Beaker", "Màu vàng thành ko màu, thu Au"),
        new Entry("Au-3", "AuCl3 + 3NaOH -> Au(OH)3 + 3NaCl", "Stir", "Au(OH)3@Beaker", "Dd màu cam thành màu vàng nâu"),
        new Entry("Au-4", "2AuCl3 -> 2Au + 3Cl2", "Heat", "Au@Beaker", "Au"),
        new Entry("Au-5", "2AuCl3 -> 2Au + 3Cl2", "Electricity", "Au@SampleDish,Cl2@SampleGasBottle", "Au + Cl2"),
    };

    // Only absent substances are created. Existing assets and GUIDs are preserved.
    private sealed class CompoundSpec
    {
        public string Formula, Name; public float Mass; public bool Solid, Gas, Colorless; public Color Color;
        public CompoundSpec(string f, string n, float mass, bool solid, bool gas, bool colorless, Color color)
        { Formula=f; Name=n; Mass=mass; Solid=solid; Gas=gas; Colorless=colorless; Color=color; }
    }
    private static Color C(float r,float g,float b) => new Color(r,g,b,1);
    private static readonly CompoundSpec[] Missing = {
        new CompoundSpec("NaAlO2","Natri aluminat",81.97f,false,false,true,Color.white),
        new CompoundSpec("Al(OH)3","Nhôm hiđroxit",78f,true,false,false,Color.white),
        new CompoundSpec("Fe(OH)2","Sắt (II) hiđroxit",89.86f,true,false,false,C(.55f,.75f,.5f)),
        new CompoundSpec("Ag2O","Bạc oxit",231.74f,true,false,false,C(.35f,.22f,.16f)),
        new CompoundSpec("Na2O","Natri oxit",61.98f,true,false,false,C(.95f,.93f,.68f)),
        new CompoundSpec("Zn(NO3)2","Kẽm nitrat",189.39f,false,false,true,Color.white),
        new CompoundSpec("Zn(OH)2","Kẽm hiđroxit",99.38f,true,false,false,Color.white),
        new CompoundSpec("HAuCl4","Axit cloroauric",339.79f,false,false,false,C(1f,.5f,.05f)),
        new CompoundSpec("AuCl3","Vàng (III) clorua",303.33f,false,false,false,C(.95f,.65f,.08f)),
        new CompoundSpec("Au(OH)3","Vàng (III) hiđroxit",247.99f,true,false,false,C(.65f,.44f,.16f)),
        new CompoundSpec("NO","Nitơ monoxit",30.01f,false,true,true,Color.white),
        new CompoundSpec("Al2(SO4)3","Nhôm sunfat",342.15f,false,false,true,Color.white)
    };


    private const int DocumentCurriculumVersion = 1;
    public bool HasDocumentCurriculum => documentCurriculumVersion == DocumentCurriculumVersion && MissionCount == Entries.Length;

    // One-click setup: create missing assets, replace the old generated mission list,
    // preserve the existing UI and physical submission table.
    public void EditorImportDocumentMissions()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorUtility.IsPersistent(this)) return;
        try
        {
            ImportDocumentMissions();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
            EditorUtility.DisplayDialog("Không thể tạo nhiệm vụ", exception.Message, "OK");
        }
    }

    private void ImportDocumentMissions()
    {
        var db = database != null ? database : ReactionDatabase.Load();
        if (db == null) throw new InvalidOperationException("Không tìm thấy Assets/Resources/ReactionDatabase.asset.");
        foreach (string folder in new[] { "Assets/Elements", "Assets/Compounds", "Assets/Reactions" })
            if (!AssetDatabase.IsValidFolder(folder)) throw new InvalidOperationException("Thiếu thư mục: " + folder);
        var substances = new Dictionary<string, SubstanceData>(StringComparer.Ordinal);
        foreach (string folder in new[] { "Assets/Elements", "Assets/Compounds" })
        foreach (string guid in AssetDatabase.FindAssets(folder.EndsWith("Elements") ? "t:ElementData" : "t:CompoundData", new[] { folder }))
        {
            var substance = AssetDatabase.LoadAssetAtPath<SubstanceData>(AssetDatabase.GUIDToAssetPath(guid));
            if (substance != null && !string.IsNullOrWhiteSpace(substance.Formula) && !substances.ContainsKey(substance.Formula))
                substances.Add(substance.Formula, substance);
        }
        // Validate the full document before creating any assets.
        var allRecipes = Entries.SelectMany(e => e.Stages).ToArray();
        var needed = allRecipes.SelectMany(r => r.Reactants.Keys.Concat(r.Products.Keys)).Distinct().ToArray();
        var missing = needed.Where(f => !substances.ContainsKey(f) && !Missing.Any(spec => spec.Formula == f)).ToArray();
        if (missing.Length > 0) throw new InvalidOperationException("Thiếu dữ liệu chất: " + string.Join(", ", missing));
        foreach (var entry in Entries)
        foreach (var target in entry.Targets)
        {
            if (!entry.Stages.Last().Products.ContainsKey(target.Formula))
                throw new InvalidOperationException(entry.Id + ": sản phẩm không nằm trong phương trình cuối: " + target.Formula);
            if (!Enum.TryParse<SubmissionType>(target.Container, out _))
                throw new InvalidOperationException(entry.Id + ": dụng cụ không hợp lệ: " + target.Container);
        }
        int createdCompounds = 0, createdReactions = 0, reusedReactions = 0;
        foreach (var spec in Missing)
        {
            if (substances.ContainsKey(spec.Formula) || !needed.Contains(spec.Formula)) continue;
            var asset = ScriptableObject.CreateInstance<CompoundData>();
            asset.formula = spec.Formula;
            asset.vietnameseName = spec.Name;
            asset.englishName = spec.Name;
            asset.molarMass = spec.Mass;
            asset.isSolid = spec.Solid;
            asset.isGas = spec.Gas;
            asset.isColorless = spec.Colorless;
            asset.color = spec.Color;
            AssetDatabase.CreateAsset(asset, AssetDatabase.GenerateUniqueAssetPath("Assets/Compounds/" + spec.Formula + ".asset"));
            substances.Add(spec.Formula, asset);
            createdCompounds++;
        }
        var known = (db.reactions ?? new List<ReactionData>())
            .Concat(AssetDatabase.FindAssets("t:ReactionData", new[] { "Assets/Reactions" })
                .Select(g => AssetDatabase.LoadAssetAtPath<ReactionData>(AssetDatabase.GUIDToAssetPath(g))))
            .Where(r => r != null).Distinct().ToList();
        Undo.RecordObject(db, "Import document reactions");
        if (db.reactions == null) db.reactions = new List<ReactionData>();
        var configured = new List<Mission>(Entries.Length);
        foreach (var entry in Entries)
        {
            var stages = new List<ReactionData>();
            foreach (var recipe in entry.Stages)
            {
                ReactionData reaction = known.FirstOrDefault(r => recipe.SameEquation(r) && r.conditions == recipe.Condition);
                if (reaction == null && recipe.Condition == ReactionCondition.Stir)
                {
                    reaction = known.FirstOrDefault(r => recipe.SameEquation(r) && r.conditions == ReactionCondition.None);
                    if (reaction != null)
                    {
                        Undo.RecordObject(reaction, "Require stirring");
                        reaction.conditions = ReactionCondition.Stir;
                        EditorUtility.SetDirty(reaction);
                    }
                }
                if (reaction == null)
                {
                    reaction = ScriptableObject.CreateInstance<ReactionData>();
                    reaction.conditions = recipe.Condition;
                    reaction.reactants = recipe.Reactants.Select(kv => new SubstanceData.Amount { substance = substances[kv.Key], count = kv.Value }).ToList();
                    reaction.products = recipe.Products.Select(kv => new SubstanceData.Amount { substance = substances[kv.Key], count = kv.Value }).ToList();
                    reaction.description = "Mô phỏng giáo dục: " + recipe.Equation;
                    string assetName = "DOC_" + entry.Id + "_" + (stages.Count + 1);
                    AssetDatabase.CreateAsset(reaction, AssetDatabase.GenerateUniqueAssetPath("Assets/Reactions/" + assetName + ".asset"));
                    known.Add(reaction);
                    createdReactions++;
                }
                else reusedReactions++;
                if (!db.reactions.Contains(reaction)) db.reactions.Add(reaction);
                stages.Add(reaction);
            }
            var finalReaction = stages[stages.Count - 1];
            var mission = new Mission { id = entry.Id, difficulty = entry.Id.StartsWith("T-") ? "Hướng dẫn" : "", observation = entry.Observation };
            // One objective per beaker, separate objectives for separate collection containers.
            foreach (var group in entry.Targets.GroupBy(t => t.Container))
            {
                var objective = new Objective
                {
                    reaction = finalReaction,
                    previousReaction = stages.Count > 1 ? stages[stages.Count - 2] : null,
                    submissionType = (SubmissionType)Enum.Parse(typeof(SubmissionType), group.Key),
                    requiredProducts = group.Select(t => finalReaction.products.First(p => p.substance.Formula == t.Formula).substance).ToList(),
                    minimumAmount = .01f,
                    hideFirstReactant = false,
                    hideOtherReactants = false,
                    hidePreparation = false
                };
                mission.objectives.Add(objective);
            }
            configured.Add(mission);
        }
        Undo.RecordObject(this, "Import 51 document missions");
        database = db;
        reactionMissions = configured;
        documentCurriculumVersion = DocumentCurriculumVersion;
        EnsureIds();
        // Link an existing table automatically only when exactly one is present.
        if (submissionTable == null)
        {
            var tables = gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<MissionSubmitTable>(true)).ToArray();
            if (tables.Length == 1) submissionTable = tables[0];
            else Debug.LogWarning("[MissionBoard] Không thể tự chọn bàn nộp: tìm thấy " + tables.Length + " bàn.", this);
        }
        if (submissionTable != null)
        {
            EditorLinkTable();
            PrefabUtility.RecordPrefabInstancePropertyModifications(submissionTable);
            EditorSceneManager.MarkSceneDirty(submissionTable.gameObject.scene);
        }
        if (boardText != null)
        {
            Undo.RecordObject(boardText, "Update document mission preview");
            boardText.text = FormatMission(0, false);
            EditorUtility.SetDirty(boardText);
            PrefabUtility.RecordPrefabInstancePropertyModifications(boardText);
        }
        EditorUtility.SetDirty(db);
        EditorUtility.SetDirty(this);
        PrefabUtility.RecordPrefabInstancePropertyModifications(this);
        EditorSceneManager.MarkSceneDirty(gameObject.scene);
        AssetDatabase.SaveAssets();
        // Report unavailable reagent bottles without cloning or moving scene objects.
        var bottleFormulas = new HashSet<string>(StringComparer.Ordinal);
        foreach (var bottle in gameObject.scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BottleController>(true)))
        {
            var property = new SerializedObject(bottle).FindProperty("substanceData");
            var substance = property == null ? null : property.objectReferenceValue as SubstanceData;
            if (substance != null) bottleFormulas.Add(substance.Formula);
        }
        var absent = Entries.SelectMany(e => e.Stages.First().Reactants.Keys).Distinct().Where(f => !bottleFormulas.Contains(f)).OrderBy(f => f).ToArray();
        if (absent.Length > 0)
            Debug.LogWarning("[MissionBoard] Kiểm tra nguồn chất (không thấy chai trong scene): " + string.Join(", ", absent), this);
        Debug.Log($"[MissionBoard] {MissionCount} nhiệm vụ (6 hướng dẫn + 45 bài); {createdCompounds} chất mới; {createdReactions} phản ứng mới; {reusedReactions} lượt dùng lại phản ứng. Lưu scene (Ctrl+S).", this);
    }

    public bool HasGeneratedBoard=>generatedCanvas!=null;
    public void EditorAppend()=>EditorImportDocumentMissions();
    public void EditorPreview(int index){if(!Application.isPlaying&&boardText!=null){Undo.RecordObject(boardText,"Xem trước nhiệm vụ");boardText.text=FormatMission(index,false);EditorUtility.SetDirty(boardText);}}
    public void EditorLinkTable(){if(submissionTable==null)return;Undo.RecordObject(submissionTable,"Liên kết bảng nhiệm vụ");submissionTable.SetBoard(this);EditorUtility.SetDirty(submissionTable);}
    public void EditorTestComplete(){Debug.LogWarning("[MissionBoard] Đã tắt chức năng bỏ qua kiểm tra.",this);}
    public void EditorBuildBoard()
    {
        if(Application.isPlaying||EditorUtility.IsPersistent(this))return;
        if(!HasDocumentCurriculum)
        {
            EditorImportDocumentMissions();
            if(!HasDocumentCurriculum) return;
        }
        TMP_FontAsset font=fontOverride!=null?fontOverride:(TMP_Settings.instance!=null?TMP_Settings.defaultFontAsset:null);
        if(font==null){EditorUtility.DisplayDialog("Thiếu phông chữ TextMeshPro","Nhập TMP Essential Resources (Window > TextMeshPro), hoặc chọn Font Override hỗ trợ tiếng Việt rồi tạo lại bảng.","OK");return;}
        EnsureIds();
        Vector3 normal,up;
        switch(face){case BoardFace.PositiveZ:normal=Vector3.forward;up=Vector3.up;break;case BoardFace.NegativeX:normal=Vector3.left;up=Vector3.up;break;case BoardFace.PositiveX:normal=Vector3.right;up=Vector3.up;break;case BoardFace.PositiveY:normal=Vector3.up;up=Vector3.forward;break;case BoardFace.NegativeY:normal=Vector3.down;up=Vector3.forward;break;default:normal=Vector3.back;up=Vector3.up;break;}
        Quaternion rotation=Quaternion.LookRotation(-normal,up);
        Vector3 right=rotation*Vector3.right,vertical=rotation*Vector3.up;
        Vector3 min=new Vector3(float.PositiveInfinity,float.PositiveInfinity,float.PositiveInfinity),max=-min;
        bool found=false;
        foreach(MeshFilter filter in GetComponentsInChildren<MeshFilter>(true))
        {
            if(filter.sharedMesh==null||(generatedCanvas!=null&&filter.transform.IsChildOf(generatedCanvas.transform)))continue;
            Bounds b=filter.sharedMesh.bounds;
            for(int i=0;i<8;i++){Vector3 corner=b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));Vector3 local=transform.InverseTransformPoint(filter.transform.TransformPoint(corner));Vector3 projected=new Vector3(Vector3.Dot(local,right),Vector3.Dot(local,vertical),Vector3.Dot(local,normal));min=Vector3.Min(min,projected);max=Vector3.Max(max,projected);found=true;}
        }
        foreach(SpriteRenderer sprite in GetComponentsInChildren<SpriteRenderer>(true))
        {
            if(sprite.sprite==null||(generatedCanvas!=null&&sprite.transform.IsChildOf(generatedCanvas.transform)))continue;
            Bounds b=sprite.localBounds;
            for(int i=0;i<8;i++){Vector3 corner=b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));Vector3 local=transform.InverseTransformPoint(sprite.transform.TransformPoint(corner));Vector3 projected=new Vector3(Vector3.Dot(local,right),Vector3.Dot(local,vertical),Vector3.Dot(local,normal));min=Vector3.Min(min,projected);max=Vector3.Max(max,projected);found=true;}
        }
        if(!found){min=new Vector3(-fallbackSize.x/2,-fallbackSize.y/2,0);max=new Vector3(fallbackSize.x/2,fallbackSize.y/2,0);}
        float sx=transform.TransformVector(right).magnitude,sy=transform.TransformVector(vertical).magnitude,sz=transform.TransformVector(normal).magnitude;
        if(Mathf.Min(sx,sy,sz)<.000001f){Debug.LogError("Bảng có trục tỷ lệ bằng 0.",this);return;}
        float width=Mathf.Max(.01f,(max.x-min.x)*widthFit*sx),height=Mathf.Max(.01f,(max.y-min.y)*heightFit*sy);
        Vector3 pos=right*((min.x+max.x)/2+faceOffset.x)+vertical*((min.y+max.y)/2+faceOffset.y)+normal*(max.z+surfaceOffset/sz);
        Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Tạo bảng nhiệm vụ");Undo.RecordObject(this,"Tạo bảng nhiệm vụ");
        if(generatedCanvas!=null)Undo.DestroyObjectImmediate(generatedCanvas.gameObject);else{Transform old=transform.Find("Mission Board UI");if(old!=null&&old.GetComponent<Canvas>()!=null)Undo.DestroyObjectImmediate(old.gameObject);}
        RectTransform root=CreateRect("Mission Board UI",transform);root.localPosition=pos;root.localRotation=rotation;float unit=width/1000f;root.localScale=new Vector3(unit/sx,unit/sy,unit/sz);root.sizeDelta=new Vector2(1000f,1000f*height/width);
        generatedCanvas=Undo.AddComponent<Canvas>(root.gameObject);generatedCanvas.renderMode=RenderMode.WorldSpace;generatedCanvas.worldCamera=playerCamera!=null?playerCamera:Camera.main;
        generatedRaycaster=Undo.AddComponent<GraphicRaycaster>(root.gameObject);generatedRaycaster.blockingObjects=GraphicRaycaster.BlockingObjects.ThreeD;generatedRaycaster.blockingMask=obstructionLayers;
        RectTransform bg=CreateRect("Board Surface",root);Anchor(bg,Vector2.zero,Vector2.one);Image bgImage=Undo.AddComponent<Image>(bg.gameObject);bgImage.color=panelColor;bgImage.raycastTarget=false;
        RectTransform viewport=CreateRect("Mission Viewport",root);Anchor(viewport,new Vector2(.13f,.08f),new Vector2(.87f,.92f));Undo.AddComponent<RectMask2D>(viewport.gameObject);
        slideContent=CreateRect("Slide Content",viewport);Anchor(slideContent,Vector2.zero,Vector2.one);boardText=CreateText("Mission Text",slideContent,font,inkColor,64,true);boardText.text=FormatMission(0,false);
        float buttonWidth=Mathf.Min(.105f,.24f*height/width);
        leftButton=CreateButton("Previous Mission",root,font,"<",new Vector2(.025f,.38f),new Vector2(.025f+buttonWidth,.62f),false);
        rightButton=CreateButton("Next Mission",root,font,">",new Vector2(.975f-buttonWidth,.38f),new Vector2(.975f,.62f),false);
        hiddenResetButton=CreateButton("Hidden Reset",root,font,visibleResetScrew?"-":"",new Vector2(.945f,.91f),new Vector2(.985f,.985f),true);hiddenResetButton.interactable=enableHiddenReset;
        EnsureEventSystem();EditorUtility.SetDirty(this);PrefabUtility.RecordPrefabInstancePropertyModifications(this);EditorSceneManager.MarkSceneDirty(gameObject.scene);Undo.CollapseUndoOperations(group);
    }
    private RectTransform CreateRect(string name,Transform parent)
    {
        GameObject go=new GameObject(name,typeof(RectTransform));Undo.RegisterCreatedObjectUndo(go,"Create "+name);Undo.SetTransformParent(go.transform,parent,"Parent "+name);go.layer=gameObject.layer;RectTransform rt=(RectTransform)go.transform;rt.localScale=Vector3.one;rt.localRotation=Quaternion.identity;rt.localPosition=Vector3.zero;return rt;
    }
    private static void Anchor(RectTransform rt,Vector2 min,Vector2 max){rt.anchorMin=min;rt.anchorMax=max;rt.pivot=new Vector2(.5f,.5f);rt.offsetMin=Vector2.zero;rt.offsetMax=Vector2.zero;}
    private static TextMeshProUGUI CreateText(string name,RectTransform parent,TMP_FontAsset font,Color color,float maxSize,bool rich)
    {
        GameObject go=new GameObject(name,typeof(RectTransform));Undo.RegisterCreatedObjectUndo(go,"Create "+name);Undo.SetTransformParent(go.transform,parent,"Parent "+name);go.layer=parent.gameObject.layer;RectTransform rt=(RectTransform)go.transform;rt.localScale=Vector3.one;rt.localRotation=Quaternion.identity;rt.localPosition=Vector3.zero;Anchor(rt,Vector2.zero,Vector2.one);TextMeshProUGUI t=Undo.AddComponent<TextMeshProUGUI>(go);t.font=font;t.color=color;t.alignment=TextAlignmentOptions.Center;t.enableAutoSizing=true;t.fontSizeMin=6;t.fontSizeMax=maxSize;t.fontSize=maxSize;t.richText=rich;t.raycastTarget=false;return t;
    }
    private Button CreateButton(string name,RectTransform root,TMP_FontAsset font,string label,Vector2 min,Vector2 max,bool reset)
    {
        RectTransform rt=CreateRect(name,root);Anchor(rt,min,max);Image image=Undo.AddComponent<Image>(rt.gameObject);image.color=reset?(visibleResetScrew?new Color(.52f,.53f,.46f,.5f):Color.clear):new Color(.9f,.9f,.8f,.18f);Button button=Undo.AddComponent<Button>(rt.gameObject);button.targetGraphic=image;button.transition=reset?Selectable.Transition.None:Selectable.Transition.ColorTint;Navigation nav=button.navigation;nav.mode=Navigation.Mode.None;button.navigation=nav;TextMeshProUGUI text=CreateText("Symbol",rt,font,inkColor,reset?25:64,false);text.text=label;return button;
    }
    private void EnsureEventSystem()
    {
        foreach(GameObject root in gameObject.scene.GetRootGameObjects())if(root.GetComponentInChildren<EventSystem>(true)!=null)return;
        if(UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage()!=null)return;
        GameObject go=new GameObject("Mission Board EventSystem");Undo.RegisterCreatedObjectUndo(go,"Create EventSystem");if(go.scene!=gameObject.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,gameObject.scene);Undo.AddComponent<EventSystem>(go);
#if ENABLE_INPUT_SYSTEM
        var module=Undo.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>(go);if(module.actionsAsset==null)module.AssignDefaultActions();
#elif ENABLE_LEGACY_INPUT_MANAGER
        Undo.AddComponent<StandaloneInputModule>(go);
#endif
    }
#endif
}
#if UNITY_EDITOR
[CustomEditor(typeof(MissionBoard))]
public sealed class MissionBoardInspector:Editor
{
    private int preview;
    public override void OnInspectorGUI()
    {
        var b=(MissionBoard)target;
        EditorGUILayout.HelpBox("Nhập tự động 6 hướng dẫn và 45 nhiệm vụ từ tài liệu. Không cần nhập từng mục.",MessageType.Info);
        if(!Application.isPlaying)
        {
            if(GUILayout.Button(b.HasDocumentCurriculum ? "Cập nhật 51 nhiệm vụ từ tài liệu" : "Tự động tạo 51 nhiệm vụ (Ptrinh)",GUILayout.Height(36)))
            {
                b.EditorImportDocumentMissions();
                if(b.HasDocumentCurriculum&&!b.HasGeneratedBoard)b.EditorBuildBoard();
                preview=0;
            }
            EditorGUILayout.LabelField("Nhiệm vụ đã thiết lập", b.MissionCount.ToString() + "/51");
        }
        DrawDefaultInspector();
        if(!Application.isPlaying)
        {
            if(GUILayout.Button(b.HasGeneratedBoard?"Tạo lại bảng nhiệm vụ":"Tạo bảng nhiệm vụ",GUILayout.Height(32)))b.EditorBuildBoard();
            if(GUILayout.Button("Liên kết bàn nộp sản phẩm đã chọn"))b.EditorLinkTable();
            if(b.HasGeneratedBoard&&b.MissionCount>0){int next=EditorGUILayout.IntSlider("Xem trước nhiệm vụ",Mathf.Clamp(preview+1,1,b.MissionCount),1,b.MissionCount)-1;if(next!=preview){preview=next;b.EditorPreview(preview);}if(GUILayout.Button("Cập nhật bản xem trước"))b.EditorPreview(preview);}
        }
        else
        {
            EditorGUILayout.LabelField("Chương",b.CurrentChapterName);
            if(GUILayout.Button("Chọn chương"))b.ShowChapterMenu();
            EditorGUILayout.LabelField("Nhiệm vụ hiện tại",b.IsChoosingChapter?"—":(b.CurrentMissionIndex+1).ToString());EditorGUILayout.LabelField("Đã nộp",b.CurrentProgress+"/"+b.CurrentObjectiveCount);EditorGUILayout.HelpBox(b.SubmissionFeedback,MessageType.Info);
            if(GUILayout.Button("Trước"))b.PreviousMission();if(GUILayout.Button("Tiếp theo"))b.NextMission();if(GUILayout.Button("Đặt lại tiến độ đã lưu")&&EditorUtility.DisplayDialog("Đặt lại nhiệm vụ?","Xóa tiến độ nhiệm vụ của bảng này?","Đặt lại","Hủy"))b.ResetSavedProgress();
        }
    }
    [MenuItem("GameObject/Chemistry Classroom/Generate Mission Board",false,10)]
    private static void Build(){var go=Selection.activeGameObject;if(go==null)return;var b=go.GetComponent<MissionBoard>()??Undo.AddComponent<MissionBoard>(go);b.EditorBuildBoard();}
    [MenuItem("GameObject/Chemistry Classroom/Generate Mission Board",true)]
    private static bool CanBuild()=>Selection.activeGameObject!=null&&!Application.isPlaying;
}
#endif
