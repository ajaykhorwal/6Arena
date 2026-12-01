using UnityEngine;

namespace SixArena.Combat
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(DamageableTarget))]
    public sealed class DamageableTargetMarker : MonoBehaviour
    {
        [SerializeField] private Renderer targetRenderer;
        [SerializeField] private Color aliveColor = new Color(0.75f, 0.18f, 0.12f);
        [SerializeField] private Color deadColor = new Color(0.18f, 0.18f, 0.18f);

        private DamageableTarget target;

        private void Awake()
        {
            target = GetComponent<DamageableTarget>();
            if (targetRenderer == null)
                targetRenderer = GetComponentInChildren<Renderer>();
            target.Died += OnDied;
            ApplyAliveColor();
        }

        private void OnDestroy()
        {
            if (target != null)
                target.Died -= OnDied;
        }

        private void ApplyAliveColor()
        {
            if (targetRenderer == null)
                return;
            foreach (Material material in targetRenderer.materials)
            {
                if (material.HasProperty("_BaseColor"))
                    material.SetColor("_BaseColor", aliveColor);
            }
        }

        private void OnDied()
        {
            if (targetRenderer == null)
                return;
            foreach (Material material in targetRenderer.materials)
            {
                if (material.HasProperty("_BaseColor"))
                    material.SetColor("_BaseColor", deadColor);
            }
        }
    }
}
