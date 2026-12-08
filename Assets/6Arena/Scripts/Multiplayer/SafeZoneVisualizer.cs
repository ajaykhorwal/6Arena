using UnityEngine;
using UnityEngine.Rendering;

namespace SixArena.Multiplayer
{
    /// <summary>
    /// Renders a visible semi-transparent 3D shrinking electric blue boundary cylinder synced to ZoneManager.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SafeZoneVisualizer : MonoBehaviour
    {
        [SerializeField] private float wallHeight = 140f;
        [SerializeField] private Color zoneColor = new Color(0.12f, 0.56f, 1f, 0.20f);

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
                    if (mat.HasProperty("_BaseColor"))
                        mat.SetColor("_BaseColor", zoneColor);
                    if (mat.HasProperty("_Surface"))
                        mat.SetFloat("_Surface", 1f);
                    if (mat.HasProperty("_Blend"))
                        mat.SetFloat("_Blend", 0f);
                    if (mat.HasProperty("_SrcBlend"))
                        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    if (mat.HasProperty("_DstBlend"))
                        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    if (mat.HasProperty("_ZWrite"))
                        mat.SetInt("_ZWrite", 0);
                    if (mat.HasProperty("_Cull"))
                        mat.SetInt("_Cull", (int)CullMode.Off);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                    rend.sharedMaterial = mat;
                }
                rend.shadowCastingMode = ShadowCastingMode.Off;
                rend.receiveShadows = false;
            }

            ringTransform = ring.transform;
            ring.SetActive(false);
        }

        private void LateUpdate()
        {
            if (ringTransform == null)
                return;

            bool tdmActive = MatchManager.Instance != null && MatchManager.Instance.IsTeamDeathmatch;
            if (tdmActive || ZoneManager.Instance == null || !ZoneManager.Instance.IsZoneActive)
            {
                if (ringTransform.gameObject.activeSelf)
                    ringTransform.gameObject.SetActive(false);
                return;
            }

            float r = ZoneManager.Instance.CurrentRadius;
            if (r <= 0.05f)
            {
                if (ringTransform.gameObject.activeSelf)
                    ringTransform.gameObject.SetActive(false);
                return;
            }

            if (!ringTransform.gameObject.activeSelf)
                ringTransform.gameObject.SetActive(true);

            Vector3 c = ZoneManager.Instance.CurrentCenter;
            ringTransform.position = new Vector3(c.x, wallHeight * 0.5f, c.z);
            ringTransform.localScale = new Vector3(r * 2f, wallHeight * 0.5f, r * 2f);
        }
    }
}
