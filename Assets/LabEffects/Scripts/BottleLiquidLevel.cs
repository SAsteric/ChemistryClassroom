using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways, RequireComponent(typeof(MeshFilter))]
public class BottleLiquidLevel : MonoBehaviour
{
    [SerializeField, Range(0, 1000), InspectorName("Liquid (ml)")]
    int millilitres = 500;
    [SerializeField, HideInInspector] Mesh original;
    Mesh preview;
    int lastAmount = -1;
    const int Segments = 32;

    // Radius and height in metres, following the inside of Bottle_1000ml.
    static readonly Vector2[] Wall = {
        new Vector2(.04234f,.00650f), new Vector2(.04709f,.01087f),
        new Vector2(.04764f,.01487f), new Vector2(.04764f,.14311f),
        new Vector2(.04519f,.15361f), new Vector2(.03584f,.16361f),
        new Vector2(.02134f,.17561f), new Vector2(.01924f,.17961f),
        new Vector2(.01859f,.18411f)
    };

    public int Millilitres {
        get => millilitres;
        set { millilitres = Mathf.Clamp(value, 0, 1000); Refresh(); }
    }

    void OnEnable() { lastAmount = -1; Refresh(); }
    void OnValidate() { lastAmount = -1; }
    void Update() { if (lastAmount != millilitres) Refresh(); }

    void Refresh()
    {
        var filter = GetComponent<MeshFilter>();
        if (!original && filter.sharedMesh != preview) original = filter.sharedMesh;
        if (!preview) preview = new Mesh { name = "Bottle liquid level", hideFlags = HideFlags.HideAndDontSave };
        preview.Clear();
        filter.sharedMesh = preview;
        lastAmount = millilitres;
        if (millilitres <= 0) return;

        // Match the printed scale, from 100 ml at 30.75 mm to 900 ml at 139.25 mm.
        float height = millilitres < 100
            ? Mathf.Lerp(Wall[0].y, .03075f, millilitres / 100f)
            : .03075f + (millilitres - 100) * (.1085f / 800f);
        var vertices = new List<Vector3>();
        var indices = new List<int>();
        void Ring(float radius, float y)
        {
            int start = vertices.Count;
            for (int i = 0; i < Segments; i++) {
                float angle = 2 * Mathf.PI * i / Segments;
                vertices.Add(new Vector3(radius * Mathf.Cos(angle), y, radius * Mathf.Sin(angle)));
                if (start == 0) continue;
                int a = start + i, b = start + (i + 1) % Segments;
                indices.AddRange(new[]{a-Segments,a,b,b,b-Segments,a-Segments});
            }
        }
        // The centre of the glass base is raised slightly.
        float bottomCentre = Mathf.Min(.00737f, height);
        Ring(.00584f, bottomCentre);
        Ring(Wall[0].x, Wall[0].y);
        for (int i = 1; i < Wall.Length; i++) {
            Vector2 lo = Wall[i-1], hi = Wall[i];
            float y = Mathf.Min(height, hi.y);
            Ring(Mathf.Lerp(lo.x,hi.x,Mathf.InverseLerp(lo.y,hi.y,y)),y);
            if (y >= height) break;
        }
        void Cap(int ring, float y, bool top)
        {
            int edge = vertices.Count;
            for(int i=0;i<Segments;i++) vertices.Add(vertices[ring+i]);
            int centre=vertices.Count;
            vertices.Add(new Vector3(0,y,0));
            for(int i=0;i<Segments;i++){
                int a=edge+i, b=edge+(i+1)%Segments;
                indices.AddRange(new[]{centre,top?b:a,top?a:b});
            }
        }
        int lastRing = vertices.Count-Segments;
        Cap(lastRing,height,true);
        Cap(0,bottomCentre,false);
        preview.SetVertices(vertices);
        preview.SetTriangles(indices,0);
        preview.RecalculateNormals();
        preview.RecalculateBounds();
    }
    void OnDisable()
    {
        var filter = GetComponent<MeshFilter>();
        if (filter && filter.sharedMesh == preview) filter.sharedMesh = original;
        if (preview) { if(Application.isPlaying) Destroy(preview); else DestroyImmediate(preview); }
    }
}
