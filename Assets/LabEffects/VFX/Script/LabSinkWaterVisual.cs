using UnityEngine;

// Visuals only. The sink keeps its existing collider and interaction setup.
internal sealed class LabSinkWaterVisual
{
    private const float MaxDepth = .038f;
    private readonly Transform outlet, stream, splash, surface;
    private readonly MeshFilter basin;
    private readonly Material waterMaterial;
    private readonly MaterialPropertyBlock properties = new();
    private readonly MeshRenderer surfaceRenderer;
    private readonly Vector3 impact;
    private readonly Vector3 streamScale;
    private readonly MeshCollider basinCollider;
    private readonly Mesh surfaceMesh;
    private readonly Vector3[] surfaceVertices = new Vector3[4];
    private float depth;

    private LabSinkWaterVisual(Transform outlet, Transform stream, Transform splash, MeshFilter basin,
        RaycastHit hit, Shader shader)
    {
        this.outlet = outlet;
        this.stream = stream;
        this.splash = splash;
        this.basin = basin;
        impact = basin.transform.InverseTransformPoint(hit.point);
        streamScale = stream.localScale;
        basinCollider = basin.GetComponent<MeshCollider>();
        waterMaterial = new Material(shader);
        var streamRenderer = stream.GetComponent<MeshRenderer>();
        streamRenderer.sharedMaterial = waterMaterial;
        properties.SetFloat("_Stream", 1);
        streamRenderer.SetPropertyBlock(properties);

        var obj = new GameObject("Basin_Water_Surface", typeof(MeshFilter), typeof(MeshRenderer));
        surface = obj.transform;
        surface.SetParent(basin.transform, false);
        surfaceMesh = new Mesh { name = "Basin water surface" };
        surfaceMesh.MarkDynamic();
        surfaceMesh.vertices = surfaceVertices;
        surfaceMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        obj.GetComponent<MeshFilter>().sharedMesh = surfaceMesh;
        surfaceRenderer = obj.GetComponent<MeshRenderer>();
        surfaceRenderer.sharedMaterial = waterMaterial;
        surfaceRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        obj.SetActive(false);

        var drain = basin.sharedMesh.bounds.center;
        var collider = basin.GetComponent<MeshCollider>();
        var drainRay = new Ray(basin.transform.TransformPoint(new Vector3(drain.x, basin.sharedMesh.bounds.max.y + .02f, drain.z)), Vector3.down);
        if (collider.Raycast(drainRay, out var floor, .5f))
            MakeDrain(basin.transform.InverseTransformPoint(floor.point), basin.GetComponent<MeshRenderer>().sharedMaterial);
    }

    public static LabSinkWaterVisual Create(Transform outlet)
    {
        var stream = outlet.Find("Continuous_Stream");
        var splash = outlet.Find("Splash");
        var basin = outlet.parent.parent.parent.Find("pCube200");
        var shader = Resources.Load<Shader>("LabTapWaterSurface");
        if (!stream || !splash || !basin || !shader ||
            !basin.TryGetComponent(out MeshFilter mesh) || !mesh.sharedMesh ||
            !basin.TryGetComponent(out MeshCollider collider) ||
            !collider.Raycast(new Ray(outlet.position, Vector3.down), out var hit, 1f))
            return null;
        return new LabSinkWaterVisual(outlet, stream, splash, mesh, hit, shader);
    }

    public void Tick(bool open, float dt)
    {
        float next = Mathf.MoveTowards(depth, open ? MaxDepth : 0f, dt * (open ? .024f : .014f));
        if (next != depth)
        {
            depth = next;
            UpdateSurface();
        }
        if (!open) return;
        var endpoint = basin.transform.TransformPoint(impact) + Vector3.up * depth;
        float distance = outlet.position.y - endpoint.y;
        stream.localPosition = new Vector3(0, -distance * .5f, 0);
        float width = .72f + .06f * Mathf.Sin(Time.time * 14f);
        stream.localScale = new Vector3(streamScale.x * width, distance * .5f, streamScale.z * width);
        splash.position = endpoint + Vector3.up * .003f;
    }

    private void UpdateSurface()
    {
        surface.gameObject.SetActive(depth > .001f);
        if (depth <= .001f) return;
        float y = impact.y + depth;
        var bounds = basin.sharedMesh.bounds;
        var center = bounds.center;
        float Edge(int axis, float outside)
        {
            float inside = center[axis];
            for (int i = 0; i < 10; i++)
            {
                var sample = center;
                sample[axis] = (inside + outside) * .5f;
                sample.y = bounds.max.y + .02f;
                var ray = new Ray(basin.transform.TransformPoint(sample), Vector3.down);
                if (basinCollider.Raycast(ray, out var hit, .55f) &&
                    basin.transform.InverseTransformPoint(hit.point).y <= y)
                    inside = sample[axis];
                else
                    outside = sample[axis];
            }
            return inside;
        }
        var min = new Vector2(Edge(0, bounds.min.x), Edge(2, bounds.min.z)) + Vector2.one * .003f;
        var max = new Vector2(Edge(0, bounds.max.x), Edge(2, bounds.max.z)) - Vector2.one * .003f;
        surfaceVertices[0] = new Vector3(min.x, y, min.y);
        surfaceVertices[1] = new Vector3(min.x, y, max.y);
        surfaceVertices[2] = new Vector3(max.x, y, max.y);
        surfaceVertices[3] = new Vector3(max.x, y, min.y);
        surfaceMesh.vertices = surfaceVertices;
        surfaceMesh.RecalculateNormals();
        surfaceMesh.RecalculateBounds();
        properties.Clear();
        properties.SetVector("_Impact", basin.transform.TransformPoint(impact));
        properties.SetFloat("_Coverage", Mathf.Clamp01(depth / .014f));
        surfaceRenderer.SetPropertyBlock(properties);
    }

    private void MakeDrain(Vector3 center, Material steel)
    {
        var drain = new GameObject("Drain_Grate").transform;
        drain.SetParent(basin.transform, false);
        drain.localPosition = center;
        var dark = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        drainMaterial = dark;
        dark.color = new Color(.045f, .057f, .065f);
        AddDrainPiece(drain, "Metal_Rim", PrimitiveType.Cylinder, new Vector3(0,.002f,0), new Vector3(.09f,.002f,.09f), steel);
        AddDrainPiece(drain, "Drain_Recess", PrimitiveType.Cylinder, new Vector3(0,.004f,0), new Vector3(.069f,.001f,.069f), dark);
        for (int i = -2; i <= 2; i++)
            AddDrainPiece(drain, "Grate_Bar", PrimitiveType.Cube, new Vector3(0,.006f,i*.011f),
                new Vector3(.059f-Mathf.Abs(i)*.008f,.003f,.004f), steel);
    }

    private Material drainMaterial;
    private static void AddDrainPiece(Transform parent, string name, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
    {
        var obj = GameObject.CreatePrimitive(type);
        obj.name = name;
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = position;
        obj.transform.localScale = scale;
        obj.GetComponent<MeshRenderer>().sharedMaterial = material;
        var collider = obj.GetComponent<Collider>();
        collider.enabled = false;
        Object.Destroy(collider);
    }

    public void Dispose()
    {
        Object.Destroy(surfaceMesh);
        Object.Destroy(waterMaterial);
        if (drainMaterial) Object.Destroy(drainMaterial);
    }
}

