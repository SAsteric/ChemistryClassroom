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
    static string OriginalRendererKey(Renderer r){var id=GlobalObjectId.GetGlobalObjectIdSlow(r);return id.targetObjectId+":"+id.targetPrefabId;}
    static void RestoreOriginalLook()
    {
        var target=SceneManager.GetActiveScene();
        if(target.path!=ScenePath||EditorApplication.isPlaying)throw new Exception("Open redesign scene in Edit Mode");
        EditorSceneManager.SaveScene(target,Work+"/Before_RestoreLook.unity",true);
        var reference=EditorSceneManager.OpenScene("Assets/LabRedesign/Reference/PreRedesignSnapshot.unity",OpenSceneMode.Additive);
        var changes=new List<string>();
        try{
            SceneManager.SetActiveScene(reference);
            var ambientMode=RenderSettings.ambientMode;var sky=RenderSettings.ambientSkyColor;var equator=RenderSettings.ambientEquatorColor;var ground=RenderSettings.ambientGroundColor;var intensity=RenderSettings.ambientIntensity;var skybox=RenderSettings.skybox;
            var reflection=RenderSettings.reflectionIntensity;var reflectionMode=RenderSettings.defaultReflectionMode;var fog=RenderSettings.fog;var fogColor=RenderSettings.fogColor;
            var sourceObjects=reference.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).ToArray();
            var originalMaterials=sourceObjects.Select(t=>t.GetComponent<MeshRenderer>()).Where(r=>r).ToDictionary(r=>OriginalRendererKey(r),r=>r.sharedMaterials);
            var sourceMeshes=new Dictionary<Mesh,Material[]>();
            foreach(var t in sourceObjects){var f=t.GetComponent<MeshFilter>();var r=t.GetComponent<MeshRenderer>();if(f&&f.sharedMesh&&r&&!sourceMeshes.ContainsKey(f.sharedMesh))sourceMeshes.Add(f.sharedMesh,r.sharedMaterials);}
            var sourceLights=sourceObjects.Select(t=>t.GetComponent<Light>()).Where(l=>l).ToArray();
            var sourceProbes=sourceObjects.Select(t=>t.GetComponent<ReflectionProbe>()).Where(l=>l).ToArray();
            SceneManager.SetActiveScene(target);
            Find("Environment/Shared_Structure/Ceilings").SetActive(true);
            Find("Environment/Shared_Structure/Ceiling_Infill").SetActive(false);
            var objects=target.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).ToArray();
            int painted=0;
            foreach(var t in objects.Where(t=>t.gameObject.activeInHierarchy)){
                var f=t.GetComponent<MeshFilter>();var r=t.GetComponent<MeshRenderer>();
                if(!r)continue;
                if(originalMaterials.TryGetValue(OriginalRendererKey(r),out var exact)){r.sharedMaterials=exact;painted++;}
                else if(!PathOf(t).Contains("Original_Assembly")&&f&&f.sharedMesh&&sourceMeshes.TryGetValue(f.sharedMesh,out var mats)){r.sharedMaterials=mats;painted++;}
            }
            changes.Add("Renderers restored to original material references: "+painted);
            Find("Lighting/Redesign_Lights").SetActive(false);
            foreach(var light in Find("Lighting").GetComponentsInChildren<Light>(true).Where(l=>!PathOf(l.transform).Contains("Redesign_Lights"))){
                var original=sourceLights.OrderBy(l=>Vector3.Distance(l.transform.position,light.transform.position)).FirstOrDefault(l=>l.name==light.name);
                if(!original)continue;
                light.enabled=original.enabled;light.gameObject.SetActive(original.gameObject.activeSelf);
                light.type=original.type;light.color=original.color;light.intensity=original.intensity;light.range=original.range;light.shadows=original.shadows;
                light.lightmapBakeType=original.lightmapBakeType;light.spotAngle=original.spotAngle;light.innerSpotAngle=original.innerSpotAngle;
                if(original.type==LightType.Directional)RenderSettings.sun=light;
                changes.Add("Restored light "+PathOf(light.transform)+" intensity="+light.intensity+" bake="+light.lightmapBakeType);
            }
            foreach(var probe in Find("Lighting").GetComponentsInChildren<ReflectionProbe>(true)){
                var original=sourceProbes.FirstOrDefault(p=>p.name==probe.name);if(original)probe.enabled=original.enabled;
            }
            RenderSettings.ambientMode=ambientMode;RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=equator;RenderSettings.ambientGroundColor=ground;RenderSettings.ambientIntensity=intensity;RenderSettings.skybox=skybox;RenderSettings.reflectionIntensity=reflection;RenderSettings.defaultReflectionMode=reflectionMode;RenderSettings.fog=fog;RenderSettings.fogColor=fogColor;
            // Retain two local storage fill lights: the new cabinets need readable labels.
            var fill=Find("Lighting/Redesign_Lights");fill.SetActive(true);
            foreach(Transform child in fill.transform){
                bool storage=child.name.EndsWith("_4")||child.name.EndsWith("_5");child.gameObject.SetActive(storage);
                var l=child.GetComponent<Light>();if(l){l.enabled=storage;l.intensity=8;l.color=Color.white;l.shadows=UnityEngine.LightShadows.None;}
            }
            changes.Add("Ambient and reflection settings restored from pre-redesign snapshot.");
        }finally{SceneManager.SetActiveScene(target);EditorSceneManager.CloseScene(reference,true);}
        if(!Find("Environment/Shared_Structure/Storage_Ceiling_Extension")){
            var group=Group("Environment/Shared_Structure/Storage_Ceiling_Extension");
            var source=Find("Environment/Shared_Structure/Ceilings/Roof/roof (25)");
            for(int x=0;x<2;x++)for(int z=0;z<2;z++){
                var tile=UnityEngine.Object.Instantiate(source);tile.name="Original_Roof_Tile_"+x+"_"+z;
                tile.transform.SetParent(group,false);tile.transform.rotation=source.transform.rotation;tile.transform.localScale=source.transform.lossyScale;
                var bounds=BoundsOf(tile);tile.transform.localScale=Vector3.Scale(tile.transform.localScale,new Vector3(2.26f/bounds.size.x,1,2.02f/bounds.size.z));
                bounds=BoundsOf(tile);tile.transform.position+=new Vector3(3.242f+x*2.26f,4.21479f,1.132f+z*2.02f)-bounds.center;
                foreach(var collider in tile.GetComponentsInChildren<Collider>(true))collider.enabled=false;
            }
        }
        DynamicGI.UpdateEnvironment();EditorSceneManager.MarkSceneDirty(target);EditorSceneManager.SaveScene(target);
        File.WriteAllLines(Work+"/restored_look.txt",changes);Audit();Validate();GeometryCheck();
    }
}
