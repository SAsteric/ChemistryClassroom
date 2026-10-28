using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static partial class LabRedesignTools
{
    static GameObject ReuseOriginal(string path,string name,Transform parent,Vector3 centerBottom,bool collision=false)
    {
        var source=Find("Review_Unclassified/Original_Layout_Disabled/"+path);
        if(!source)throw new Exception("Missing original "+path);
        var go=UnityEngine.Object.Instantiate(source);go.name=name;go.transform.SetParent(parent,false);
        go.transform.rotation=source.transform.rotation;go.transform.localScale=source.transform.lossyScale;go.SetActive(true);
        var b=BoundsOf(go);go.transform.position+=centerBottom-new Vector3(b.center.x,b.min.y,b.center.z);
        foreach(var c in go.GetComponentsInChildren<Collider>(true))c.enabled=false;
        if(collision){var c=go.AddComponent<BoxCollider>();b=RelativeBounds(go,go.transform);c.center=b.center;c.size=b.size;}
        return go;
    }
    static void DisplayRow(Transform parent,float surface,float z,int seed)
    {
        string[] assets={"Beaker.prefab","Erlenmeyer_flask.prefab","florence_flask.prefab","Graduated_Cylinder.prefab"};
        for(int i=0;i<4;i++)Prop("Prefabs/"+assets[(i+seed)%4],"Clean_Glassware_"+seed+"_"+i,parent,new Vector3(-.78f+i*.5f,surface+.006f,z),i==3?.3f:.23f);
    }
    static void DecorateRooms()
    {
        var scene=SceneManager.GetActiveScene();if(scene.path!=ScenePath||EditorApplication.isPlaying)throw new Exception("Open redesign in Edit Mode");
        if(Find("Furniture/Wall_Decor_Existing_Models"))throw new Exception("Decoration already added");
        EditorSceneManager.SaveScene(scene,Work+"/Before_Decoration.unity",true);
        var root=Group("Furniture/Wall_Decor_Existing_Models");
        ReuseOriginal("Cabinets/showcase (1)","West_Glassware_Showcase",root,new Vector3(-10.25f,.08f,12.4f),true);
        var east=Group("Furniture/Wall_Decor_Existing_Models/Lab_East_Preparation");east.position=new Vector3(6.07f,0,8.6f);east.rotation=Quaternion.Euler(0,90,0);
        Model("Prefabs/table with drawers.prefab","Original_Drawer_Counter",east,new Vector3(0,.08f,0),new Vector3(2.3f,1,.82f),0,null,true);
        DisplayRow(east,1.08f,-.12f,0);
        ReuseOriginal("Box (13)","Original_Wall_Cabinet_A",root,new Vector3(6.16f,1.98f,8.12f));
        ReuseOriginal("Box (14)","Original_Wall_Cabinet_B",root,new Vector3(6.16f,1.98f,9.08f));
        var labShelf=Group("Furniture/Wall_Decor_Existing_Models/Lab_East_Glassware_Shelves");labShelf.position=new Vector3(6.3f,0,12.35f);labShelf.rotation=Quaternion.Euler(0,90,0);
        AddExistingShelves(labShelf);
        var supplies=Group("Furniture/Wall_Decor_Existing_Models/Storage_Supplies");supplies.position=new Vector3(-5.1f,0,3.62f);
        Model("Prefabs/table with drawers.prefab","Original_Supplies_Counter",supplies,new Vector3(0,.08f,0),new Vector3(1.55f,.95f,.68f),0,null,true);
        Prop("Prefabs/china dish.prefab","Porcelain_Dish",supplies,new Vector3(-.4f,1.036f,-.13f),.08f);
        Prop("Prefabs/crucible_and_cover.prefab","Spare_Crucible",supplies,new Vector3(.05f,1.036f,-.13f),.15f);
        Prop("Prefabs/Crucible_Tongs.prefab","Crucible_Tongs",supplies,new Vector3(.5f,1.036f,-.15f),.04f,null,90);
        Model("Prefabs/rack.prefab","Original_Wall_Cubby",supplies,new Vector3(0,1.7f,.13f),new Vector3(1.4f,.9f,.3f));
        var storage=Group("Furniture/Wall_Decor_Existing_Models/Storage_Clean_Glassware");storage.position=new Vector3(.25f,0,3.7f);
        Model("Prefabs/table with drawers.prefab","Original_Glassware_Counter",storage,new Vector3(0,.08f,-.08f),new Vector3(2.2f,.95f,.65f),0,null,true);
        DisplayRow(storage,1.03f,-.2f,1);
        AddExistingShelves(storage);
        Physics.SyncTransforms();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        Audit();Validate();GeometryCheck();
        File.WriteAllText(Work+"/decoration.txt","Existing pack models only. Original materials retained. Added west showcase, east preparation counter + wall cabinets, east display shelves, storage supplies + clean glassware counters/shelves. No central bench, cabinet door, player, lighting or shared asset changes.");
    }
    static void FinishDecoration()
    {
        if(EditorApplication.isPlaying)throw new Exception("Exit Play Mode");
        var root=Find("Furniture/Wall_Decor_Existing_Models");
        if(!root||root.transform.Find("Decoration_Verified"))throw new Exception("Missing decoration or already finished");
        foreach(var t in root.GetComponentsInChildren<Transform>(true)){
            if(t.name.EndsWith("_Counter")||t.name=="Original_Wall_Cubby"){
                var b=BoundsOf(t.gameObject);t.RotateAround(b.center,Vector3.up,180);
            }
            if(t.name.StartsWith("Original_Wood_Shelf_")){
                var c=t.gameObject.AddComponent<BoxCollider>();var b=RelativeBounds(t.gameObject,t);c.center=b.center;c.size=b.size;
            }
        }
        var tongs=Find("Furniture/Wall_Decor_Existing_Models/Storage_Supplies/Crucible_Tongs");
        var bounds=BoundsOf(tongs);var bottom=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
        tongs.transform.localScale*=.32f/Mathf.Max(bounds.size.x,Mathf.Max(bounds.size.y,bounds.size.z));bounds=BoundsOf(tongs);tongs.transform.position+=bottom-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
        var east=Find("Furniture/Wall_Decor_Existing_Models/Lab_East_Preparation").transform;
        east.Find("Clean_Glassware_0_0").gameObject.SetActive(false);east.Find("Clean_Glassware_0_1").gameObject.SetActive(false);
        Prop("Prefabs/analytical_lab_instruments.prefab","Analytical_Balance",east,new Vector3(-.58f,1.086f,-.1f),.44f,null,180);
        new GameObject("Decoration_Verified").transform.SetParent(root.transform,false);
        Physics.SyncTransforms();EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());EditorSceneManager.SaveScene(SceneManager.GetActiveScene());Audit();Validate();GeometryCheck();
    }
    static void AddExistingShelves(Transform parent)
    {
        for(int row=0;row<2;row++){
            float y=1.72f+row*.62f;
            Model("Prefabs/wood.prefab","Original_Wood_Shelf_"+row,parent,new Vector3(0,y,-.05f),new Vector3(2.2f,.045f,.42f));
            for(int side=-1;side<=1;side+=2)Model("Prefabs/glass support.prefab","Original_Bracket_"+row+"_"+side,parent,new Vector3(side*.84f,y-.25f,.02f),new Vector3(.06f,.25f,.32f));
            DisplayRow(parent,y+.045f,-.07f,row+2);
        }
    }
}
