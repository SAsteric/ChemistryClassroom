using UnityEngine;

namespace ChemistryClassroom.LabEffects
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshRenderer))]
    public sealed class PrecipitateVisual : MonoBehaviour
    {
        [SerializeField] private Color precipitateColor = new Color(0.96f, 0.93f, 0.78f);
        [SerializeField, Range(0f, 1f)] private float sedimentAmount = 0.75f;
        [Tooltip("1 plays the full clear-to-settled sequence in eight seconds.")]
        [SerializeField, Min(0.01f)] private float settlingSpeed = 1f;

        [Tooltip("Preview in the Scene view. 0 = clear, 0.35 = forming, 1 = settled.")]
        [SerializeField, Range(0f, 1f)] private float previewProgress = 0.35f;

        private static readonly int Tint = Shader.PropertyToID("_Tint");
        private static readonly int Amount = Shader.PropertyToID("_Amount");
        private static readonly int Phase = Shader.PropertyToID("_Phase");
        private MaterialPropertyBlock properties;
        private MeshRenderer volume;
        private float progress;
        private bool settingsChanged;

        private void OnEnable()
        {
            volume = GetComponent<MeshRenderer>();
            properties ??= new MaterialPropertyBlock();
            Replay();
        }

        public void Replay()
        {
            progress = 0f;
            if (volume != null) Apply();
        }

        private void Update()
        {
            if (!Application.IsPlaying(gameObject))
            {
                Apply();
                return;
            }
            if (progress >= 1f && !settingsChanged) return;
            progress = Mathf.Min(1f, progress + Time.deltaTime * Mathf.Max(0.01f, settlingSpeed) / 8f);
            Apply();
        }

        private void OnValidate()
        {
            settingsChanged = true;
        }

        private void Apply()
        {
            volume.GetPropertyBlock(properties);
            properties.SetColor(Tint, precipitateColor);
            properties.SetFloat(Amount, sedimentAmount);
            properties.SetFloat(Phase, Application.IsPlaying(gameObject) ? progress : previewProgress);
            volume.SetPropertyBlock(properties);
            settingsChanged = false;
        }
    }
}
