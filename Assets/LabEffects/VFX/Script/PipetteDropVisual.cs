using UnityEngine;

namespace ChemistryClassroom.LabEffects
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class PipetteDropVisual : MonoBehaviour
    {
        [SerializeField] private Renderer drop;
        [SerializeField] private Renderer ripples;
        [Tooltip("Liquid mesh beneath the upright pipette. Its top surface sets the impact height.")]
        [SerializeField] private MeshFilter targetLiquid;
        [Tooltip("Fallback distance when Target Liquid is unassigned, in local units.")]
        [SerializeField, Min(0.001f)] private float dropHeight = 0.06f;
        [SerializeField, Min(0.0001f)] private float dropRadius = 0.0038f;
        [SerializeField, Min(0.001f)] private float rippleRadius = 0.021f;
        [SerializeField, Min(0.05f)] private float duration = 1.15f;
        [SerializeField, Range(0f, 1f)] private float previewProgress = 0.48f;

        private static readonly int Shape = Shader.PropertyToID("_Shape");
        private static readonly int Motion = Shader.PropertyToID("_Motion");
        private MaterialPropertyBlock block;
        private float progress;
        private bool refresh;

        private void OnEnable() => Replay();
        private void OnValidate() => refresh = true;

        public void Replay()
        {
            progress = 0f;
            Draw();
        }

        private void LateUpdate()
        {
            if (Application.IsPlaying(gameObject))
            {
                if (progress >= 1f && !refresh) return;
                progress = Mathf.Min(1f, progress + Time.deltaTime / Mathf.Max(duration, 0.05f));
            }
            Draw();
        }

        private void Draw()
        {
            float t = Application.IsPlaying(gameObject) ? progress : previewProgress;
            float distance = dropHeight;
            if (targetLiquid)
            {
                Mesh mesh = targetLiquid.sharedMesh;
                if (mesh && mesh.vertexCount > 0)
                {
                    Bounds bounds = mesh.bounds;
                    Vector3 top = bounds.center;
                    top.y = bounds.max.y;
                    Vector3 surface = targetLiquid.transform.TransformPoint(top);
                    distance = -transform.InverseTransformPoint(surface).y;
                    if (distance <= 0f) t = 1f;
                }
                else t = 1f; // No liquid surface to hit.
            }
            block ??= new MaterialPropertyBlock();
            block.SetVector(Motion, new Vector4(t, distance, dropRadius, rippleRadius));
            if (drop)
            {
                block.SetFloat(Shape, 0f);
                drop.SetPropertyBlock(block);
            }
            if (ripples)
            {
                block.SetFloat(Shape, 1f);
                ripples.SetPropertyBlock(block);
            }
            refresh = false;
        }
    }
}
