using UnityEngine;

namespace SixArena.Multiplayer
{
    /// <summary>
    /// Renders a visible 3D shrinking blue boundary cylinder synced to ZoneManager.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SafeZoneVisualizer : MonoBehaviour
    {
        [SerializeField] private float wallHeight = 140f;
        [SerializeField] private Color zoneColor = new Color(0.15f, 0.55f, 1f, 0.22f);

        private Transform ringTransform;

        private void Awake()
        {
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "SafeZoneBoundaryWall";
            ring.transform.SetParent(transform, false);
            Collider col = ring.GetComponent<Collider>();
            if (col != null)
                Destroy(col);

            Renderer rend = ring.GetComponent<Renderer>();
            if (rend != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    Material mat = new Material(shader);
                    mat.color = zoneColor;
                    rend.sharedMaterial = mat;
                }
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
            }

            ringTransform = ring.transform;
            ring.SetActive(false);
        }

        private void LateUpdate()
        {
            if (ringTransform == null || ZoneManager.Instance == null)
                return;

            if (!ringTransform.gameObject.activeSelf)
                ringTransform.gameObject.SetActive(true);

            Vector3 c = ZoneManager.Instance.NetCurrentCenter.Value;
            float r = Mathf.Max(1f, ZoneManager.Instance.NetCurrentRadius.Value);
            ringTransform.position = new Vector3(c.x, wallHeight * 0.5f, c.z);
            ringTransform.localScale = new Vector3(r * 2f, wallHeight * 0.5f, r * 2f);
        }
    }
}
