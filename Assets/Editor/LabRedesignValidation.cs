using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using TMPro;

public static partial class LabRedesignTools
{
    static partial void InitializeTests(){ EditorApplication.update+=TestTick; Application.logMessageReceived+=CaptureTestLog; }
    static partial void RunTestCommand(string command)
    {
        if(command=="decorate_finish")FinishDecoration();
        else if(command=="decorate")DecorateRooms();
        else if(command=="restore_look")RestoreOriginalLook();
        else if(command=="restore_tables")RestoreOriginalTables();
        else if(command=="finish")FinishVisuals();
        else if(command=="tune")Tune();
        else if(command=="playtest"){
            if(EditorApplication.isPlaying)throw new Exception("Already playing");
            SessionState.SetBool("LabTest",true);File.WriteAllText(Work+"/playtest.txt","Starting real Play Mode test\n");EditorApplication.isPlaying=true;
        }
        else if(command=="geometry")GeometryCheck();
    }
    static void Tune()
    {
        Materials();
        var active=SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).Where(t=>t.gameObject.activeInHierarchy).ToArray();
        foreach(var t in active){var l=t.GetComponent<Light>();if(l&&l.enabled)l.intensity=32;}
        // Replace saturated inherited liquid materials on new display props only.
        var liquids=new[]{Mat("Liquid_Soft_Cyan",new Color(.12f,.48f,.57f),.35f),Mat("Liquid_Soft_Amber",new Color(.68f,.42f,.14f),.35f),Mat("Liquid_Soft_Sage",new Color(.3f,.55f,.44f),.35f)};
        foreach(var r in Find("Lab_Equipment").GetComponentsInChildren<Renderer>(true)){
            var mats=r.sharedMaterials;for(int i=0;i<mats.Length;i++)if(mats[i]&&mats[i].name.StartsWith("Liquid"))mats[i]=liquids[Mathf.Abs(r.transform.position.x<0?0:1)%3];r.sharedMaterials=mats;
        }
        var scales=new Dictionary<string,float>{{"Lab_Title",.52f},{"Lab_Subtitle",.21f},{"Lab_Instructions",.17f},{"Storage_Direction",.15f},{"Storage_Rules_Title",.22f},{"Storage_Rules_Text",.15f},{"PPE",.19f},{"Wash_Label",.18f},{"Shelf_Label",.2f},{"Hood_Label",.18f},{"Inspection_Label",.12f}};
        foreach(var t in active){if(scales.TryGetValue(t.name,out float scale))t.localScale=Vector3.one*scale;if(t.name=="Category")t.localScale=Vector3.one*.145f;if(t.name=="Formula")t.localScale=Vector3.one*.055f;}
        var first=Find("Furniture/Storage_Cabinets/Chemical_Cabinet_01");var heights=ShelfHeights(first);
        for(int i=1;i<=3;i++){
            var contents=Find("Chemicals/Storage_Group_0"+i);var trays=contents.GetComponentsInChildren<Transform>().Where(t=>t.name.StartsWith("Secondary_Tray_")).OrderBy(t=>t.name).ToArray();
            var bottles=contents.GetComponentsInChildren<LabReagentDisplay>();
            for(int level=0;level<3;level++){
                float old=trays[level].position.y;float y=heights[level]+.018f;float delta=y-old;trays[level].position+=Vector3.up*delta;
                var nearest=bottles.OrderBy(b=>Mathf.Abs(b.transform.position.y-(old+.025f))).Take(3).ToArray();foreach(var bottle in nearest)bottle.transform.position+=Vector3.up*(delta-.007f);
            }
            foreach(var c in Find("Furniture/Storage_Cabinets/Chemical_Cabinet_0"+i).GetComponentsInChildren<DoorController>()){
                var so=new SerializedObject(c);so.FindProperty("openAngle").floatValue=c.name.Contains("Left")?100:-100;so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        foreach(var bottle in Find("Chemicals/Storage_Group_03").GetComponentsInChildren<LabReagentDisplay>())if(bottle.formula=="H2O"){
            bottle.formula="Al2O3";bottle.name="Reagent_Al2O3";bottle.substance=AssetDatabase.FindAssets("t:CompoundData",new[]{"Assets/Compounds"}).Select(g=>AssetDatabase.LoadAssetAtPath<CompoundData>(AssetDatabase.GUIDToAssetPath(g))).First(d=>d.formula=="Al2O3");bottle.GetComponentInChildren<TextMeshPro>().text="Al2O3";
        }
        Find("Chemicals/Storage_Group_03/Category").GetComponent<TextMeshPro>().text="03 / DRY OXIDES";
        // Make the infill a clean continuous interior ceiling; keep original roof tiles disabled as backup.
        var roofs=Find("Environment/Shared_Structure/Ceilings");if(roofs)roofs.SetActive(false);
        var ceiling=Find("Environment/Shared_Structure/Ceiling_Infill");ceiling.transform.position=new Vector3(0,-.12f,0);
        DynamicGI.UpdateEnvironment();Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());EditorSceneManager.SaveScene(SceneManager.GetActiveScene());AssetDatabase.SaveAssets();
        Audit();Validate();GeometryCheck();RenderViews();
    }
    static void GeometryCheck()
    {
        Physics.SyncTransforms();var lines=new List<string>();
        var stations=Find("Furniture/Lab_Tables").transform.Cast<Transform>().Where(t=>t.name.StartsWith("Station_")).ToArray();
        lines.Add("Lab stations: "+stations.Length);
        foreach(var t in stations){var b=BoundsOf(t.gameObject);lines.Add(t.name+" bounds center="+b.center+" size="+b.size);}
        var cabinets=Find("Furniture/Storage_Cabinets").transform.Cast<Transform>().ToArray();lines.Add("Storage cabinets: "+cabinets.Length);
        foreach(var t in cabinets){var b=BoundsOf(t.gameObject);lines.Add(t.name+" bounds min="+b.min+" max="+b.max);}
        // Interior walkway capsule tests, starting above the floor plane.
        foreach(var p in Route){var hits=Physics.OverlapCapsule(new Vector3(p.x,.65f,p.z),new Vector3(p.x,1.65f,p.z),.45f,~0,QueryTriggerInteraction.Ignore).Where(c=>!c.GetComponentInParent<CharacterController>()).ToArray();lines.Add("Clearance "+p+": "+(hits.Length==0?"PASS":string.Join(",",hits.Select(c=>PathOf(c.transform)))));}
        File.WriteAllLines(Work+"/geometry.txt",lines);
    }
    static readonly Vector3[] Route={new Vector3(-2.2f,0,10.2f),new Vector3(-2.2f,0,14.5f),new Vector3(-8.5f,0,14.5f),new Vector3(-8.5f,0,10.5f),new Vector3(-8.5f,0,5.6f),new Vector3(-2.48f,0,5.6f),new Vector3(-2.48f,0,2.3f),new Vector3(1.8f,0,2.3f),new Vector3(4.3f,0,2.3f),new Vector3(1.8f,0,1.9f)};
    static InputSettings.EditorInputBehaviorInPlayMode previousEditorInputBehavior;static bool previousRunInBackground;static InputSettings.BackgroundBehavior previousBackgroundBehavior;
    static double testStart,segmentStart,phaseStart;static int waypoint,phase;static Transform testPlayer;static Component inputs;static System.Reflection.FieldInfo moveField,lookField;static Quaternion[] closed;static DoorController[] cabinetDoors;
    static void CaptureTestLog(string message,string stack,LogType type)
    {
        if(SessionState.GetBool("LabTest",false)&&(type==LogType.Error||type==LogType.Exception||type==LogType.Assert))File.AppendAllText(Work+"/playtest.txt","RUNTIME ERROR: "+message+"\n");
    }
    static void TestTick()
    {
        if(!SessionState.GetBool("LabTest",false)||!EditorApplication.isPlaying||EditorApplication.isPaused)return;
        double now=EditorApplication.timeSinceStartup;
        try{
            if(testStart==0){previousRunInBackground=Application.runInBackground;Application.runInBackground=true;previousEditorInputBehavior=InputSystem.settings.editorInputBehaviorInPlayMode;InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;previousBackgroundBehavior=InputSystem.settings.backgroundBehavior;InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;if(Keyboard.current!=null)InputSystem.EnableDevice(Keyboard.current);testStart=now;return;}if(now-testStart<2)return;
            if(!testPlayer){
                testPlayer=SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>()).First(t=>t.GetComponent<CharacterController>());
                inputs=testPlayer.GetComponents<Component>().First(c=>c.GetType().Name=="StarterAssetsInputs");moveField=inputs.GetType().GetField("move");lookField=inputs.GetType().GetField("look");segmentStart=now;
                File.AppendAllText(Work+"/playtest.txt","FPS start: "+testPlayer.position+"; Camera.main="+(Camera.main?Camera.main.name:"NONE")+"\n");
            }
            lookField.SetValue(inputs,Vector2.zero);
            if(phase==0){
                if(waypoint>=Route.Length){moveField.SetValue(inputs,Vector2.zero);phase=1;phaseStart=now;testPlayer.rotation=Quaternion.Euler(0,180,0);return;}
                Vector3 d=Route[waypoint]-testPlayer.position;d.y=0;
                if(d.magnitude<.2f){File.AppendAllText(Work+"/playtest.txt","WAYPOINT PASS "+waypoint+" at "+testPlayer.position+"\n");waypoint++;segmentStart=now;return;}
                if(now-segmentStart>15)throw new Exception("Movement blocked at waypoint "+waypoint+" position "+testPlayer.position);
                if(testPlayer.position.y<-.5f||testPlayer.position.y>1)throw new Exception("Invalid player floor height: "+testPlayer.position.y);
                testPlayer.rotation=Quaternion.LookRotation(d);moveField.SetValue(inputs,new Vector2(0,1));
            }else if(phase==1&&now-phaseStart>1){
                var cabinet=Find("Furniture/Storage_Cabinets/Chemical_Cabinet_03");File.AppendAllText(Work+"/playtest.txt","E test camera="+Camera.main.transform.position+" forward="+Camera.main.transform.forward+" target="+(cabinet.transform.position+Vector3.up)+" keyboard="+Keyboard.current.enabled+"\n");
                cabinetDoors=cabinet.GetComponentsInChildren<DoorController>();closed=cabinetDoors.Select(d=>d.transform.localRotation).ToArray();
                InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(Key.E));phase=2;phaseStart=now;
            }else if(phase==2&&now-phaseStart>.15){InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState());phase=3;phaseStart=now;}
            else if(phase==3&&now-phaseStart>1){
                var angles=cabinetDoors.Select((d,i)=>Quaternion.Angle(closed[i],d.transform.localRotation)).ToArray();File.AppendAllText(Work+"/playtest.txt","Cabinet E open angles: "+string.Join(",",angles)+"\n");if(angles.Any(a=>a<90))throw new Exception("Cabinet interaction failed");
                InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(Key.E));phase=4;phaseStart=now;
            }else if(phase==4&&now-phaseStart>.15){InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState());phase=5;phaseStart=now;}
            else if(phase==5&&now-phaseStart>1){
                var angles=cabinetDoors.Select((d,i)=>Quaternion.Angle(closed[i],d.transform.localRotation)).ToArray();if(angles.Any(a=>a>1))throw new Exception("Cabinet failed to close");
                File.AppendAllText(Work+"/playtest.txt","Cabinet E close PASS. Main door angle="+Find("Environment/Storage_Room/Doors/Door/Door_Low").transform.localEulerAngles+"\nALL PLAY TESTS PASSED\n");FinishTest();
            }
        }catch(Exception e){File.AppendAllText(Work+"/playtest.txt","FAIL: "+e.Message+"\n");FinishTest();}
    }
    static void FinishTest(){Application.runInBackground=previousRunInBackground;InputSystem.settings.backgroundBehavior=previousBackgroundBehavior;InputSystem.settings.editorInputBehaviorInPlayMode=previousEditorInputBehavior;if(inputs)moveField.SetValue(inputs,Vector2.zero);SessionState.SetBool("LabTest",false);EditorApplication.isPlaying=false;testStart=0;waypoint=0;phase=0;testPlayer=null;}
}
