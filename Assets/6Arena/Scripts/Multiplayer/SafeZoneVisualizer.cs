using UnityEngine;

namespace SixArena.Multiplayer
{
    [DisallowMultipleComponent]
    public sealed class SafeZoneVisualizer : MonoBehaviour
    {
        private const int SegmentCount = 128;
        private const float LineWidth = 0.8f;
        private static readonly Color ZoneColor = new Color(0.15f, 0.65f, 1f, 0.9f);

        private LineRenderer boundary;
        private Material boundaryMaterial;

        private void Awake()
        {
            GameObject ring = new GameObject("SafeZoneBoundary");
            ring.transform.SetParent(transform, false);
            boundary = ring.AddComponent<LineRenderer>();
            boundary.useWorldSpace = true;
            boundary.loop = true;
            boundary.positionCount = SegmentCount;
            boundary.startWidth = LineWidth;
            boundary.endWidth = LineWidth;
            boundary.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            boundary.receiveShadows = false;
            boundary.textureMode = LineTextureMode.Stretch;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (shader == null)
            {
                Debug.LogError("[6Arena] Safe zone boundary could not find a supported unlit shader.", this);
                boundary.enabled = false;
                return;
            }

            boundaryMaterial = new Material(shader) { color = ZoneColor, name = "SafeZoneBoundaryMaterial" };
            boundary.sharedMaterial = boundaryMaterial;
            boundary.enabled = false;
        }

        private void LateUpdate()
        {
            if (boundary == null || boundaryMaterial == null)
                return;

            ZoneManager manager = ZoneManager.Instance;
            if (manager == null)
            {
                boundary.enabled = false;
                return;
            }

            boundary.enabled = true;
            Vector3 center = manager.NetCurrentCenter.Value;
            float radius = Mathf.Max(0.1f, manager.NetCurrentRadius.Value);
            Terrain[] terrains = Terrain.activeTerrains;

            for (int i = 0; i < SegmentCount; i++)
            {
                float angle = i * (Mathf.PI * 2f / SegmentCount);
                float x = center.x + Mathf.Cos(angle) * radius;
                float z = center.z + Mathf.Sin(angle) * radius;
                float y = GetGroundHeight(x, z, center.y, terrains);
                boundary.SetPosition(i, new Vector3(x, y + 0.35f, z));
            }
        }

        private static float GetGroundHeight(float x, float z, float fallbackHeight, Terrain[] terrains)
        {
            foreach (Terrain terrain in terrains)
            {
                if (terrain == null || terrain.terrainData == null)
                    continue;

                Vector3 position = terrain.transform.position;
                Vector3 size = terrain.terrainData.size;
                Vector3 scale = terrain.transform.lossyScale;
                float maxX = position.x + size.x * scale.x;
                float maxZ = position.z + size.z * scale.z;
                if (x < position.x || x > maxX || z < position.z || z > maxZ)
                    continue;

                return terrain.SampleHeight(new Vector3(x, position.y, z)) + position.y;
            }

            return fallbackHeight;
        }

        private void OnDestroy()
        {
            if (boundaryMaterial != null)
                Destroy(boundaryMaterial);
        }
    }
}
