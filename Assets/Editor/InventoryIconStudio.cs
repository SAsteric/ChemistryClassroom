using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Editor-only, explicit file commands; never saves or switches the user's scene.
[InitializeOnLoad]
public static class InventoryIconStudio
{
    const string Work = "Library/InventoryIconStudio";
    static InventoryIconStudio() { EditorApplication.update += Poll; }
    static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
        string commandFile = Work + "/command.txt";
        if (!File.Exists(commandFile)) return;
        string command = File.ReadAllText(commandFile).Trim();
        File.Delete(commandFile);
        try
        {
            if (command == "audit") Audit();
            else if (command == "render") RenderIcons();
            else throw new ArgumentException("Unknown command: " + command);
            File.WriteAllText(Work + "/done.txt", command + " " + DateTime.UtcNow.ToString("O"));
        }
        catch (Exception e) { File.WriteAllText(Work + "/error.txt", e.ToString()); Debug.LogException(e); }
    }
    static string Hierarchy(Transform t) { return t.parent ? Hierarchy(t.parent) + "/" + t.name : t.name; }
    [MenuItem("Tools/Lab/Render Inventory Icons")]
    static void RenderIcons()
    {
        const string output = "Assets/LabEffects/UI/Inventory";
        const string models = "Assets/ModelsLab/3D Laboratory Environment with Appratus/Prefabs/";
        string[] paths = { "Assets/LabEffects/Prefabs/PF_Bottle_1000ml.prefab", "Assets/LabEffects/Prefabs/PF_Beaker_Liquid_Demo.prefab", models + "Beaker.prefab", models + "Erlenmeyer_flask.prefab", models + "florence_flask.prefab", models + "Graduated_Cylinder.prefab", models + "Glass_Lab_test_tube.prefab", "Assets/LabEffects/Prefabs/Glass_medical_dropper.prefab", models + "Spirit_Lamp with water.prefab" };
        string[] names = { "Bottle_1000ml", "Beaker_Liquid", "Beaker", "Erlenmeyer_Flask", "Florence_Flask", "Graduated_Cylinder", "Test_Tube", "Dropper", "Spirit_Lamp" };
        Directory.CreateDirectory(output);
        var manifest = new List<string> { "Icon\tSource model/prefab" };
        for (int i = 0; i < paths.Length; i++)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]);
            if (!source) throw new FileNotFoundException(paths[i]);
            // Prefer the live instance, including material property blocks and liquid geometry.
            var live = SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.gameObject.activeInHierarchy && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject) == paths[i] && PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject));
            if (live) source = live.gameObject;
            var preview = new PreviewRenderUtility();
            var copy = new GameObject("Inventory render only");
            preview.AddSingleGO(copy);
            try
            {
                foreach (var mf in source.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (!mf.sharedMesh || !mr || !mr.enabled) continue;
                    var part = new GameObject(mf.name);
                    part.transform.SetParent(copy.transform, false);
                    var matrix = source.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                    part.transform.localPosition = matrix.GetColumn(3);
                    part.transform.localRotation = matrix.rotation;
                    part.transform.localScale = matrix.lossyScale;
                    part.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                    var renderer = part.AddComponent<MeshRenderer>();
                    renderer.sharedMaterials = mr.sharedMaterials;
                    var block = new MaterialPropertyBlock(); mr.GetPropertyBlock(block); renderer.SetPropertyBlock(block);
                }
                var rs = copy.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) throw new Exception("No renderable meshes: " + paths[i]);
                var bounds = rs[0].bounds; foreach (var r in rs) bounds.Encapsulate(r.bounds);
                var camera = preview.camera;
                camera.orthographic = true;
                camera.transform.rotation = Quaternion.Euler(12, 155, 0);
                float radius = bounds.extents.magnitude;
                camera.transform.position = bounds.center - camera.transform.forward * radius * 5;
                camera.orthographicSize = radius * 1.12f;
                camera.nearClipPlane = radius * .01f; camera.farClipPlane = radius * 12;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
                preview.ambientColor = new Color(.65f, .65f, .65f);
                preview.lights[0].intensity = 1.4f; preview.lights[0].transform.rotation = Quaternion.Euler(35, 35, 0);
                preview.lights[1].intensity = 1; preview.lights[1].transform.rotation = Quaternion.Euler(315, 210, 0);
                preview.BeginPreview(new Rect(0, 0, 512, 512), GUIStyle.none);
                preview.Render(true);
                var rendered = preview.EndPreview();
                var previous = RenderTexture.active;
                var rt = RenderTexture.GetTemporary(512, 512, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(rendered, rt); RenderTexture.active = rt;
                var png = new Texture2D(512, 512, TextureFormat.RGBA32, false);
                png.ReadPixels(new Rect(0, 0, 512, 512), 0, 0); png.Apply();
                // Some supplied glass materials use additive RGB with zero alpha.
                // Render an independent silhouette so their visible RGB survives uGUI blending.
                var maskMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                maskMaterial.SetColor("_BaseColor", Color.white);
                foreach (var r in rs) { r.SetPropertyBlock(null); r.sharedMaterials = r.sharedMaterials.Select(_ => maskMaterial).ToArray(); }
                preview.BeginPreview(new Rect(0, 0, 512, 512), GUIStyle.none);
                preview.Render(true);
                Graphics.Blit(preview.EndPreview(), rt); RenderTexture.active = rt;
                var mask = new Texture2D(512, 512, TextureFormat.RGBA32, false);
                mask.ReadPixels(new Rect(0, 0, 512, 512), 0, 0); mask.Apply();
                var colors = png.GetPixels32(); var coverage = mask.GetPixels32();
                for (int p = 0; p < colors.Length; p++) colors[p].a = coverage[p].r;
                png.SetPixels32(colors); png.Apply();
                UnityEngine.Object.DestroyImmediate(mask); UnityEngine.Object.DestroyImmediate(maskMaterial);
                string file = output + "/Icon_" + names[i] + ".png";
                File.WriteAllBytes(file, png.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(png); RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
                AssetDatabase.ImportAsset(file);
                var importer = (TextureImporter)AssetImporter.GetAtPath(file);
                importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true; importer.mipmapEnabled = false; importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
                manifest.Add(file + "\t" + paths[i]);
            }
            finally { preview.Cleanup(); }
        }
        File.WriteAllLines(output + "/IconSources.tsv", manifest);
        AssetDatabase.Refresh();
    }
    [Serializable] public class Entry
    {
        public string id, path, name, itemName, icon, prefab;
        public bool active;
        public string[] meshes, materials;
        public Vector3 size;
    }
    [Serializable] public class Report { public string scene; public bool dirty; public List<Entry> pickups = new List<Entry>(); public List<Entry> vessels = new List<Entry>(); }
    static Entry Describe(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>(true);
        var bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds();
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);
        var pickup = go.GetComponent<PickupItem>();
        return new Entry { id = GlobalObjectId.GetGlobalObjectIdSlow(go).ToString(), path = Hierarchy(go.transform), name = go.name,
            itemName = pickup ? pickup.itemName : "", icon = pickup && pickup.itemIcon ? AssetDatabase.GetAssetPath(pickup.itemIcon) : "",
            prefab = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go), active = go.activeInHierarchy, size = bounds.size,
            meshes = go.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh).Select(m => AssetDatabase.GetAssetPath(m.sharedMesh) + " | " + m.sharedMesh.name).ToArray(),
            materials = renderers.SelectMany(r => r.sharedMaterials).Where(m => m).Select(m => AssetDatabase.GetAssetPath(m) + " | " + m.name + " | " + m.shader.name).Distinct().ToArray() };
    }
    static void Audit()
    {
        var scene = SceneManager.GetActiveScene();
        var report = new Report { scene = scene.path, dirty = scene.isDirty };
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var p in root.GetComponentsInChildren<PickupItem>(true)) report.pickups.Add(Describe(p.gameObject));
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if ((n.Contains("bottle") || n.Contains("beaker") || n.Contains("flask") || n.Contains("test_tube") || n.Contains("cylinder") || n.Contains("dropper") || n.Contains("spirit_lamp")) && t.GetComponentsInChildren<MeshFilter>(true).Length > 0)
                    report.vessels.Add(Describe(t.gameObject));
            }
        }
        Directory.CreateDirectory(Work);
        File.WriteAllText(Work + "/audit.json", JsonUtility.ToJson(report, true));
    }
}
