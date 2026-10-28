using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using TMPro;

public static partial class LabRedesignTools
{
    static void FinishVisuals()
    {
        if(EditorApplication.isPlaying)throw new System.InvalidOperationException("Exit Play Mode before saving visual changes.");
        const string fontPath="Assets/LabRedesign/Fonts/LabLabels SDF.asset";
        Directory.CreateDirectory("Assets/LabRedesign/Fonts");AssetDatabase.Refresh();
        if(!AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fontPath))
            AssetDatabase.CopyAsset("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset",fontPath);
        var font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fontPath);
        foreach(var text in SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<TextMeshPro>(true)))text.font=font;
        foreach(var renderer in Find("Environment/Shared_Structure/Floors").GetComponentsInChildren<Renderer>()){
            var mats=renderer.sharedMaterials;
            for(int i=0;i<mats.Length;i++){
                string path=Output+"Materials/Floor_Matte_"+mats[i].name.Replace("Floor_Matte_","")+".mat";
                var copy=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(!copy){copy=new Material(mats[i]);AssetDatabase.CreateAsset(copy,path);}
                copy.SetFloat("_Smoothness",.08f);copy.SetFloat("_Metallic",0);copy.SetFloat("_SpecularHighlights",0);copy.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                EditorUtility.SetDirty(copy);mats[i]=copy;
            }renderer.sharedMaterials=mats;
        }
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.72f,.77f,.79f);RenderSettings.ambientIntensity=1;
        foreach(var l in Find("Lighting/Redesign_Lights").GetComponentsInChildren<Light>())l.intensity=19;
        var ceiling=Mat("Ceiling_Soft_White",new Color(.88f,.91f,.9f),.1f);
        ceiling.EnableKeyword("_EMISSION");ceiling.SetColor("_EmissionColor",new Color(.10f,.11f,.11f));
        Paint(Find("Environment/Shared_Structure/Ceiling_Infill"),ceiling);
        string prefab=Output+"Prefabs/ChemicalStorageCabinet.prefab";
        var root=PrefabUtility.LoadPrefabContents(prefab);
        try{foreach(var door in root.GetComponentsInChildren<DoorController>()){
            var so=new SerializedObject(door);so.FindProperty("openAngle").floatValue=door.name.Contains("Left")?100:-100;so.ApplyModifiedPropertiesWithoutUndo();
        }PrefabUtility.SaveAsPrefabAsset(root,prefab);}finally{PrefabUtility.UnloadPrefabContents(root);}
        foreach(string guid in AssetDatabase.FindAssets("",new[]{"Assets/LabRedesign"})){
            var asset=AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid));if(asset)AssetDatabase.SaveAssetIfDirty(asset);
        }
        DynamicGI.UpdateEnvironment();EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        Audit();Validate();GeometryCheck();RenderViews();
    }
}
