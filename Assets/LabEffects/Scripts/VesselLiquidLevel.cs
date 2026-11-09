using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(MeshFilter))]
public class VesselLiquidLevel : MonoBehaviour
{
    [Tooltip("Mesh of the filled liquid, with local Y pointing up.")]
    [SerializeField] Mesh fullLiquid;
    [Range(0, 100), SerializeField] float heightPercent = 100;
    Mesh result;
    float previous = -1;
    Mesh previousSource;
    public float HeightPercent {
        get => heightPercent;
        set { heightPercent = Mathf.Clamp(value, 0, 100); Refresh(); }
    }

    void Reset() { fullLiquid = GetComponent<MeshFilter>().sharedMesh; }
    void OnEnable() { previous = -1; Refresh(); }
    void Update() {
        if (previous != heightPercent || previousSource != fullLiquid) Refresh();
    }
    void OnDisable() {
        var filter = GetComponent<MeshFilter>();
        if (result && filter.sharedMesh == result) filter.sharedMesh = fullLiquid;
        if (result) {
            if (Application.isPlaying) Destroy(result); else DestroyImmediate(result);
        }
    }

    void Refresh() {
        previous = heightPercent;
        previousSource = fullLiquid;
        var filter = GetComponent<MeshFilter>();
        if (!fullLiquid || heightPercent >= 100) { filter.sharedMesh = fullLiquid; return; }
        if (!fullLiquid.isReadable) {
            Debug.LogWarning("Enable Read/Write on the full liquid mesh.", this);
            filter.sharedMesh = fullLiquid;
            return;
        }
        if (!result) result = new Mesh { name = "Liquid surface", hideFlags = HideFlags.HideAndDontSave,
            indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        result.Clear();
        filter.sharedMesh = result;
        if (heightPercent <= 0) return;

        var bounds = fullLiquid.bounds;
        float h = Mathf.Lerp(bounds.min.y, bounds.max.y, heightPercent / 100f);
        var points = fullLiquid.vertices;
        var sourceNormals = fullLiquid.normals;
        var triangles = fullLiquid.triangles;
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var indices = new List<int>();
        var rim = new List<Vector3>();
        var polygon = new List<Vector3>(4);
        var shading = new List<Vector3>(4);
        for (int i = 0; i < triangles.Length; i += 3) {
            polygon.Clear(); shading.Clear();
            int crossings = rim.Count;
            var faceNormal = Vector3.Cross(points[triangles[i+1]]-points[triangles[i]],points[triangles[i+2]]-points[triangles[i]]).normalized;
            for (int edge = 0; edge < 3; edge++) {
                int a = triangles[i + edge], b = triangles[i + (edge + 1) % 3];
                var p = points[a]; var q = points[b];
                var n = sourceNormals.Length == points.Length ? sourceNormals[a] : faceNormal;
                if (p.y <= h) { polygon.Add(p); shading.Add(n); }
                if ((p.y <= h) == (q.y <= h)) continue;
                float t = (h-p.y)/(q.y-p.y);
                var hit = Vector3.Lerp(p,q,t);
                hit.y = h;
                polygon.Add(hit);
                shading.Add(sourceNormals.Length == points.Length ? Vector3.Lerp(n,sourceNormals[b],t).normalized : faceNormal);
                rim.Add(hit);
            }
            if (rim.Count-crossings == 2 && rim[crossings]==rim[crossings+1]) rim.RemoveRange(crossings,2);
            int start = vertices.Count;
            vertices.AddRange(polygon); normals.AddRange(shading);
            for (int n=2;n<polygon.Count;n++) { indices.Add(start); indices.Add(start+n-1); indices.Add(start+n); }
        }
        // A convex cross-section can be closed by a fan from its centre.
        if (rim.Count > 0) {
            var centre = Vector3.zero;
            foreach(var p in rim) centre += p;
            centre /= rim.Count;
            for(int i=0;i+1<rim.Count;i+=2) {
                var a=rim[i]; var b=rim[i+1];
                int start=vertices.Count;
                vertices.Add(centre); vertices.Add(a); vertices.Add(b);
                normals.Add(Vector3.up); normals.Add(Vector3.up); normals.Add(Vector3.up);
                bool up=Vector3.Cross(a-centre,b-centre).y>0;
                indices.Add(start);indices.Add(start+(up?1:2));indices.Add(start+(up?2:1));
            }
        }
        result.SetVertices(vertices); result.SetNormals(normals);
        result.SetTriangles(indices,0); result.RecalculateBounds();
    }
}
