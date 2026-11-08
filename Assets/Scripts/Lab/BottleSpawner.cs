// Assets/Scripts/Lab/BottleSpawner.cs   (NEW)
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Fills the items table at Play time: one small labeled bottle for every
/// substance that appears in the ReactionDatabase (loads by NAME, so it
/// survives asset moves). Put this on an EMPTY object positioned at the
/// CENTER of the table top - it does the rest, no fields to fill.
/// Add more reactions to your database and the table grows automatically.
/// </summary>
public class BottleSpawner : MonoBehaviour
{
    [Header("Layout")]
    [SerializeField] private float spacing = 0.34f;
    [SerializeField] private int maxRows = 3;
    [Tooltip("Height of each bottle body")]
    [SerializeField] private float bottleHeight = 0.22f;

    private void Start()
    {
        var set = new HashSet<SubstanceData>();
        ReactionDatabase db = ReactionDatabase.Load();
        if (db != null && db.reactions != null)
        {
            foreach (ReactionData r in db.reactions)
            {
                if (r == null) continue;
                AddAll(r.reactants, set);
                AddAll(r.products, set);
            }
        }

        if (set.Count == 0)
        {
            Debug.LogWarning("[BottleSpawner] ReactionDatabase is empty or missing. "
                + "Run your data generators first (elements + compounds + reactions).");
            return;
        }

        // elements first (by atomic number), then compounds (by name)
        var list = new List<SubstanceData>(set);
        list.Sort((a, b) =>
        {
            int ka = a is ElementData ? 0 : 1;
            int kb = b is ElementData ? 0 : 1;
            if (ka != kb) return ka - kb;
            if (ka == 0) return ((ElementData)a).atomicNumber
                              .CompareTo(((ElementData)b).atomicNumber);
            return string.CompareOrdinal(a.DisplayName, b.DisplayName);
        });

        int perRow = Mathf.CeilToInt(list.Count / (float)maxRows);
        int rowsUsed = Mathf.CeilToInt(list.Count / (float)perRow);

        for (int i = 0; i < list.Count; i++)
        {
            int row = i / perRow;
            int col = i % perRow;
            Vector3 offset = new Vector3(
                (col - (perRow - 1) * 0.5f) * spacing, 0f,
                (row - (rowsUsed - 1) * 0.5f) * spacing);
            SpawnBottle(list[i], transform.position + offset);
        }
        Debug.Log("[BottleSpawner] Spawned " + list.Count + " bottles on " + name);
    }

    private void SpawnBottle(SubstanceData s, Vector3 pos)
    {
        var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        body.name = "Bottle " + s.Formula;
        body.transform.position = pos + Vector3.up * (bottleHeight * 0.5f + 0.01f);
        body.transform.localScale = new Vector3(0.09f, bottleHeight * 0.5f, 0.09f);

        Renderer r = body.GetComponent<Renderer>();
        var mat = new Material(r.sharedMaterial);
        mat.color = s.DisplayColor;
        r.sharedMaterial = mat;

        var bottle = body.AddComponent<LabBottle>();
        bottle.Init(s);

        MakeLabel(body.transform, s.Formula);
    }

    private static void MakeLabel(Transform parent, string text)
    {
        Font f = BuiltinFont();
        if (f == null) return;                      // no builtin font found: skip labels

        var go = new GameObject("Label");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, 0.24f, 0f);

        var tm = go.AddComponent<TextMesh>();
        tm.text = text;
        tm.font = f;
        tm.fontSize = 50;
        tm.characterSize = 0.012f;                  // ~6 cm tall characters
        tm.anchor = TextAnchor.LowerCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = Color.black;

        var mr = go.GetComponent<MeshRenderer>();
        if (mr == null) mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = f.material;
    }

    /// <summary>Unity 2022+ uses LegacyRuntime.ttf, older versions Arial.ttf.</summary>
    private static Font BuiltinFont()
    {
        Font f = null;
        try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
        if (f == null)
            try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
        return f;
    }

    private static void AddAll(List<SubstanceData.Amount> amounts, HashSet<SubstanceData> set)
    {
        if (amounts == null) return;
        foreach (var a in amounts)
            if (a != null && a.substance != null) set.Add(a.substance);
    }
}