using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// NOTE: if the compiler cannot find SubstanceData / Beaker / ReactionData etc.,
// your chemistry scripts use namespaces. Open Beaker.cs and SubstanceData.cs,
// look at their "namespace ..." lines, and add matching "using ...;" lines.

/// One-click builder for the drag-and-drop chemistry lab.
/// Menu: Chemistry > Build Drag-Drop Lab In Current Scene
/// - Reuses the flask that already has a Beaker component if the scene has one.
/// - Puts the heat lamp UNDER the flask and lifts the flask on top of it;
///   a real particle flame burns in the gap while heating.
/// - Uses ModelsLab models by name when it can find them, otherwise primitives.
/// - Picks up to 8 starter substances from your ReactionData assets.
/// Safe to run again: it removes the previous build first.
public static class DragDropLabBuilder
{
    private const string FlaskModel = "Erlenmeyer_flask";
    private const string TubeModel = "Glass_Lab_test_tube";
    private const string LampModel = "Spirit_Lamp";

    private const string RootName = "DragDropLabStation";
    private const string ItemsName = "LabItems";
    private const string RodName = "StirRod";
    private const string LampName = "HeatLamp";

    // Air gap between the lamp top and the flask bottom, where the flame burns.
    private const float FlameGap = 0.055f;

    [MenuItem("Chemistry/Build Drag-Drop Lab In Current Scene")]
    public static void Build()
    {
        // 0. Remove a previous build FIRST. Doing this before the lamp is
        // placed matters: the old lamp must not be detected as the "table
        // surface" under the flask, otherwise the new lamp stacks on top of
        // the old one and the flask climbs higher on every rebuild.
        GameObject previous = GameObject.Find(RootName);
        if (previous == null)
        {
            DragDropLabStation oldStation = FindStation();
            if (oldStation != null) previous = oldStation.gameObject;
        }
        if (previous != null) Undo.DestroyObjectImmediate(previous);

        // 1. Flask: reuse the existing Beaker if there is one.
        Beaker beaker = FindBeaker();
        bool reusedFlask = beaker != null;
        float surfaceY;

        if (beaker != null)
        {
            Vector3 p = beaker.transform.position;
            surfaceY = FindSurfaceY(p.x, p.z, beaker.transform);
            if (float.IsNaN(surfaceY)) surfaceY = GetBounds(beaker.gameObject).min.y;
        }
        else
        {
            surfaceY = FindSurfaceY(0f, 0f, null);
            if (float.IsNaN(surfaceY))
            {
                CreateBench();
                surfaceY = 0.4f;
            }
            beaker = CreateFlask(surfaceY);
        }

        // 2. Heat lamp UNDER the flask, then lift the flask on top of it.
        Vector3 c0 = beaker.transform.position;
        GameObject lamp = CreateLamp(new Vector3(c0.x, surfaceY, c0.z));
        Bounds lampB = GetBounds(lamp);
        LiftFlaskTo(beaker, lampB.max.y + FlameGap);

        // 3. Liquid visuals + database + collider.
        FixUpBeaker(beaker);

        Vector3 c = beaker.transform.position;

        // 4. Station root.
        GameObject root = new GameObject(RootName);
        root.transform.position = new Vector3(c.x, surfaceY, c.z);
        DragDropLabStation station = root.AddComponent<DragDropLabStation>();
        station.beaker = beaker;

        lamp.transform.SetParent(root.transform, true);
        station.heatLamp = lamp;

        // 5. Items.
        GameObject itemsRoot = new GameObject(ItemsName);
        itemsRoot.transform.SetParent(root.transform, false);

        List<SubstanceData> substances = PickSubstances(8);
        List<LabItem> items = new List<LabItem>();
        for (int i = 0; i < substances.Count; i++)
        {
            float t = substances.Count == 1 ? 0.5f : i / (float)(substances.Count - 1);
            float x = Mathf.Lerp(-0.52f, 0.52f, t);
            Vector3 pos = new Vector3(c.x + x, surfaceY, c.z + 0.44f);
            items.Add(CreateItem(substances[i], itemsRoot.transform, pos));
        }
        station.items = items;

        // 6. Stir rod.
        GameObject rod = CreateRod(new Vector3(c.x + 0.17f, surfaceY, c.z + 0.12f));
        rod.transform.SetParent(root.transform, true);
        station.stirRod = rod;

        // 7. Flame in the gap between lamp and flask.
        GameObject flame = CreateFlame(new Vector3(c.x, lampB.max.y + 0.006f, c.z));
        flame.transform.SetParent(root.transform, true);
        station.flameObject = flame;

        Undo.RegisterCreatedObjectUndo(root, "Build Drag-Drop Lab");
        AssetDatabase.SaveAssets();

        string msg = "Drag-and-drop lab built.\n\n" +
            (reusedFlask
                ? "Reused the existing flask and lifted it on top of the heat lamp.\n"
                : "Created a new flask sitting on top of the heat lamp.\n") +
            "Items: " + items.Count + " (names only show on hover)\n" +
            "Flask position: " + beaker.transform.position + "\n\n" +
            "NOTE: the flask is now ~" + (lampB.size.y + FlameGap).ToString("F2") +
            " m higher than before - nudge your LabCamera if the framing is off.\n\n" +
            (items.Count == 0
                ? "WARNING: no ReactionData or ElementData assets were found, so no items were created.\n\n"
                : "") +
            "Now press Play, walk to the table and press E.\n" +
            "Remember to save the scene (Ctrl+S).";
        Debug.Log("[DragDropLabBuilder] " + msg);
        EditorUtility.DisplayDialog("Drag-Drop Lab", msg, "OK");
    }

