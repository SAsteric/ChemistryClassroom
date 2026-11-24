#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// Editor helpers for the ChemistryHUD.
/// Menu: Chemistry > HUD
/// - Add HUD To Current Scene: creates the HUD object AND its whole UI
///   hierarchy (HUDCanvas with slots, name card, pick-up indicator, DROP
///   button, key hints, reaction toast) as real, editable scene objects.
///   Select any part in the Hierarchy and move it in the scene view; the
///   layout saves with the scene. One undo removes everything.
/// - Rebuild UI In This Scene: re-creates the hierarchy for a HUD whose
///   UI was deleted or was never built (component added by hand).
/// - Create Or Update HUD Prefab: saves component + hierarchy as one
///   prefab under Assets/ChemistryHUD. Internal references are kept, so
///   dragging the prefab into any map gives a complete, editable HUD.
/// - Check Scene HUD Setup: prints a report for the open scene: HUD present
///   and built? duplicates? gameplay objects? old inventory UI wired?
///   pickup icons? custom sprites? AudioManager for sounds? reaction
///   database?
/// This file MUST sit in a folder named "Editor" (any folder named Editor).
public static class ChemistryHudMenu
{
    private const string PrefabFolder = "Assets/ChemistryHUD";
    private const string PrefabPath = PrefabFolder + "/ChemistryHUD.prefab";

    // ---------------------------------------------------------------- add to scene

    [MenuItem("Chemistry/HUD/Add HUD To Current Scene")]
    private static void AddToScene()
    {
        ChemistryHUD existing = Object.FindAnyObjectByType<ChemistryHUD>(FindObjectsInactive.Include);
        if (existing != null)
        {
            Debug.Log("[ChemistryHUD] Scene already has one on '" + existing.gameObject.name + "'" +
                (existing.IsBuilt ? "." : " - but its UI hierarchy is missing. " +
                "Run Chemistry > HUD > Rebuild UI In This Scene."));
            Selection.activeGameObject = existing.gameObject;
            return;
        }

        Undo.SetCurrentGroupName("Add Chemistry HUD");
        int group = Undo.GetCurrentGroup();

        GameObject go = new GameObject("ChemistryHUD");
        Undo.RegisterCreatedObjectUndo(go, "Add Chemistry HUD");
        ChemistryHUD hud = Undo.AddComponent<ChemistryHUD>(go);
        hud.BuildUiNow();   // creates the HUDCanvas hierarchy under the object
        CreateOutlineShader();   // the outline shader asset (no-op when it exists)

        Selection.activeGameObject = go;
        MarkSceneDirty();
        Undo.CollapseUndoOperations(group);
        Debug.Log("[ChemistryHUD] Added to scene. The whole UI lives under the HUDCanvas child - " +
            "select any part of it and move it in the scene view. Save the scene to keep it.");
    }

    // ---------------------------------------------------------------- rebuild

    [MenuItem("Chemistry/HUD/Rebuild UI In This Scene")]
    private static void RebuildUi()
    {
        ChemistryHUD hud = Object.FindAnyObjectByType<ChemistryHUD>(FindObjectsInactive.Include);
        if (hud == null)
        {
            Debug.LogWarning("[ChemistryHUD] No ChemistryHUD in this scene - " +
                "use Chemistry > HUD > Add HUD To Current Scene first.");
            return;
        }

        Undo.SetCurrentGroupName("Rebuild Chemistry HUD UI");
        int group = Undo.GetCurrentGroup();

        hud.RebuildUiNow();
        CreateOutlineShader();   // the outline shader asset (no-op when it exists)

        Selection.activeGameObject = hud.gameObject;
        MarkSceneDirty();
        Undo.CollapseUndoOperations(group);
        Debug.Log("[ChemistryHUD] UI hierarchy rebuilt on '" + hud.gameObject.name +
            "'. Positions are back to the defaults; settings on the component were kept.");
    }

    // ---------------------------------------------------------------- prefab

    [MenuItem("Chemistry/HUD/Create Or Update HUD Prefab")]
    private static void CreateOrUpdatePrefab()
    {
        if (!Directory.Exists(PrefabFolder))
        {
            Directory.CreateDirectory(PrefabFolder);
            AssetDatabase.Refresh();
        }

        // Build a fresh instance from scratch: no scene reference can ever
        // leak into the prefab, and the internal references (component ->
        // its own children) serialize correctly.
        GameObject go = new GameObject("ChemistryHUD");
        ChemistryHUD hud = go.AddComponent<ChemistryHUD>();
        hud.BuildUiNow(false);   // no undo registration for temporary objects

        bool existed = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null;
        PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
        Object.DestroyImmediate(go);

        Object prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        Selection.activeObject = prefab;
        EditorGUIUtility.PingObject(prefab);
        Debug.Log("[ChemistryHUD] Prefab " + (existed ? "updated" : "created") + " at " + PrefabPath +
            ". Drag it into any map scene - it carries the whole UI hierarchy with it.");
    }

