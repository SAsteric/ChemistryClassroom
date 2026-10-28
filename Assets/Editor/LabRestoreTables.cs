using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static partial class LabRedesignTools
{
    static void RestoreOriginalTables()
    {
        var scene=SceneManager.GetActiveScene();
        if(scene.path!=ScenePath||EditorApplication.isPlaying)throw new Exception("Open redesign scene in Edit Mode");
        bool repair=Find("Furniture/Lab_Tables/Station_01/Original_Assembly");
        EditorSceneManager.SaveScene(scene,Work+"/Before_RestoreTables_Live.unity",true);
        string prefix="Review_Unclassified/Original_Layout_Disabled/";
        var sources=new List<GameObject>();
        foreach(string category in new[]{"Cabinets","Shelves","TayNam","Glass"}){
            foreach(Transform t in Find(prefix+category).transform){
                if(t.GetComponentsInChildren<Renderer>(true).Length==0)continue;
                var b=BoundsOf(t.gameObject);
                if(b.center.x>-5&&b.center.x<0&&b.center.z>5.8f&&b.center.z<8.5f)sources.Add(t.gameObject);
            }
        }
        sources.Add(Find(prefix+"Sinks/Tap/tap (3)"));
        if(sources.Any(g=>!g)||sources.Count<18)throw new Exception("Original assembly incomplete");
        var sourceBounds=BoundsOf(sources[0]);foreach(var s in sources.Skip(1))sourceBounds.Encapsulate(BoundsOf(s));
        Vector3 sourceOrigin=new Vector3(sourceBounds.center.x,sourceBounds.min.y,sourceBounds.center.z);
        float worktopY=BoundsOf(Find(prefix+"Shelves/shelf (7)")).max.y-sourceOrigin.y+.08f;
        for(int number=1;number<=4;number++){
            var station=Find("Furniture/Lab_Tables/Station_0"+number).transform;
            if(repair){
                var existing=station.Find("Original_Assembly");
                foreach(var source in sources){var t=existing.Find(source.name);t.position=source.transform.position+station.position+Vector3.up*.08f-sourceOrigin;t.rotation=source.transform.rotation;t.localScale=source.transform.lossyScale;var a=t.GetComponentsInChildren<Renderer>(true);var b=source.GetComponentsInChildren<Renderer>(true);for(int k=0;k<a.Length;k++)a[k].sharedMaterials=b[k].sharedMaterials;}
                continue;
            }
            var saved=Group("Review_Unclassified/Replaced_Design_Tables/Station_0"+number);
            foreach(var child in station.Cast<Transform>().ToArray()){child.SetParent(saved,true);child.gameObject.SetActive(false);}
            var assembly=new GameObject("Original_Assembly").transform;assembly.SetParent(station,false);
            foreach(var source in sources){
                var clone=UnityEngine.Object.Instantiate(source);clone.name=source.name;
                clone.transform.SetParent(assembly,false);clone.transform.position=source.transform.position+station.position+Vector3.up*.08f-sourceOrigin;clone.transform.rotation=source.transform.rotation;clone.transform.localScale=source.transform.lossyScale;
                clone.SetActive(true);
                foreach(var c in clone.GetComponentsInChildren<Collider>(true))c.enabled=false;
            }
            var collider=assembly.gameObject.AddComponent<BoxCollider>();collider.center=new Vector3(0,(worktopY+.08f)/2,0);collider.size=new Vector3(sourceBounds.size.x,worktopY-.08f,sourceBounds.size.z);
            var props=Find("Lab_Equipment/Station_0"+number).transform;
            var mat=props.Find("Work_Mat");if(mat)mat.gameObject.SetActive(false);
            int slot=0;
            foreach(Transform prop in props){
                if(!prop.gameObject.activeSelf||prop.name.StartsWith("Test_Tube_"))continue;
                var b=BoundsOf(prop.gameObject);float x=.22f+(slot%3)*.55f;float z=slot<3?-.48f:.48f;
                prop.position+=station.position+new Vector3(x,worktopY+.006f,z)-new Vector3(b.center.x,b.min.y,b.center.z);slot++;
            }
            var rack=props.Find("Test_Tube_Rack");
            if(rack){var b=BoundsOf(rack.gameObject);rack.position+=station.position+new Vector3(1.25f,worktopY+.006f,.48f)-new Vector3(b.center.x,b.min.y,b.center.z);
                for(int k=0;k<3;k++){var tube=props.Find("Test_Tube_"+k);if(!tube)continue;b=BoundsOf(tube.gameObject);tube.position+=station.position+new Vector3(1.11f+k*.12f,worktopY+.036f,.48f)-new Vector3(b.center.x,b.min.y,b.center.z);}
            }
            var stool=Find("Furniture/Chairs/Stool_"+number);stool.transform.position+=Vector3.back*.35f;
        }
        Find("Review_Unclassified/Replaced_Design_Tables").SetActive(false);
        Physics.SyncTransforms();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        File.WriteAllText(Work+"/restored_tables.txt","Restored original parts per station: "+sources.Count+"\nOriginal assembly bounds: "+sourceBounds.size+"\nWorktop Y: "+worktopY);
        Audit();Validate();GeometryCheck();
    }
}
