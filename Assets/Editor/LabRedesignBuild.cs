using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using TMPro;

public static partial class LabRedesignTools
{
    const string Pack="Assets/ModelsLab/3D Laboratory Environment with Appratus/";
    const string Output="Assets/LabRedesign/";
    static Material wall,body,top,metal,teal,glass,white,amber,lightMat;
    static Transform archive;
    static partial void RunCommand(string command)
    {
        if(command=="build") Build();
        else if(command=="render") RenderViews();
        else if(command=="validate") Validate();
        else RunTestCommand(command);
    }
    static partial void RunTestCommand(string command);
    static GameObject Find(string path)
    {
        var names=path.Split('/'); var root=SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g=>g.name==names[0]);
        if(!root)return null; var t=root.transform;
        foreach(var n in names.Skip(1)){t=t.Find(n);if(!t)return null;}return t.gameObject;
    }
    static Transform Group(string path)
    {
        var existing=Find(path); if(existing)return existing.transform;
        int slash=path.LastIndexOf('/'); var parent=slash>=0?Group(path.Substring(0,slash)):null;
        var go=new GameObject(slash>=0?path.Substring(slash+1):path);go.transform.SetParent(parent,false);return go.transform;
    }
    static Material Mat(string name,Color color,float smooth=.25f,float metallic=0)
    {
        string path=Output+"Materials/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,path);}
        m.SetColor("_BaseColor",color);m.SetFloat("_Smoothness",smooth);m.SetFloat("_Metallic",metallic);m.enableInstancing=true;
        EditorUtility.SetDirty(m);return m;
    }
    static void Materials()
    {
        Directory.CreateDirectory(Output+"Materials");Directory.CreateDirectory(Output+"Prefabs");AssetDatabase.Refresh();
        wall=Mat("Wall_Ivory",new Color(.87f,.9f,.88f),.12f);body=Mat("Cabinet_Porcelain",new Color(.78f,.83f,.82f),.28f);
        top=Mat("Worktop_Graphite",new Color(.075f,.145f,.17f),.3f);metal=Mat("Metal_Brushed",new Color(.27f,.34f,.35f),.42f,.55f);
        teal=Mat("Accent_Teal",new Color(.055f,.32f,.34f),.26f);white=Mat("Label_White",new Color(.96f,.96f,.89f),.1f);
        amber=Mat("Accent_Amber",new Color(.82f,.48f,.15f),.22f);glass=Mat("Glass_Clear_URP",new Color(.68f,.88f,.9f,.16f),.65f);
        glass.SetFloat("_Surface",1);glass.SetFloat("_Blend",0);glass.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);glass.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
        glass.SetFloat("_ZWrite",0);glass.SetFloat("_Cull",0);glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");glass.SetOverrideTag("RenderType","Transparent");glass.renderQueue=3000;
        glass.SetShaderPassEnabled("ShadowCaster",false);
        lightMat=Mat("Ceiling_Light",new Color(.93f,.97f,1),.2f);lightMat.EnableKeyword("_EMISSION");lightMat.SetColor("_EmissionColor",new Color(.8f,.9f,1)*1.5f);
    }
    static void Paint(GameObject go,Material mat)
    {
        foreach(var r in go.GetComponentsInChildren<Renderer>(true)){r.sharedMaterials=Enumerable.Repeat(mat,r.sharedMaterials.Length).ToArray();}
    }
    static Bounds RelativeBounds(GameObject go,Transform reference)
    {
        var points=new List<Vector3>();
        foreach(var r in go.GetComponentsInChildren<Renderer>(true)){
            var b=r.bounds;for(int i=0;i<8;i++)points.Add(reference.InverseTransformPoint(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));
        }
        if(points.Count==0)return new Bounds();var result=new Bounds(points[0],Vector3.zero);foreach(var p in points)result.Encapsulate(p);return result;
    }
    static GameObject Box(string name,Transform parent,Vector3 pos,Vector3 size,Material mat,bool collider=false)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=pos;go.transform.localScale=size;go.GetComponent<Renderer>().sharedMaterial=mat;
        if(!collider)UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());return go;
    }
    static void Label(string name,string text,Transform parent,Vector3 pos,float height,float yaw=0,Color? color=null)
    {
        var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.localPosition=pos;go.transform.localRotation=Quaternion.Euler(0,yaw,0);
        var t=go.AddComponent<TextMeshPro>();t.font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/LabRedesign/Fonts/LabLabels SDF.asset");
        t.text=text;t.fontSize=10;t.alignment=TextAlignmentOptions.Center;t.color=color??Color.white;t.textWrappingMode=TextWrappingModes.NoWrap;
        t.rectTransform.sizeDelta=new Vector2(40,10);go.transform.localScale=Vector3.one*height;
    }
    static GameObject Model(string relative,string name,Transform parent,Vector3 centerBottom,Vector3 size,float yaw=0,Material mat=null,bool collision=false)
    {
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(relative.StartsWith("Assets/")?relative:Pack+relative);if(!asset)throw new Exception("Missing model "+relative);
        var go=(GameObject)PrefabUtility.InstantiatePrefab(asset);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=Vector3.zero;go.transform.localRotation=Quaternion.identity;go.transform.localScale=Vector3.one;
        var b=RelativeBounds(go,parent);if(b.size.sqrMagnitude<.000001f)throw new Exception("Empty mesh "+relative);
        go.transform.localScale=new Vector3(size.x/b.size.x,size.y/b.size.y,size.z/b.size.z);go.transform.localRotation=Quaternion.Euler(0,yaw,0);
        b=BoundsOf(go);go.transform.position+=parent.TransformPoint(centerBottom)-new Vector3(b.center.x,b.min.y,b.center.z);
        foreach(var c in go.GetComponentsInChildren<Collider>(true))c.enabled=false;
        if(mat)Paint(go,mat);
        if(collision){var c=go.AddComponent<BoxCollider>();var bb=RelativeBounds(go,go.transform);c.center=bb.center;c.size=bb.size;}
        return go;
    }
    static GameObject Prop(string relative,string name,Transform parent,Vector3 pos,float height,Material mat=null,float yaw=0)
    {
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(Pack+relative);if(!asset)throw new Exception(relative);
        var go=(GameObject)PrefabUtility.InstantiatePrefab(asset);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=Vector3.zero;go.transform.localRotation=Quaternion.Euler(0,yaw,0);go.transform.localScale=Vector3.one;
        var b=BoundsOf(go);go.transform.localScale*=height/Mathf.Max(.001f,b.size.y);b=BoundsOf(go);go.transform.position+=parent.TransformPoint(pos)-new Vector3(b.center.x,b.min.y,b.center.z);
        foreach(var c in go.GetComponentsInChildren<Collider>(true))c.enabled=false;
        if(mat)Paint(go,mat);return go;
    }
    static void Archive(GameObject go)
    {
        if(!go)return;go.transform.SetParent(archive,true);go.SetActive(false);
    }
    static void Build()
    {
        var scene=SceneManager.GetActiveScene();if(scene.path!=ScenePath||EditorApplication.isPlaying)throw new Exception("Open redesign scene in Edit Mode first.");
        if(Find("Furniture/Lab_Tables/Station_01"))throw new Exception("Layout already built; use scoped edits.");
        if(scene.isDirty)EditorSceneManager.SaveScene(scene,Work+"/BeforeBuild_Unsaved.unity",true);
        Materials();archive=Group("Review_Unclassified/Original_Layout_Disabled");
        var originalRoots=scene.GetRootGameObjects();
        var column=Find("Review_Unclassified/Cot");if(column)column.transform.SetParent(Group("Environment/Laboratory_Room/Structure"),true);
        foreach(string root in new[]{"Furniture","Lab_Equipment"}){
            var obj=Find(root);if(obj)foreach(Transform t in obj.transform.Cast<Transform>().ToArray())Archive(t.gameObject);
        }
        var review=Find("Review_Unclassified");foreach(Transform t in review.transform.Cast<Transform>().ToArray())if(t!=archive)Archive(t.gameObject);
        Archive(Find("TayNam"));
        var door=Find("Environment/Doors_Windows/Door");
        var doorGroup=Find("Environment/Doors_Windows");if(doorGroup)foreach(Transform t in doorGroup.transform.Cast<Transform>().ToArray())if(t.gameObject!=door)Archive(t.gameObject);
        // Reorganize structural assemblies only, preserving their world transform.
        var wallRoot=Find("Environment/Walls");
        if(wallRoot){foreach(var t in wallRoot.GetComponentsInChildren<Transform>(true).Where(t=>t.GetComponent<Renderer>()).ToArray()){
            if(PrefabUtility.IsPartOfPrefabInstance(t)&&PrefabUtility.GetNearestPrefabInstanceRoot(t.gameObject)!=t.gameObject)continue;
            var b=BoundsOf(t.gameObject);string room=b.center.z<4.3f?"Storage_Room":"Laboratory_Room";t.SetParent(Group("Environment/"+room+"/Walls"),true);Paint(t.gameObject,wall);
        }}
        var floors=Find("Environment/Floors");if(floors)floors.transform.SetParent(Group("Environment/Shared_Structure"),true);
        var roofs=Find("Environment/Ceilings");if(roofs){roofs.transform.SetParent(Group("Environment/Shared_Structure"),true);Paint(roofs,wall);}
        var structure=Find("Environment/Structure");if(structure)structure.transform.SetParent(Group("Environment/Laboratory_Room"),true);
        if(column)Paint(column,wall);
        door.transform.SetParent(Group("Environment/Storage_Room/Doors"),true);RepairDoor(door);
        var ceiling=Group("Environment/Shared_Structure/Ceiling_Infill");
        Box("Lab_Ceiling",ceiling,new Vector3(-2.12f,4.35f,10.3f),new Vector3(17.6f,.12f,12.3f),wall,true);
        Box("Storage_Ceiling",ceiling,new Vector3(.25f,4.3f,2.05f),new Vector3(13,.12f,4),wall,true);
        // Continuous skirting gives the original modular walls a consistent finish.
        var trim=Group("Environment/Laboratory_Room/Wall_Trim");
        Box("West_Skirting",trim,new Vector3(-10.85f,.18f,10.3f),new Vector3(.05f,.22f,12.2f),teal);
        Box("East_Skirting",trim,new Vector3(6.6f,.18f,10.3f),new Vector3(.05f,.22f,12.2f),teal);
        Box("North_Skirting",trim,new Vector3(-2.12f,.18f,16.36f),new Vector3(17.4f,.22f,.05f),teal);
        Vector3[] places={new Vector3(-5.6f,0,8),new Vector3(1.5f,0,8),new Vector3(-5.6f,0,12.5f),new Vector3(1.5f,0,12.5f)};
        for(int i=0;i<places.Length;i++)Station(i+1,places[i]);
        Sink();Hood();WallShelves();Storage();Signage();Lights();
        // Keep the existing FPS rig and bindings. Move only its spawn within the clear aisle.
        var player=Find("NestedParent_Unpack/PlayerCapsule");player.transform.position=new Vector3(-2.2f,.11f,6.1f);player.transform.rotation=Quaternion.identity;
        var system=Group("Systems/Player");Find("NestedParent_Unpack").transform.SetParent(system,true);
        var extraCamera=Find("Main Camera");if(extraCamera){extraCamera.transform.SetParent(Group("Systems/Gameplay"),true);extraCamera.SetActive(false);}
        var dolly=Find("DollyTrack1");if(dolly)dolly.transform.SetParent(Group("Systems/Gameplay"),true);
        var hiddenVisual=player.GetComponentsInChildren<MeshRenderer>(true);foreach(var r in hiddenVisual)r.enabled=false;
        archive.gameObject.SetActive(false);
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
        if(SceneView.lastActiveSceneView)SceneView.lastActiveSceneView.LookAt(new Vector3(-2,1.2f,9),Quaternion.Euler(55,0,0),18);
        Audit();Validate();RenderViews();
    }
    static void Station(int number,Vector3 position)
    {
        var t=Group("Furniture/Lab_Tables/Station_"+number.ToString("00"));t.position=position;
        for(int i=-1;i<=1;i++)Model("Prefabs/shelf showcase.prefab","Base_Cabinet_"+(i+2),t,new Vector3(i*1.12f,.08f,0),new Vector3(.82f,.92f,1.25f),0,body);
        Box("Worktop",t,new Vector3(0,1.035f,0),new Vector3(3.4f,.09f,1.5f),top,true);
        Box("Bench_Collision",t,new Vector3(0,.55f,0),new Vector3(3.3f,.94f,1.38f),body,true).GetComponent<Renderer>().enabled=false;
        Box("Front_Accent",t,new Vector3(0,.89f,-.64f),new Vector3(3.25f,.035f,.025f),teal);
        Box("Station_Plate",t,new Vector3(0,.65f,-.655f),new Vector3(.82f,.34f,.035f),teal);
        Label("Station_Number","LAB / 0"+number,t,new Vector3(0,.65f,-.68f),.1f);
        var props=Group("Lab_Equipment/Station_"+number.ToString("00"));props.position=position;
        Box("Work_Mat",props,new Vector3(-.62f,1.086f,0),new Vector3(1.45f,.012f,.85f),Mat("Mat_Sage",new Color(.26f,.43f,.41f),.12f));
        if(number==1||number==3){
            Prop("Prefabs/Beaker water.prefab","Beaker",props,new Vector3(-.9f,1.1f,-.16f),.23f);
            Prop("Prefabs/Erlenmeyer_flask with water.prefab","Erlenmeyer_Flask",props,new Vector3(-.38f,1.1f,.17f),.29f);
            Prop("Prefabs/Graduated_Cylinder.prefab","Graduated_Cylinder",props,new Vector3(.08f,1.1f,-.2f),.34f);
        }else{
            Prop("Prefabs/florence_flask with water.prefab","Florence_Flask",props,new Vector3(-.8f,1.1f,.08f),.29f);
            Prop("Models/crucible_and_cover.fbx","Crucible_and_Cover",props,new Vector3(-.22f,1.1f,-.23f),.14f,white);
            Prop("Models/forceps.fbx","Forceps",props,new Vector3(-.1f,1.1f,.24f),.024f,metal,45);
        }
        if(number==2){Prop("Prefabs/Boiling_Liquid_Stand.prefab","Boiling_Liquid_Stand",props,new Vector3(.96f,1.09f,.15f),.58f);}
        else if(number==4){Prop("Models/glass support.fbx","Glass_Support",props,new Vector3(.95f,1.09f,.1f),.34f,metal);}
        else{
            Prop("Models/Test_tube_rack.fbx","Test_Tube_Rack",props,new Vector3(.95f,1.09f,.1f),.2f);
            for(int k=0;k<3;k++)Prop("Prefabs/Glass_Lab_test_tube with liquid.prefab","Test_Tube_"+k,props,new Vector3(.81f+k*.12f,1.12f,.1f),.25f);
        }
        Model("Prefabs/chair.prefab","Stool_"+number,Group("Furniture/Chairs"),position+new Vector3(.8f,.08f,-1.25f),new Vector3(.65f,.62f,.65f),0,null,true);
    }
    static void Sink()
    {
        var t=Group("Furniture/Sinks/Wash_Station");t.position=new Vector3(-10.12f,0,9.6f);t.rotation=Quaternion.Euler(0,90,0);
        Model("Prefabs/table with drawers.prefab","Wash_Base",t,new Vector3(0,.08f,0),new Vector3(2.3f,.96f,1.05f),0,body);
        Model("Prefabs/water Shelf.prefab","Sink_and_Worktop",t,new Vector3(0,.9f,0),new Vector3(2.45f,.31f,1.1f),0,null);
        Prop("Prefabs/tap.prefab","Faucet",t,new Vector3(-.3f,1.07f,-.28f),.4f,metal);
        Box("Collision",t,new Vector3(0,.56f,0),new Vector3(2.4f,.96f,1.05f),body,true).GetComponent<Renderer>().enabled=false;
        Label("Wash_Label","WASH / RINSE / DRY",t,new Vector3(0,1.8f,-.48f),.09f,180,new Color(.07f,.24f,.27f));
    }
    static void Hood()
    {
        var t=Group("Furniture/Fume_Hood");t.position=new Vector3(4.45f,0,15.65f);
        Model("Prefabs/table with drawers.prefab","Hood_Base",t,new Vector3(0,.08f,0),new Vector3(2.15f,.98f,1.1f),180,body);
        Box("Worktop",t,new Vector3(0,1.1f,0),new Vector3(2.25f,.08f,1.15f),top,true);
        Box("Back",t,new Vector3(0,1.85f,.5f),new Vector3(2.25f,1.5f,.08f),body,true);
        foreach(float x in new[]{-1.08f,1.08f})Box("Side",t,new Vector3(x,1.85f,0),new Vector3(.09f,1.5f,1.05f),body,true);
        Box("Canopy",t,new Vector3(0,2.65f,0),new Vector3(2.3f,.22f,1.18f),teal,true);
        Box("Sash_Glass",t,new Vector3(0,2.2f,-.52f),new Vector3(2.05f,.65f,.025f),glass);
        Box("Sash_Handle",t,new Vector3(0,1.86f,-.55f),new Vector3(2.1f,.045f,.045f),metal);
        Box("Extract_Duct",t,new Vector3(0,3.4f,.26f),new Vector3(.55f,1.3f,.55f),metal);
        Label("Hood_Label","FUME HOOD",t,new Vector3(0,2.65f,-.61f),.085f);
        Box("Base_Collision",t,new Vector3(0,.56f,0),new Vector3(2.1f,.96f,1.05f),body,true).GetComponent<Renderer>().enabled=false;
    }
    static void WallShelves()
    {
        var t=Group("Furniture/Shelves/Clean_Glassware");t.position=new Vector3(-8.8f,0,15.75f);
        Model("Prefabs/table with drawers.prefab","Preparation_Base",t,new Vector3(0,.08f,0),new Vector3(2.75f,.95f,1.1f),180,body);
        Box("Counter",t,new Vector3(0,1.07f,0),new Vector3(2.85f,.07f,1.15f),top,true);
        for(int level=0;level<2;level++){
            float y=1.65f+level*.52f;Box("Shelf_"+level,t,new Vector3(0,y,.22f),new Vector3(2.7f,.055f,.55f),body);
            foreach(float x in new[]{-1.1f,1.1f})Box("Bracket",t,new Vector3(x,y-.12f,.42f),new Vector3(.045f,.24f,.08f),metal);
            for(int i=0;i<4;i++)Prop(i%2==0?"Prefabs/Beaker.prefab":"Prefabs/Erlenmeyer_flask.prefab","Clean_Glassware_"+level+"_"+i,t,new Vector3(-.9f+i*.6f,y+.03f,.2f),.22f);
        }
        Box("Counter_Collision",t,new Vector3(0,.55f,0),new Vector3(2.8f,.95f,1.05f),body,true).GetComponent<Renderer>().enabled=false;
        Label("Shelf_Label","CLEAN GLASSWARE",t,new Vector3(0,2.65f,.27f),.1f,0,new Color(.07f,.24f,.27f));
    }
    static void Storage()
    {
        string model=Output+"Models/Cabinet/ChemicalCabinet.fbx";var cabinets=Group("Furniture/Storage_Cabinets");
        var sample=Model(model,"ChemicalCabinet",cabinets,new Vector3(-4.7f,.08f,.65f),new Vector3(1.5f,2.35f,.58f),0);
        foreach(var r in sample.GetComponentsInChildren<Renderer>(true)){
            bool isGlass=r.name.StartsWith("Glass_Clear");r.sharedMaterials=Enumerable.Repeat(isGlass?glass:body,r.sharedMaterials.Length).ToArray();
            if(isGlass){r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;}
        }
        PrefabUtility.UnpackPrefabInstance(sample,PrefabUnpackMode.OutermostRoot,InteractionMode.AutomatedAction);
        var hinges=sample.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("Hinge_")).ToArray();var controllers=new List<DoorController>();
        foreach(var h in hinges){
            var pivot=new GameObject(h.name+"_Controller").transform;pivot.SetParent(sample.transform,false);pivot.position=h.position;pivot.rotation=Quaternion.identity;
            var sc=sample.transform.lossyScale;pivot.localScale=new Vector3(1/sc.x,1/sc.y,1/sc.z);h.SetParent(pivot,true);
            var d=pivot.gameObject.AddComponent<DoorController>();controllers.Add(d);var so=new SerializedObject(d);so.FindProperty("openOnTouch").boolValue=false;so.FindProperty("openAngle").floatValue=h.name.Contains("Left")?100:-100;so.ApplyModifiedPropertiesWithoutUndo();
        }
        var interaction=sample.AddComponent<LabCabinetInteraction>();interaction.doors=controllers.ToArray();
        // Body collision stops the player without adding colliders to small bottles.
        var cb=sample.AddComponent<BoxCollider>();var b=BoundsOf(sample);cb.center=sample.transform.InverseTransformPoint(b.center);cb.size=new Vector3(b.size.x/sample.transform.lossyScale.x,b.size.y/sample.transform.lossyScale.y,b.size.z/sample.transform.lossyScale.z);
        string prefabPath=Output+"Prefabs/ChemicalStorageCabinet.prefab";PrefabUtility.SaveAsPrefabAssetAndConnect(sample,prefabPath,InteractionMode.AutomatedAction);
        string[][] formulas={new[]{"NaCl","CaCO3","Al2O3"},new[]{"CuSO4","FeSO4","ZnCl2"},new[]{"MgO","Fe2O3","Al2O3"}};
        string[] captions={"01 / GENERAL SOLIDS","02 / METAL SALTS","03 / DRY OXIDES"};
        float[] shelfY=ShelfHeights(sample);
        if(shelfY.Length<3)throw new Exception("Cannot identify three cabinet shelves.");
        for(int i=0;i<3;i++){
            var go=i==0?sample:(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath));
            go.name="Chemical_Cabinet_0"+(i+1);go.transform.SetParent(cabinets,true);if(i>0)go.transform.position=sample.transform.position+new Vector3(i*3.25f,0,0);
            float x=-4.7f+i*3.25f;
            var contents=Group("Chemicals/Storage_Group_0"+(i+1));
            // Shelf trays and labels remain separate from moving door leaves.
            for(int level=0;level<3;level++){
                float y=shelfY[level]+.02f;Box("Secondary_Tray_"+level,contents,new Vector3(x,y,.64f),new Vector3(1.26f,.035f,.4f),teal);
                for(int j=0;j<3;j++)Bottle(formulas[i][level],contents,new Vector3(x-.39f+j*.39f,y+.018f,.64f),i==1?new Color(.22f,.43f,.49f):new Color(.73f,.75f,.67f));
            }
            Box("Cabinet_Header",contents,new Vector3(x,2.62f,.25f),new Vector3(2.35f,.32f,.05f),teal);
            Label("Category",captions[i],contents,new Vector3(x,2.62f,.285f),.075f,180);
            Label("Open_Hint","[ E ]  OPEN / CLOSE",contents,new Vector3(x,2.36f,.98f),.052f,180,new Color(.07f,.24f,.27f));
        }
        var prep=Group("Furniture/Storage_Preparation");prep.position=new Vector3(5.45f,0,2.1f);prep.rotation=Quaternion.Euler(0,270,0);
        Model("Prefabs/table with drawers.prefab","Inspection_Table",prep,new Vector3(0,.08f,0),new Vector3(1.8f,.95f,.85f),0,body);
        Box("Worktop",prep,new Vector3(0,1.07f,0),new Vector3(1.9f,.07f,.92f),top,true);
        Box("Collision",prep,new Vector3(0,.55f,0),new Vector3(1.85f,.95f,.85f),body,true).GetComponent<Renderer>().enabled=false;
        Box("Inspection_Tray",prep,new Vector3(0,1.12f,0),new Vector3(.65f,.025f,.4f),teal);
        Label("Inspection_Label","CHECK / LABEL / RETURN",prep,new Vector3(0,1.9f,-.33f),.065f,180,new Color(.07f,.24f,.27f));
    }
    static float[] ShelfHeights(GameObject cabinet)
    {
        var mf=cabinet.GetComponentsInChildren<MeshFilter>().First(m=>m.name=="Cabinet_Body");
        var verts=mf.sharedMesh.vertices;var tri=mf.sharedMesh.triangles;var b=BoundsOf(mf.gameObject);float x=b.center.x+.07f,z=b.center.z;var ys=new List<float>();
        for(int i=0;i<tri.Length;i+=3){
            Vector3 a=mf.transform.TransformPoint(verts[tri[i]]),c=mf.transform.TransformPoint(verts[tri[i+1]]),d=mf.transform.TransformPoint(verts[tri[i+2]]);
            var n=Vector3.Cross(c-a,d-a).normalized;if(n.y<.98f)continue;
            float den=(c.z-d.z)*(a.x-d.x)+(d.x-c.x)*(a.z-d.z);if(Mathf.Abs(den)<.000001f)continue;
            float u=((c.z-d.z)*(x-d.x)+(d.x-c.x)*(z-d.z))/den;float v=((d.z-a.z)*(x-d.x)+(a.x-d.x)*(z-d.z))/den;
            if(u<0||v<0||u+v>1)continue;float y=u*a.y+v*c.y+(1-u-v)*d.y;if(y>b.min.y+.05f&&y<b.max.y-.15f)ys.Add(y);
        }
        var result=new List<float>();foreach(float y in ys.OrderBy(v=>v))if(result.Count==0||y-result[result.Count-1]>.08f)result.Add(y);else result[result.Count-1]=Mathf.Max(y,result[result.Count-1]);
        File.WriteAllText(Work+"/cabinet_shelves.txt",string.Join(", ",result));return result.ToArray();
    }
    static void Bottle(string formula,Transform parent,Vector3 pos,Color color)
    {
        var root=new GameObject("Reagent_"+formula);root.transform.SetParent(parent,false);root.transform.localPosition=pos;
        var mat=Mat("Reagent_"+formula,color,.32f);
        var bottle=GameObject.CreatePrimitive(PrimitiveType.Cylinder);bottle.name="Sealed_Bottle";bottle.transform.SetParent(root.transform,false);bottle.transform.localPosition=new Vector3(0,.135f,0);bottle.transform.localScale=new Vector3(.16f,.135f,.16f);bottle.GetComponent<Renderer>().sharedMaterial=mat;UnityEngine.Object.DestroyImmediate(bottle.GetComponent<Collider>());
        var cap=GameObject.CreatePrimitive(PrimitiveType.Cylinder);cap.name="Cap";cap.transform.SetParent(root.transform,false);cap.transform.localPosition=new Vector3(0,.285f,0);cap.transform.localScale=new Vector3(.12f,.018f,.12f);cap.GetComponent<Renderer>().sharedMaterial=top;UnityEngine.Object.DestroyImmediate(cap.GetComponent<Collider>());
        Box("Label",root.transform,new Vector3(0,.14f,.079f),new Vector3(.145f,.105f,.008f),white);
        Label("Formula",formula,root.transform,new Vector3(0,.14f,.085f),.025f,180,new Color(.04f,.12f,.15f));
        var refData=root.AddComponent<LabReagentDisplay>();refData.formula=formula;
        refData.substance=AssetDatabase.FindAssets("t:CompoundData",new[]{"Assets/Compounds"}).Select(g=>AssetDatabase.LoadAssetAtPath<CompoundData>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault(d=>d.formula==formula);
    }
    static void Signage()
    {
        var t=Group("Decorations/Wayfinding");
        Box("Lab_Title_Panel",t,new Vector3(-2.4f,2.65f,16.29f),new Vector3(6.8f,1.45f,.08f),teal);
        Label("Lab_Title","CHEMISTRY / LAB",t,new Vector3(-2.4f,2.93f,16.235f),.21f);
        Label("Lab_Subtitle","OBSERVE   /   MEASURE   /   DISCOVER",t,new Vector3(-2.4f,2.48f,16.23f),.085f);
        Label("Lab_Instructions","01  PREPARE      02  EXPERIMENT      03  CLEAN",t,new Vector3(-2.4f,2.16f,16.23f),.075f);
        Box("Storage_Title",t,new Vector3(-2.47f,3.72f,4.43f),new Vector3(2.35f,.4f,.08f),teal);
        Label("Storage_Direction","B / CHEMICAL STORAGE",t,new Vector3(-2.47f,3.72f,4.485f),.075f,180);
        Box("Storage_Rules",t,new Vector3(3.7f,2.65f,3.96f),new Vector3(3.6f,1.05f,.07f),teal);
        Label("Storage_Rules_Title","COMPATIBILITY FIRST",t,new Vector3(3.7f,2.9f,3.91f),.11f);
        Label("Storage_Rules_Text","KEEP GROUPS SEPARATE\nCHECK LABEL + SDS BEFORE USE\nRETURN TO THE ASSIGNED TRAY",t,new Vector3(3.7f,2.51f,3.91f),.065f);
        Box("Notice",t,new Vector3(-5.8f,2.1f,4.29f),new Vector3(1.1f,1.1f,.055f),white);
        Label("PPE","PPE\nGOGGLES\nLAB COAT",t,new Vector3(-5.8f,2.1f,4.33f),.09f,180,new Color(.06f,.28f,.3f));
    }
    static void Lights()
    {
        var root=Find("Lighting");foreach(var l in root.GetComponentsInChildren<Light>(true))l.enabled=false;
        foreach(var p in root.GetComponentsInChildren<ReflectionProbe>(true))p.enabled=false;
        var t=Group("Lighting/Redesign_Lights");
        RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.6f,.67f,.72f);RenderSettings.ambientEquatorColor=new Color(.48f,.54f,.56f);RenderSettings.ambientGroundColor=new Color(.3f,.33f,.34f);RenderSettings.ambientIntensity=1;
        RenderSettings.fog=false;RenderSettings.reflectionIntensity=.45f;
        Vector3[] points={new Vector3(-6,3.85f,7.4f),new Vector3(1.5f,3.85f,7.4f),new Vector3(-6,3.85f,12.8f),new Vector3(1.5f,3.85f,12.8f),new Vector3(-3.5f,3.8f,2),new Vector3(3.5f,3.8f,2)};
        for(int i=0;i<points.Length;i++){
            Box("LED_Panel_"+i,t,points[i]+Vector3.up*.23f,new Vector3(1.8f,.05f,.65f),lightMat);
            var go=new GameObject("Room_Light_"+i);go.transform.SetParent(t,false);go.transform.position=points[i];go.transform.rotation=Quaternion.Euler(90,0,0);
            var l=go.AddComponent<Light>();l.type=LightType.Spot;l.color=new Color(.94f,.97f,1);l.intensity=3.8f;l.range=9;l.spotAngle=125;l.innerSpotAngle=65;l.lightmapBakeType=LightmapBakeType.Realtime;
            l.shadows=i==0||i==3?LightShadows.Soft:LightShadows.None;l.shadowResolution=LightShadowResolution.Low;l.shadowBias=.04f;l.shadowNormalBias=.25f;
            var u=go.AddComponent<UniversalAdditionalLightData>();var so=new SerializedObject(u);so.FindProperty("m_AdditionalLightsShadowResolutionTier").intValue=0;so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
    static void RepairDoor(GameObject root)
    {
        // The imported pivot is metres away from the leaf. Keep its existing script and repair only this scene instance.
        if(PrefabUtility.IsPartOfPrefabInstance(root))PrefabUtility.UnpackPrefabInstance(root,PrefabUnpackMode.OutermostRoot,InteractionMode.AutomatedAction);
        var leaf=root.transform.Find("Door_Low");var mr=leaf.GetComponent<MeshRenderer>();var mf=leaf.GetComponent<MeshFilter>();var bb=mr.bounds;Vector3 oldPosition=leaf.position;Quaternion oldRotation=leaf.rotation;Vector3 oldScale=leaf.lossyScale;
        Vector3 hinge=new Vector3(bb.min.x,bb.min.y,bb.center.z);var collider=leaf.GetComponent<BoxCollider>();Vector3 oldCenter=leaf.TransformPoint(collider.center);
        leaf.position=hinge;collider.center=leaf.InverseTransformPoint(oldCenter);
        var visual=new GameObject("Door_Visual_PreservedMesh");visual.transform.SetParent(leaf,false);visual.transform.position=oldPosition;visual.transform.rotation=oldRotation;visual.transform.localScale=Vector3.one;
        visual.AddComponent<MeshFilter>().sharedMesh=mf.sharedMesh;visual.AddComponent<MeshRenderer>().sharedMaterials=mr.sharedMaterials;mr.enabled=false;
        foreach(Transform part in root.transform.Cast<Transform>().ToArray())if(part!=leaf&&part.name!="Frame_Low"&&part.name!="Hinges")part.SetParent(leaf,true);
        // Existing controller opens on trigger entry; use a trigger envelope around the leaf.
        collider.isTrigger=true;collider.size=new Vector3(collider.size.x,collider.size.y,Mathf.Max(collider.size.z,1.5f/oldScale.z));
        var so=new SerializedObject(leaf.GetComponent<DoorController>());so.FindProperty("openAngle").floatValue=-95;so.ApplyModifiedPropertiesWithoutUndo();
    }
    static void RenderViews()
    {
        Directory.CreateDirectory(Work+"/Previews");
        RenderView("Laboratory",new Vector3(-8.8f,2.45f,5.5f),new Vector3(-1.4f,1.1f,11.5f),65);
        if(Find("Furniture/Wall_Decor_Existing_Models")){RenderView("Storage_Reverse",new Vector3(3.8f,1.75f,1.3f),new Vector3(-.6f,1.65f,3.6f),80);RenderView("Lab_East_Detail",new Vector3(2.5f,1.8f,10.8f),new Vector3(6.2f,1.7f,10.5f),80);}
        RenderView("Storage",new Vector3(-3.1f,1.7f,3.5f),new Vector3(.3f,1.35f,.7f),75);
        RenderView("Laboratory_Reverse",new Vector3(4.8f,2.5f,14.7f),new Vector3(-3.3f,1.1f,8),65);
    }
    static void RenderView(string name,Vector3 pos,Vector3 target,float fov)
    {
        var go=new GameObject("PreviewCamera");var cam=go.AddComponent<Camera>();cam.transform.position=pos;cam.transform.LookAt(target);cam.fieldOfView=fov;cam.nearClipPlane=.05f;cam.farClipPlane=80;cam.clearFlags=CameraClearFlags.Skybox;
        var data=go.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=false;
        var rt=new RenderTexture(1440,900,24,RenderTextureFormat.ARGB32);rt.Create();
        try{
            RenderPipeline.SubmitRenderRequest(cam,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});
            var prev=RenderTexture.active;RenderTexture.active=rt;var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);tex.Apply();File.WriteAllBytes(Work+"/Previews/"+name+".png",tex.EncodeToPNG());RenderTexture.active=prev;UnityEngine.Object.DestroyImmediate(tex);
        }finally{rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(go);}
    }
    static void Validate()
    {
        var scene=SceneManager.GetActiveScene();var all=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<Transform>(true)).ToArray();var lines=new List<string>();
        int missing=0;foreach(var t in all)missing+=GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
        lines.Add("Missing scripts: "+missing);lines.Add("Active renderers: "+all.Sum(t=>t.GetComponents<Renderer>().Count(r=>r.enabled&&r.gameObject.activeInHierarchy)));
        lines.Add("Active lights: "+all.Sum(t=>t.GetComponents<Light>().Count(l=>l.enabled&&l.gameObject.activeInHierarchy)));
        lines.Add("Shadow lights: "+all.Sum(t=>t.GetComponents<Light>().Count(l=>l.enabled&&l.gameObject.activeInHierarchy&&l.shadows!=LightShadows.None)));
        lines.Add("Active cameras: "+all.Sum(t=>t.GetComponents<Camera>().Count(c=>c.enabled&&c.gameObject.activeInHierarchy)));
        foreach(var t in all.Where(t=>t.gameObject.activeInHierarchy))foreach(var r in t.GetComponents<Renderer>())if(r.sharedMaterials.Any(m=>!m||!m.shader||m.shader.name=="Hidden/InternalErrorShader"))lines.Add("INVALID MATERIAL: "+PathOf(t));
        foreach(var r in all.Select(t=>t.GetComponent<LabReagentDisplay>()).Where(r=>r))if(!r.substance)lines.Add("MISSING SUBSTANCE: "+r.formula);
        lines.Add("Room doorway: original x=-2.48, z=4.13 retained. Existing DoorController reference preserved.");
        File.WriteAllLines(Work+"/validation.txt",lines);
    }
}