    // ---------------------------------------------------------------- check scene

    [MenuItem("Chemistry/HUD/Check Scene HUD Setup")]
    private static void CheckScene()
    {
        Scene scene = SceneManager.GetActiveScene();
        Debug.Log("[ChemistryHUD] === Scene check: '" + scene.name + "' ===");

        // 1. The HUD itself + its hierarchy.
        ChemistryHUD[] huds = Object.FindObjectsByType<ChemistryHUD>(FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        if (huds.Length == 0)
        {
            Debug.LogWarning("[ChemistryHUD] No ChemistryHUD in this scene - the HUD only " +
                "appears where you add it. Use 'Chemistry > HUD > Add HUD To Current Scene' " +
                "or drag in the prefab. (Auto-spawn exists but is OFF by default.)");
        }
        else
        {
            foreach (ChemistryHUD h in huds)
            {
                if (h == null) continue;
                Debug.Log("[ChemistryHUD] OK: HUD on '" + h.gameObject.name + "'" +
                    (h.IsBuilt ? " (UI hierarchy built)" : " (UI MISSING - run Chemistry > HUD > Rebuild UI In This Scene)") +
                    (h.gameObject.activeInHierarchy ? "" : " (inactive!)"));
            }

            // 1b. Duplicate check: two HUD objects in one scene would fight
            //     over the screen. The runtime guard switches extras off,
            //     but the scene should simply not contain them.
            if (huds.Length > 1)
            {
                string names = "";
                foreach (ChemistryHUD h in huds)
                    if (h != null) names += (names == "" ? "" : ", ") + h.gameObject.name;
                Debug.LogWarning("[ChemistryHUD] " + huds.Length + " HUD objects in this scene (" +
                    names + "). At runtime only one of them runs, but delete the extras " +
                    "to keep the scene clean.");
            }
        }

        // 2. Gameplay objects the HUD works with.
        InventoryManager inv = Object.FindAnyObjectByType<InventoryManager>(FindObjectsInactive.Include);
        PlayerInteract inter = Object.FindAnyObjectByType<PlayerInteract>(FindObjectsInactive.Include);
        PlayerController player = Object.FindAnyObjectByType<PlayerController>(FindObjectsInactive.Include);
        PickupItem[] items = Object.FindObjectsByType<PickupItem>(FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        Debug.Log(inv != null
            ? "[ChemistryHUD] OK: InventoryManager on '" + inv.gameObject.name + "'."
            : "[ChemistryHUD] Note: no InventoryManager - slots stay empty (HUD dormant if nothing else here).");
        Debug.Log(inter != null
            ? "[ChemistryHUD] OK: PlayerInteract on '" + inter.gameObject.name + "'."
            : "[ChemistryHUD] Note: no PlayerInteract - pick-up indicator falls back to 3m range.");
        Debug.Log(player != null
            ? "[ChemistryHUD] OK: PlayerController found - the HUD hides its main parts while its lab-table mode (isOnTable) is active, and the side arrows switch views through its SwitchToCam... methods."
            : "[ChemistryHUD] Note: no PlayerController - the HUD cannot detect lab-table mode, so the side arrows never appear.");
        Debug.Log("[ChemistryHUD] " + items.Length + " PickupItem(s) in scene.");

        // 3. Old UI still wired into the manager: the HUD hides it at
        //    runtime automatically, this just tells you it is there.
        if (inv != null)
        {
            int wired = 0;
            if (inv.slotIcons != null)
                foreach (Image img in inv.slotIcons) if (img != null) wired++;
            if (inv.itemNameText != null) wired++;
            if (wired > 0)
                Debug.Log("[ChemistryHUD] OK: " + wired + " old inventory UI parts found - they are " +
                    "hidden automatically at runtime by the HUD.");
        }

        // 4. Pick-up icons: an icon-less item shows a filled but iconless
        //    slot; better to catch it here than mid-playtest.
        int missingIcons = 0;
        foreach (PickupItem it in items)
            if (it != null && it.itemIcon == null) missingIcons++;
        if (missingIcons > 0)
            Debug.LogWarning("[ChemistryHUD] " + missingIcons + " PickupItem(s) have no itemIcon " +
                "sprite: their slots show up filled but without a picture. (Tools > Lab > " +
                "Render Inventory Icons can render icons from your 3D models.)");

        // 5. Sounds: the HUD plays the team's AudioManager clips on pickup /
        //    equip / drop / reaction when one exists.
        AudioManager audio = Object.FindAnyObjectByType<AudioManager>(FindObjectsInactive.Include);
        Debug.Log(audio != null
            ? "[ChemistryHUD] OK: AudioManager on '" + audio.gameObject.name + "' - HUD sounds will play."
            : "[ChemistryHUD] Note: no AudioManager in this scene - HUD sounds stay silent.");

        // 6. Reactions: the toast hooks the team's BeakerController through
        //    the log line it prints when a reaction starts; the beaker
        //    needs the generated database.
        BeakerController beaker = Object.FindAnyObjectByType<BeakerController>(FindObjectsInactive.Include);
        Debug.Log(beaker != null
            ? "[ChemistryHUD] OK: BeakerController found - its reactions show up as the HUD's reaction toast."
            : "[ChemistryHUD] Note: no BeakerController in this scene - the reaction toast stays unused (fine).");
        ReactionDatabase db = AssetDatabase.LoadAssetAtPath<ReactionDatabase>(
            "Assets/Resources/ReactionDatabase.asset");
        if (db != null && db.reactions != null)
            Debug.Log("[ChemistryHUD] OK: ReactionDatabase found with " + db.reactions.Count + " reactions.");
        else
            Debug.Log("[ChemistryHUD] Note: no Assets/Resources/ReactionDatabase.asset - run " +
                "Tools > Chemistry > Generate Compounds, Reactions & Database first.");

        // 7. Custom sprites: report which ones the HUD will pick up. Works
        //    two ways - dragged onto the HUD component, or dropped into
        //    Assets/Resources/ChemistryHUD/ with the fixed file names.
        string[] spriteNames = { "Slot", "SlotFill", "Keycap", "PickupBadge", "DropButton", "Card", "Glow" };
        int fromResources = 0;
        foreach (string n in spriteNames)
            if (AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Resources/ChemistryHUD/" + n + ".png") != null)
                fromResources++;
        if (fromResources > 0)
            Debug.Log("[ChemistryHUD] OK: " + fromResources + "/7 custom sprite(s) found in " +
                "Assets/Resources/ChemistryHUD/ - the HUD auto-loads them at runtime.");
        else
            Debug.Log("[ChemistryHUD] No custom sprites in Assets/Resources/ChemistryHUD/ - " +
                "the HUD uses its built-in generated shapes. Drop PNGs there (Slot.png, Keycap.png, ...) " +
                "or drag sprites onto the HUD component to customize.");

        Debug.Log("[ChemistryHUD] === Check done ===");
    }

    private static void MarkSceneDirty()
    {
        if (!Application.isPlaying)
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }

    // ---------------------------------------------------------------- outline shader
    //
    // The HUD's item outline draws an inverted-hull shell mesh with the
    // shader "ChemistryHUD/OutlineShell". Shader.Find only resolves shaders
    // that exist as assets, so this writes the .shader file into
    // Assets/Resources/ChemistryHUD/ (created if missing) and imports it.
    // Run once per project; Add/Rebuild call it too, so in practice it
    // just always exists.

    private const string ShaderFolder = "Assets/Resources/ChemistryHUD";
    private const string ShaderPath = ShaderFolder + "/OutlineShell.shader";

    [MenuItem("Chemistry/HUD/Create Outline Shader (Resources)")]
    private static void CreateOutlineShader()
    {
        if (File.Exists(ShaderPath))
        {
            Debug.Log("[ChemistryHUD] Outline shader already exists: " + ShaderPath);
            return;
        }
        if (!Directory.Exists(ShaderFolder)) Directory.CreateDirectory(ShaderFolder);
        File.WriteAllText(ShaderPath,
            "Shader \"ChemistryHUD/OutlineShell\"\n" +
            "{\n" +
            "    Properties\n" +
            "    {\n" +
            "        _Color (\"Outline Color\", Color) = (0.35, 0.95, 0.55, 1)\n" +
            "    }\n" +
            "    SubShader\n" +
            "    {\n" +
            "        Tags { \"RenderType\"=\"Transparent\" \"Queue\"=\"Geometry+1\" }\n" +
            "        Cull Front\n" +
            "        ZWrite Off\n" +
            "        Blend SrcAlpha OneMinusSrcAlpha\n" +
            "        Pass\n" +
            "        {\n" +
            "            CGPROGRAM\n" +
            "            #pragma vertex vert\n" +
            "            #pragma fragment frag\n" +
            "            #include \"UnityCG.cginc\"\n" +
            "\n" +
            "            fixed4 _Color;\n" +
            "\n" +
            "            float4 vert(float4 v : POSITION) : SV_POSITION\n" +
            "            {\n" +
            "                return UnityObjectToClipPos(v);\n" +
            "            }\n" +
            "\n" +
            "            fixed4 frag() : SV_Target\n" +
            "            {\n" +
            "                return _Color;\n" +
            "            }\n" +
            "            ENDCG\n" +
            "        }\n" +
            "    }\n" +
            "}\n");
        AssetDatabase.ImportAsset(ShaderPath);
        Debug.Log("[ChemistryHUD] Outline shader written: " + ShaderPath +
            " - the item outline now works in builds too (no more fallback brackets).");
    }
}
#endif 