    // ------------------------------------------------------------------ flask

    private static Beaker CreateFlask(float surfaceY)
    {
        GameObject flask = InstantiateModel(FlaskModel, 0.30f);
        if (flask == null)
        {
            flask = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            flask.transform.localScale = new Vector3(0.085f, 0.15f, 0.085f);
        }
        flask.name = "MixingFlask";
        PlaceOn(flask, surfaceY, 0f, 0f);
        return flask.AddComponent<Beaker>();
    }

    // Moves the flask so its bottom sits at targetBottomY (on top of the lamp).
    private static void LiftFlaskTo(Beaker beaker, float targetBottomY)
    {
        Bounds b = GetBounds(beaker.gameObject);
        if (b.size.y <= 0.0001f) return;
        float delta = targetBottomY - b.min.y;
        if (Mathf.Abs(delta) > 0.0005f)
            beaker.transform.position = beaker.transform.position + Vector3.up * delta;
    }

    // Makes sure the Beaker component is usable: database, unitsPerFull,
    // tapered liquid visuals and a click/drop collider.
    private static void FixUpBeaker(Beaker beaker)
    {
        SerializedObject so = new SerializedObject(beaker);

        SerializedProperty pDb = so.FindProperty("database");
        if (pDb != null && pDb.objectReferenceValue == null)
        {
            ReactionDatabase db = Resources.Load<ReactionDatabase>("ReactionDatabase");
            if (db != null) pDb.objectReferenceValue = db;
        }

        SerializedProperty pFull = so.FindProperty("unitsPerFull");
        if (pFull != null)
        {
            if (pFull.propertyType == SerializedPropertyType.Integer && pFull.intValue <= 0) pFull.intValue = 10;
            else if (pFull.propertyType == SerializedPropertyType.Float && pFull.floatValue <= 0f) pFull.floatValue = 10f;
        }

        CleanOldLiquid(beaker);
        CreateFlaskLiquid(beaker, so);
        so.ApplyModifiedProperties();

        if (beaker.GetComponentInChildren<Collider>() == null)
            AddFittedBoxCollider(beaker.gameObject, 0f, 0.02f, 0f);
    }

    // Removes liquid parts from an older build.
    private static void CleanOldLiquid(Beaker beaker)
    {
        string[] oldNames = { "LiquidRoot", "FlaskLiquid", "BeakerVisualDummy" };
        foreach (string n in oldNames)
        {
            Transform t = beaker.transform.Find(n);
            if (t != null) Object.DestroyImmediate(t.gameObject);
        }
    }

    // Creates the tapered FlaskLiquid mesh inside the flask, plus a hidden
    // dummy renderer for the Beaker component's own visual updater.
    private static void CreateFlaskLiquid(Beaker beaker, SerializedObject so)
    {
        Transform flask = beaker.transform;
        Bounds b = GetBounds(flask.gameObject);
        if (b.size.y <= 0.0001f) return;

        float minW = Mathf.Min(b.size.x, b.size.z);
        float baseR = minW * 0.38f;
        float neckR = Mathf.Max(minW * 0.09f, baseR * 0.22f);
        float bodyH = b.size.y * 0.62f;
        float innerBottom = b.min.y + b.size.y * 0.03f;

        GameObject go = new GameObject("FlaskLiquid");
        go.transform.SetParent(flask, false);

        Vector3 ls = flask.lossyScale;
        if (ls.x != 0f && ls.y != 0f && ls.z != 0f)
            go.transform.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);
        go.transform.position = new Vector3(b.center.x, innerBottom, b.center.z);

