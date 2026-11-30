using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ElectrolysisDemoSetup
{
    private const string Root = "Assets/LabEffects/";
    private const string RigName = "Electrolysis VFX";

    [MenuItem("Chemistry/Lab Effects/Set Up Electrolysis VFX")]
    private static void Setup()
    {
        GameObject selected = Selection.activeGameObject;
        if (EditorApplication.isPlayingOrWillChangePlaymode || selected == null ||
            !selected.scene.IsValid() || !selected.scene.isLoaded || EditorUtility.IsPersistent(selected))
        {
            Debug.LogWarning("In Edit Mode, select the Electrolysis_Apparatus instance in the Hierarchy first.");
            return;
        }

        Transform machine = selected.transform;
        Renderer solution = FindRenderer(machine, "Liquid_U");
        Renderer glass = FindRenderer(machine, "GlassTube_U");
        Renderer cathode = FindRenderer(machine, "Cathode");
        Renderer anode = FindRenderer(machine, "Anode");
        Transform displayAnchor = Find(machine, "VoltageDisplayAnchor");
        if (!solution || !glass || !cathode || !anode || !displayAnchor)
        {
            Debug.LogError("Select the Electrolysis_Apparatus root. Liquid_U, GlassTube_U, Cathode, Anode and VoltageDisplayAnchor are required.", selected);
            return;
        }

        Transform previous = machine.Find(RigName);
        if (previous && previous.GetComponent<ElectrolysisVisual>())
        {
            Selection.activeGameObject = previous.gameObject;
            return;
        }

        Material baseline = solution.sharedMaterial;
        Material liquidMaterial = MaterialAsset("Electrolysis_Liquid", "LabEffects/ElectrolysisLiquid", Color.white);
        Material electrodeMaterial = MaterialAsset("Electrolysis_Electrode", "LabEffects/ElectrolysisElectrode", Color.white);
        Material crystalMaterial = MaterialAsset("Electrolysis_Crystal", "Universal Render Pipeline/Lit",
            new Color(0.72f, 0.34f, 0.15f));
        Material sedimentMaterial = MaterialAsset("Electrolysis_Sediment", "Universal Render Pipeline/Lit", Color.white);
        Material indicatorMaterial = MaterialAsset("Electrolysis_Indicator", "Universal Render Pipeline/Lit",
            new Color(0.05f, 0.45f, 0.17f));
        Material bubble = LoadMaterial("MAT_Bubble");
        Material vapor = LoadMaterial("MAT_Vapor");
        if (!liquidMaterial || !electrodeMaterial || !crystalMaterial || !sedimentMaterial ||
            !indicatorMaterial || !bubble || !vapor)
        {
            Debug.LogError("Could not load the electrolysis shaders or particle materials.");
            return;
        }

        indicatorMaterial.EnableKeyword("_EMISSION");
        indicatorMaterial.SetColor("_EmissionColor", new Color(0.08f, 1.1f, 0.3f));
        EditorUtility.SetDirty(indicatorMaterial);

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Set up electrolysis demo");
        try
        {
            if (previous)
                Undo.DestroyObjectImmediate(previous.gameObject);
            BuildRig(machine, selected, solution, glass, cathode, anode, displayAnchor, baseline,
                liquidMaterial, electrodeMaterial, crystalMaterial, sedimentMaterial, indicatorMaterial, bubble, vapor);
            Undo.CollapseUndoOperations(undoGroup);
        }
        catch
        {
            Undo.RevertAllDownToGroup(undoGroup);
            throw;
        }
    }

    private static void BuildRig(Transform machine, GameObject selected, Renderer solution, Renderer glass,
        Renderer cathode, Renderer anode, Transform displayAnchor, Material baseline, Material liquidMaterial,
        Material electrodeMaterial, Material crystalMaterial, Material sedimentMaterial, Material indicatorMaterial,
        Material bubble, Material vapor)
    {
        Transform rig = Child(machine, RigName);
        rig.SetPositionAndRotation(solution.bounds.center,
            Quaternion.LookRotation(Vector3.Cross(cathode.bounds.center - anode.bounds.center, Vector3.up), Vector3.up));

        Bounds water = InRig(solution, rig);
        Bounds vessel = InRig(glass, rig);
        Renderer[] rods = { cathode, anode };
        Transform[] tips = new Transform[2];
        Transform[] outlets = new Transform[2];
        Transform[] crystals = new Transform[2];
        Renderer[] coatings = new Renderer[2];
        Vector3[] surfaces = new Vector3[2];
        float[] lengths = new float[2];
        float[] widths = new float[2];

        float radius = water.extents.z;
        float levelRange = Mathf.Max(0, Mathf.Min(radius * 1.25f, (vessel.max.y - water.max.y) * 0.6f));
        float bendHeight = water.min.y + radius * 2;
        for (int i = 0; i < rods.Length; i++)
        {
            string pole = i == 0 ? "Cathode" : "Anode";
            Bounds rod = InRig(rods[i], rig);
            Vector3 center = rod.center;
            surfaces[i] = new Vector3(center.x, water.max.y, center.z);
            tips[i] = Child(rig, pole + " tip");
            tips[i].localPosition = new Vector3(center.x, rod.min.y, center.z);
            widths[i] = Mathf.Min(rod.extents.x, rod.extents.z);
            lengths[i] = Mathf.Max(widths[i], water.max.y - rod.min.y);
            Vector3 coatingCenter = tips[i].localPosition + Vector3.up * (lengths[i] / 2);
            coatings[i] = Primitive(rig, PrimitiveType.Cylinder, pole + " coating", coatingCenter, electrodeMaterial);
            coatings[i].enabled = false;
            crystals[i] = Child(rig, pole + " crystal cluster");
            crystals[i].localPosition = tips[i].localPosition;
            for (int point = 0; point < 6; point++)
            {
                float angle = point * Mathf.PI / 3;
                Vector3 radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                Renderer crystal = Primitive(crystals[i], PrimitiveType.Cube, "Crystal",
                    radial * 1.15f + Vector3.up * ((point % 3) * 0.72f), crystalMaterial);
                crystal.transform.localScale = new Vector3(0.46f, 1.7f, 0.48f);
                crystal.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (Vector3.up + radial * 0.7f).normalized);
            }
            crystals[i].gameObject.SetActive(false);

            Transform left = Find(machine, "GlassValve_L");
            Transform right = Find(machine, "GlassValve_R");
            Transform outlet = ClosestValve(rods[i].bounds.center, left, right);
            outlets[i] = Child(rig, pole + " gas outlet");
            outlets[i].position = outlet ? outlet.position : rig.TransformPoint(surfaces[i] + Vector3.up * radius);
        }

        Renderer sediment = Primitive(rig, PrimitiveType.Sphere, "Settled precipitate",
            new Vector3(water.center.x, water.min.y + radius * 0.3f, water.center.z), sedimentMaterial);
        sediment.gameObject.SetActive(false);

        Vector3 displayPosition = rig.InverseTransformPoint(displayAnchor.position);
        Vector3 front = new Vector3(0, 0, Mathf.Sign(displayPosition.z));
        if (front == Vector3.zero)
            front = Vector3.back;

        Transform textObject = Child(rig, "Voltage display", true);
        textObject.localPosition = displayPosition + Vector3.right * radius * 0.5063f;
        textObject.localRotation = Quaternion.LookRotation(-front, Vector3.up);
        TextMeshPro display = Undo.AddComponent<TextMeshPro>(textObject.gameObject);
        display.fontSize = 11.5f;
        display.rectTransform.sizeDelta = new Vector2(5, 2);
        display.alignment = TextAlignmentOptions.Center;
        display.color = new Color(0.28f, 1, 0.57f);
        textObject.localScale = Vector3.one * radius * 0.75f;

        Renderer indicator = Primitive(rig, PrimitiveType.Sphere, "Power indicator",
            displayPosition + Vector3.left * radius * 2.2f - front * radius * 0.05f, indicatorMaterial);
        indicator.transform.localScale = new Vector3(0.65f, 0.65f, 0.14f) * radius;
        indicator.enabled = false;

        Undo.RecordObject(solution, "Assign electrolysis liquid shader");
        Material[] liquidSlots = solution.sharedMaterials;
        for (int slot = 0; slot < liquidSlots.Length; slot++)
            liquidSlots[slot] = liquidMaterial;
        solution.sharedMaterials = liquidSlots;
        PrefabUtility.RecordPrefabInstancePropertyModifications(solution);

        var liquid = Undo.AddComponent<ElectrolysisLiquid>(rig.gameObject);
        liquid.Configure(solution, tips, surfaces, radius, levelRange, bendHeight);
        if (baseline && baseline.HasProperty("_BaseColor"))
        {
            var serialized = new SerializedObject(liquid);
            Color tint = baseline.GetColor("_BaseColor");
            tint.a = Mathf.Min(tint.a, 0.48f);
            serialized.FindProperty("initialColor").colorValue = tint;
            serialized.ApplyModifiedProperties();
        }
        liquid.ResetLiquid();

        var electrodeEffects = Undo.AddComponent<ElectrolysisElectrodes>(rig.gameObject);
        electrodeEffects.Configure(coatings, crystals, lengths, widths);
        var particleEffects = Undo.AddComponent<ElectrolysisParticles>(rig.gameObject);
        particleEffects.Configure(liquid,
            Particles(rig, "Electrode bubbles", bubble),
            Particles(rig, "Surface ripples", bubble, true),
            Particles(rig, "Vented gas", vapor),
            Particles(rig, "Suspended precipitate", bubble),
            outlets, sediment.transform);
        var visual = Undo.AddComponent<ElectrolysisVisual>(rig.gameObject);
        visual.Configure(particleEffects, liquid, electrodeEffects, indicator, display);
        visual.ResetVisuals();

        EditorSceneManager.MarkSceneDirty(selected.scene);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = rig.gameObject;
    }

    private static Transform Find(Transform root, string name) =>
        root.GetComponentsInChildren<Transform>(true).FirstOrDefault(item => item.name == name);

    private static Renderer FindRenderer(Transform root, string name)
    {
        Transform item = Find(root, name);
        return item ? item.GetComponentInChildren<MeshRenderer>(true) : null;
    }

    private static Transform ClosestValve(Vector3 rod, Transform left, Transform right)
    {
        if (!left || !right)
            return left ? left : right;
        return (left.position - rod).sqrMagnitude < (right.position - rod).sqrMagnitude ? left : right;
    }

    private static Bounds InRig(Renderer renderer, Transform rig)
    {
        Bounds local = renderer.localBounds;
        Bounds result = new Bounds(rig.InverseTransformPoint(renderer.transform.TransformPoint(local.center)), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = new Vector3((i & 1) == 0 ? local.min.x : local.max.x,
                (i & 2) == 0 ? local.min.y : local.max.y, (i & 4) == 0 ? local.min.z : local.max.z);
            result.Encapsulate(rig.InverseTransformPoint(renderer.transform.TransformPoint(corner)));
        }
        return result;
    }

    private static Transform Child(Transform parent, string name, bool text = false)
    {
        var child = text ? new GameObject(name, typeof(RectTransform)) : new GameObject(name);
        Undo.RegisterCreatedObjectUndo(child, name);
        Undo.SetTransformParent(child.transform, parent, name);
        child.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        child.transform.localScale = Vector3.one;
        return child.transform;
    }

    private static Renderer Primitive(Transform parent, PrimitiveType type, string name, Vector3 position, Material material)
    {
        GameObject obj = GameObject.CreatePrimitive(type);
        obj.name = name;
        Undo.RegisterCreatedObjectUndo(obj, name);
        Undo.SetTransformParent(obj.transform, parent, name);
        obj.transform.SetLocalPositionAndRotation(position, Quaternion.identity);
        obj.transform.localScale = Vector3.one;
        Undo.DestroyObjectImmediate(obj.GetComponent<Collider>());
        Renderer renderer = obj.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return renderer;
    }

    private static Material LoadMaterial(string name) =>
        AssetDatabase.LoadAssetAtPath<Material>(Root + "Materials/" + name + ".mat");

    private static Material MaterialAsset(string name, string shaderName, Color color)
    {
        Material existing = LoadMaterial(name);
        if (existing)
            return existing;

        Shader shader = Shader.Find(shaderName);
        if (!shader)
            return null;

        var material = new Material(shader);
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        AssetDatabase.CreateAsset(material, Root + "Materials/" + name + ".mat");
        return material;
    }

    private static ParticleSystem Particles(Transform rig, string name, Material material, bool horizontal = false)
    {
        Transform obj = Child(rig, name);
        var system = Undo.AddComponent<ParticleSystem>(obj.gameObject);
        var main = system.main;
        main.playOnAwake = true;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 256;
        var emission = system.emission;
        emission.enabled = false;
        var shape = system.shape;
        shape.enabled = false;

        ParticleSystemRenderer renderer = obj.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        if (horizontal)
            renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;

        var size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = horizontal
            ? new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.18f, 1, 1))
            : new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.75f, 1, 1));

        var fade = system.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0.85f, 0.65f), new GradientAlphaKey(0, 1) });
        fade.color = gradient;
        return system;
    }
}

[CustomEditor(typeof(ElectrolysisVisual))]
public sealed class ElectrolysisVisualInspector : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();
        if (!Application.isPlaying)
            EditorGUILayout.HelpBox("Enter Play Mode and use the Scene view to preview the machine.", MessageType.Info);

        var visual = (ElectrolysisVisual)target;
        using (new EditorGUI.DisabledScope(!Application.isPlaying))
        {
            if (GUILayout.Button("Bubbles and power")) visual.DemoBubbles();
            if (GUILayout.Button("Liquid color and levels")) visual.DemoLiquid();
            if (GUILayout.Button("Deposit, corrosion and crystals")) visual.DemoElectrodes();
            if (GUILayout.Button("Precipitate and gas")) visual.DemoParticles();
            if (GUILayout.Button("Stop")) visual.DemoStop();
            if (GUILayout.Button("Reset")) visual.DemoReset();
        }
    }
}
