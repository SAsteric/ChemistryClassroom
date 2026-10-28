using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Map authoring and validation only. Never included in player builds.
[InitializeOnLoad]
public static partial class LabRedesignTools
{
    public const string ScenePath = "Assets/Scenes/ChemistryLab_Redesign.unity";
    public const string Work = "Library/LabRedesign";
    static LabRedesignTools() { Directory.CreateDirectory(Work); File.WriteAllText(Work+"/tool-version.txt","18"); EditorApplication.update += Poll; InitializeTests(); }
    static partial void InitializeTests();
    static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        string file = Work + "/command.txt";
        if (!File.Exists(file)) return;
        string command = File.ReadAllText(file).Trim();
        if(command=="playtest"&&EditorApplication.isPlaying&&!SessionState.GetBool("LabTest",false)){EditorApplication.isPlaying=false;return;}
        if((command == "finish" || command.StartsWith("decorate") || command.StartsWith("restore_")) && (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)){EditorApplication.isPlaying=false;return;}
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        File.Delete(file);
        try
        {
            if (command == "audit") Audit();
            else RunCommand(command);
            File.WriteAllText(Work + "/done.txt", command + " OK " + DateTime.Now.ToString("O"));
        }
        catch (Exception e) { File.WriteAllText(Work + "/error.txt", e.ToString()); Debug.LogException(e); }
    }
    static partial void RunCommand(string command);
    public static string PathOf(Transform t) { return t.parent ? PathOf(t.parent) + "/" + t.name : t.name; }
    public static Bounds BoundsOf(GameObject go)
    {
        var rr = go.GetComponentsInChildren<Renderer>(true); if (rr.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rr[0].bounds; foreach (var r in rr.Skip(1)) b.Encapsulate(r.bounds); return b;
    }
    [Serializable] public class Item
    {
        public string path, prefab; public int id; public bool active;
        public Vector3 position, rotation, scale, center, size;
        public string[] components, materials; public int renderers, colliders;
    }
    [Serializable] public class AuditData
    {
        public string scene; public bool dirty; public List<Item> objects = new List<Item>();
        public List<Item> cabinet = new List<Item>(); public string[] lights;
    }
    static Item Describe(GameObject go)
    {
        Bounds b=BoundsOf(go);
        return new Item { path=PathOf(go.transform), active=go.activeInHierarchy,
            prefab=PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go), position=go.transform.position,
            rotation=go.transform.eulerAngles, scale=go.transform.lossyScale, center=b.center,size=b.size,
            components=go.GetComponents<Component>().Select(c=>c ? c.GetType().FullName : "MISSING").ToArray(),
            materials=go.GetComponents<Renderer>().SelectMany(r=>r.sharedMaterials).Select(m=>m ? m.name+" | "+m.shader.name : "NULL").ToArray(),
            renderers=go.GetComponentsInChildren<Renderer>(true).Length, colliders=go.GetComponentsInChildren<Collider>(true).Length };
    }
    static void Audit()
    {
        var scene=SceneManager.GetActiveScene(); if(scene.path!=ScenePath) throw new Exception("Expected redesign scene; found "+scene.path);
        var data=new AuditData { scene=scene.path, dirty=scene.isDirty };
        foreach(var root in scene.GetRootGameObjects()) foreach(var t in root.GetComponentsInChildren<Transform>(true)) data.objects.Add(Describe(t.gameObject));
        data.lights=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<Light>(true)).Select(l=>PathOf(l.transform)+" | "+l.type+" | "+l.intensity+" | "+l.range+" | "+l.shadows+" | "+l.lightmapBakeType).ToArray();
        string path="Assets/LabRedesign/Models/Cabinet/ChemicalCabinet.fbx";
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if(asset) {
            var preview=EditorSceneManager.NewPreviewScene();
            var copy=(GameObject)PrefabUtility.InstantiatePrefab(asset,preview);
            foreach(var t in copy.GetComponentsInChildren<Transform>(true)) data.cabinet.Add(Describe(t.gameObject));
            EditorSceneManager.ClosePreviewScene(preview);
        }
        Directory.CreateDirectory(Work); File.WriteAllText(Work+"/audit.json",JsonUtility.ToJson(data,true));
    }
}