        go.AddComponent<MeshFilter>();
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = GetSharedMaterial("LabLiquid.mat",
            new Color(0.55f, 0.75f, 0.95f), new Color(0.05f, 0.08f, 0.11f));
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        FlaskLiquid fl = go.AddComponent<FlaskLiquid>();
        fl.baseRadius = baseR;
        fl.neckRadius = neckR;
        fl.bodyHeight = bodyH;
        fl.maxLiquidHeight = bodyH * 1.45f;
        fl.unitsPerFull = 10f;
        fl.RebuildMesh();

        // Hidden dummy so the Beaker's own liquid updater has a valid target
        // without touching the FlaskLiquid mesh.
        GameObject dummy = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(dummy.GetComponent<Collider>());
        dummy.name = "BeakerVisualDummy";
        dummy.transform.SetParent(flask, false);
        dummy.transform.localPosition = Vector3.zero;
        dummy.transform.localScale = Vector3.one * 0.001f;
        dummy.GetComponent<Renderer>().enabled = false;

        AssignObjectRef(so, "liquidRenderer", dummy.GetComponent<Renderer>());
        AssignObjectRef(so, "liquidSurface", dummy.GetComponent<Renderer>());
    }

    // Assigns the value even if the serialized field expects a Renderer,
    // a GameObject or a Transform.
    private static void AssignObjectRef(SerializedObject so, string propName, Object value)
    {
        SerializedProperty p = so.FindProperty(propName);
        if (p == null || value == null) return;

        try { p.objectReferenceValue = value; } catch { }
        if (p.objectReferenceValue != null) return;

        Component comp = value as Component;
        if (comp == null) return;
        try { p.objectReferenceValue = comp.gameObject; } catch { }
        if (p.objectReferenceValue != null) return;

        try { p.objectReferenceValue = comp.transform; } catch { }
    }

    // ------------------------------------------------------------------ items, rod, lamp, flame

    private static LabItem CreateItem(SubstanceData s, Transform parent, Vector3 pos)
    {
        GameObject go = InstantiateModel(TubeModel, 0.14f);
        if (go == null)
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.transform.localScale = new Vector3(0.030f, 0.070f, 0.030f);
        }
        go.name = "Item_" + s.name;
        go.transform.SetParent(parent, true);
        PlaceOn(go, pos.y, pos.x, pos.z);

        if (go.GetComponent<Collider>() == null)
            AddFittedBoxCollider(go, 0.015f, 0.01f, 0.015f);

        // Colored band that identifies the substance.
        Color col = s.isColorless ? new Color(0.80f, 0.88f, 0.96f) : s.DisplayColor;
        Material bandMat = GetSharedMaterial("LabItem_" + s.name + ".mat", col, Color.black);

        Bounds b = GetBounds(go);
        if (b.size.y > 0.0001f)
        {
            GameObject band = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(band.GetComponent<Collider>());
            band.name = "ColorBand";
            band.transform.SetParent(go.transform, false);
            band.transform.localPosition = Vector3.zero;
            Vector3 ls = go.transform.lossyScale;
            float bw = Mathf.Max(b.size.x, b.size.z) * 1.15f;
            if (ls.x != 0f && ls.y != 0f && ls.z != 0f)
                band.transform.localScale = new Vector3(bw / ls.x, b.size.y * 0.30f / ls.y, bw / ls.z);
            band.GetComponent<Renderer>().sharedMaterial = bandMat;
        }

        // Text label above the item.
        TextMesh tm = null;
        Font font = GetFont();
        if (font != null)
        {
            GameObject labelGO = new GameObject("Label");
            labelGO.transform.SetParent(go.transform, true);
            tm = labelGO.AddComponent<TextMesh>();
            tm.font = font;
            tm.text = s.DisplayName;
            tm.fontSize = 44;
            tm.characterSize = 0.0085f;
            tm.anchor = TextAnchor.LowerCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = Color.white;
            MeshRenderer mr = labelGO.GetComponent<MeshRenderer>();
            if (mr == null) mr = labelGO.AddComponent<MeshRenderer>();
            mr.sharedMaterial = font.material;
            Bounds bb = GetBounds(go);
            labelGO.transform.position = new Vector3(bb.center.x, bb.max.y + 0.03f, bb.center.z);
            // Hidden by default: LabItem shows the name on hover / while dragged.
            labelGO.SetActive(false);
        }

        // Hover ring.
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Object.DestroyImmediate(ring.GetComponent<Collider>());
        ring.name = "HoverRing";
        ring.transform.SetParent(go.transform, true);
        Bounds b2 = GetBounds(go);
        ring.transform.position = new Vector3(b2.center.x, b2.min.y + 0.004f, b2.center.z);
        float rw = Mathf.Max(b2.size.x, b2.size.z) * 1.5f;
        Vector3 ls2 = go.transform.lossyScale;
        if (ls2.x != 0f && ls2.y != 0f && ls2.z != 0f)
            ring.transform.localScale = new Vector3(rw / ls2.x, 0.0015f / ls2.y, rw / ls2.z);
        ring.GetComponent<Renderer>().sharedMaterial =
            GetSharedMaterial("LabHoverRing.mat", new Color(0.2f, 1f, 0.4f), new Color(0.1f, 0.9f, 0.3f) * 0.6f);
        ring.SetActive(false);

        LabItem item = go.AddComponent<LabItem>();
        item.substance = s;
        item.unitsPerPour = 2;
        item.label = tm;
        item.hoverRing = ring;
        return item;
    }

    private static GameObject CreateRod(Vector3 pos)
    {
        GameObject rod = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        rod.name = RodName;
        Object.DestroyImmediate(rod.GetComponent<Collider>());
        rod.transform.localScale = new Vector3(0.007f, 0.085f, 0.007f);
        rod.transform.rotation = Quaternion.Euler(14f, 25f, 0f);
        PlaceOn(rod, pos.y, pos.x, pos.z);

        BoxCollider bc = rod.AddComponent<BoxCollider>();
        Vector3 ls = rod.transform.lossyScale;
        bc.size = new Vector3(0.06f / ls.x, 0.19f / ls.y, 0.06f / ls.z);
        return rod;
    }

    private static GameObject CreateLamp(Vector3 pos)
    {
        GameObject lamp = InstantiateModel(LampModel, 0.12f);
        if (lamp == null)
        {
            lamp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            lamp.transform.localScale = new Vector3(0.045f, 0.050f, 0.045f);
        }
        lamp.name = LampName;
        PlaceOn(lamp, pos.y, pos.x, pos.z);

        if (lamp.GetComponent<Collider>() == null)
            AddFittedBoxCollider(lamp, 0.03f, 0.03f, 0.03f);
        return lamp;
    }

    // A real particle fire in the gap between the lamp and the flask
    // bottom: two small flame particle systems plus a soft flickering
    // light. No glowing spheres anymore.
    private static GameObject CreateFlame(Vector3 pos)
    {
        GameObject flame = new GameObject("Flame");
        flame.transform.position = pos;

        Material fireMat = GetParticleMaterial("LabFlameFireAdditive.mat");
        Material coreMat = GetParticleMaterial("LabFlameCoreAdditive.mat");

        ParticleSystem fire = BuildFlamePS(flame.transform, "Fire", fireMat,
            0.020f, 0.30f, 0.10f, 80f);
        ParticleSystem core = BuildFlamePS(flame.transform, "Core", coreMat,
            0.011f, 0.22f, 0.07f, 55f);

        Light light = flame.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.62f, 0.28f);
        light.range = 0.9f;
        light.intensity = 0.7f;

        LabFlame lf = flame.AddComponent<LabFlame>();
        lf.fire = fire;
        lf.core = core;
        lf.flameLight = light;

        flame.SetActive(false);
        return flame;
    }

    // One flame particle system: a tiny cone shooting soft round particles
    // upward that grow and fade out, like a wick flame.
    private static ParticleSystem BuildFlamePS(Transform parent, string name, Material mat,
        float startSize, float startLife, float startSpeed, float rate)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = startLife;
        main.startSpeed = startSpeed;
        main.startSize = startSize;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.05f;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.maxParticles = 400;

        var em = ps.emission;
        em.rateOverTime = rate;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.radius = 0.004f;
        shape.angle = 7f;
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.25f),
            new Keyframe(0.25f, 1f),
            new Keyframe(1f, 0f)));

        var colorOverLifetime = ps.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(1f, 0.92f, 0.62f), 0f),
                new GradientColorKey(new Color(1f, 0.55f, 0.18f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(1f, 0.18f),
                new GradientAlphaKey(0.85f, 0.55f),
                new GradientAlphaKey(0f, 1f)
            });
        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(grad);

        ParticleSystemRenderer ren = go.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.Billboard;
        ren.sharedMaterial = mat;
        ren.sortingFudge = -10f;

        return ps;
    }

    // Additive particle material with a soft round texture. The texture is
    // generated once and saved next to the material.
    private static Material GetParticleMaterial(string assetName)
    {
        string folder = "Assets/Materials";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "Materials");
        string matPath = folder + "/" + assetName;
        string texPath = folder + "/LabSoftParticle.png";

        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        if (tex == null)
        {
            const int size = 64;
            Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size - 0.5f;
                    float dy = (y + 0.5f) / size - 0.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - 2f * a);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            t.Apply();
            File.WriteAllBytes(texPath, t.EncodeToPNG());
            AssetDatabase.ImportAsset(texPath);
            Object.DestroyImmediate(t);
            tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        }

        Material m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (m == null)
        {
            m = new Material(FindParticleShader());
            AssetDatabase.CreateAsset(m, matPath);
        }

        // Additive blending: bright where particles are, never a solid blob.
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
        m.SetInt("_ZWrite", 0);
        m.DisableKeyword("_ALPHATEST_ON");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        if (m.shader != null && m.shader.name.Contains("Universal"))
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        if (tex != null)
        {
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        }
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Shader FindParticleShader()
    {
        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (s == null) s = Shader.Find("Legacy Shaders/Particles/Additive");
        if (s == null) s = Shader.Find("Mobile/Particles/Additive");
        if (s == null) s = Shader.Find("Sprites/Default");
        if (s == null) s = Shader.Find("Standard");
        return s;
    }

    // ------------------------------------------------------------------ substance picking

    // Collects reactants from all ReactionData assets: up to (max - 2) from
    // normal reactions plus up to 2 extra from heat reactions, so the lamp
    // has a purpose. Electricity-only reactions are skipped.
    private static List<SubstanceData> PickSubstances(int maxItems)
    {
        Dictionary<SubstanceData, int> cool = new Dictionary<SubstanceData, int>();
        Dictionary<SubstanceData, int> hot = new Dictionary<SubstanceData, int>();

        foreach (string guid in AssetDatabase.FindAssets("t:ReactionData"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            ReactionData r = AssetDatabase.LoadAssetAtPath<ReactionData>(path);
            if (r == null || r.reactants == null) continue;

            bool electric = (r.conditions & ReactionCondition.Electricity) != 0;
            bool heat = (r.conditions & ReactionCondition.Heat) != 0;
            if (electric) continue;

            Dictionary<SubstanceData, int> target = heat ? hot : cool;
            foreach (var a in r.reactants)
            {
                if (a == null || a.substance == null) continue;
                if (!target.ContainsKey(a.substance)) target[a.substance] = 0;
                target[a.substance] = target[a.substance] + 1;
            }
        }

        List<SubstanceData> result = new List<SubstanceData>();
        AddTop(result, cool, Mathf.Max(1, maxItems - 2));
        AddTop(result, hot, maxItems);
        if (result.Count == 0)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:ElementData"))
            {
                if (result.Count >= 6) break;
                ElementData e = AssetDatabase.LoadAssetAtPath<ElementData>(AssetDatabase.GUIDToAssetPath(guid));
                if (e != null) result.Add(e);
            }
        }
        return result;
    }

    private static void AddTop(List<SubstanceData> result, Dictionary<SubstanceData, int> source, int limit)
    {
        List<SubstanceData> keys = new List<SubstanceData>(source.Keys);
        keys.Sort((x, y) => source[y].CompareTo(source[x]));
        foreach (SubstanceData k in keys)
        {
            if (result.Count >= limit) break;
            if (result.Contains(k)) continue;
            result.Add(k);
        }
    }

    // ------------------------------------------------------------------ generic helpers

    private static Beaker FindBeaker()
    {
#if UNITY_2023_1_OR_NEWER
        return Object.FindFirstObjectByType<Beaker>();
#else
        return Object.FindObjectOfType<Beaker>();
#endif
    }

    private static DragDropLabStation FindStation()
    {
#if UNITY_2023_1_OR_NEWER
        return Object.FindFirstObjectByType<DragDropLabStation>();
#else
        return Object.FindObjectOfType<DragDropLabStation>();
#endif
    }

    private static void CreateBench()
    {
        GameObject bench = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bench.name = "LabBench";
        bench.transform.position = new Vector3(0f, 0.2f, 0f);
        bench.transform.localScale = new Vector3(4.2f, 0.4f, 2.6f);
    }

    // Highest surface below (x, z). Returns NaN when nothing is hit.
    private static float FindSurfaceY(float x, float z, Transform ignore)
    {
        float originY = 1.0f + (ignore != null ? ignore.position.y : 0f);
        Vector3 origin = new Vector3(x, originY, z);
        float best = float.NegativeInfinity;
        foreach (RaycastHit h in Physics.RaycastAll(origin, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (ignore != null && h.transform != null && h.transform.IsChildOf(ignore)) continue;
            if (h.point.y > best) best = h.point.y;
        }
        return float.IsNegativeInfinity(best) ? float.NaN : best;
    }

    private static GameObject InstantiateModel(string modelName, float targetHeight)
    {
        GameObject asset = FindModelAsset(modelName);
        if (asset == null) return null;
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        if (go == null) go = (GameObject)Object.Instantiate(asset);
        NormalizeHeight(go, targetHeight);
        return go;
    }

    private static GameObject FindModelAsset(string name)
    {
        string lower = name.ToLowerInvariant();
        foreach (string guid in AssetDatabase.FindAssets(name))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase) &&
                !path.EndsWith(".prefab", System.StringComparison.OrdinalIgnoreCase)) continue;
            if (!Path.GetFileNameWithoutExtension(path).ToLowerInvariant().StartsWith(lower)) continue;
            GameObject g = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (g != null) return g;
        }
        return null;
    }

    private static void NormalizeHeight(GameObject go, float targetHeight)
    {
        Bounds b = GetBounds(go);
        if (b.size.y <= 0.0001f) return;
        float s = targetHeight / b.size.y;
        go.transform.localScale = Vector3.Scale(go.transform.localScale, new Vector3(s, s, s));
    }

    // Moves the object so its bounds bottom sits on surfaceY.
    private static void PlaceOn(GameObject go, float surfaceY, float x, float z)
    {
        Bounds b = GetBounds(go);
        Vector3 p = go.transform.position;
        p.x = x;
        p.z = z;
        if (b.size.y > 0.0001f) p.y = p.y + (surfaceY - b.min.y);
        else p.y = surfaceY;
        go.transform.position = p;
    }

    private static void AddFittedBoxCollider(GameObject go, float padX, float padY, float padZ)
    {
        Bounds b = GetBounds(go);
        BoxCollider bc = go.AddComponent<BoxCollider>();
        Vector3 ls = go.transform.lossyScale;
        if (ls.x != 0f && ls.y != 0f && ls.z != 0f)
            bc.size = new Vector3((b.size.x + padX) / ls.x, (b.size.y + padY) / ls.y, (b.size.z + padZ) / ls.z);
        bc.center = go.transform.InverseTransformPoint(b.center);
    }

    private static Bounds GetBounds(GameObject go)
    {
        Bounds b = new Bounds();
        bool any = false;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null || IsHelperRenderer(r)) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    private static bool IsHelperRenderer(Renderer r)
    {
        if (r.GetComponent<TextMesh>() != null) return true;
        if (r.GetComponent<FlaskLiquid>() != null) return true;
        if (r.GetComponent<ParticleSystem>() != null) return true;
        return r.name == "ColorBand" || r.name == "HoverRing" ||
               r.name == "FlameCore" || r.name == "FlameOuter" ||
               r.name == "BeakerVisualDummy";
    }

    private static Font GetFont()
    {
        Font f = null;
        try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
        if (f == null)
        {
            try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
        }
        return f;
    }

    private static Material GetSharedMaterial(string assetName, Color mainColor, Color emissionColor)
    {
        string folder = "Assets/Materials";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "Materials");
        string path = folder + "/" + assetName;

        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(FindShader());
            AssetDatabase.CreateAsset(m, path);
        }
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", mainColor);
        if (m.HasProperty("_Color")) m.SetColor("_Color", mainColor);
        m.EnableKeyword("_EMISSION");
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emissionColor);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Shader FindShader()
    {
        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        if (s == null) s = Shader.Find("HDRP/Lit");
        if (s == null) s = Shader.Find("Standard");
        if (s == null) s = Shader.Find("Legacy Shaders/Diffuse");
        return s;
    }
}