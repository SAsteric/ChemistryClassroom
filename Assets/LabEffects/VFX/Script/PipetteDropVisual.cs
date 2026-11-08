using UnityEngine;

namespace ChemistryClassroom.LabEffects
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class PipetteDropVisual : MonoBehaviour
    {
        [SerializeField] private Renderer drop;
        [SerializeField] private Renderer ripples;
        [Tooltip("Distance from the tip to the water, in local units.")]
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

        private void Update()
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
            block ??= new MaterialPropertyBlock();
            block.SetVector(Motion, new Vector4(t, dropHeight, dropRadius, rippleRadius));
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
