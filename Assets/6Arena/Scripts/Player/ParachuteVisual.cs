using System.Collections.Generic;
using UnityEngine;

namespace SixArena.Player
{
    /// <summary>Creates a small network-replicated canopy visual without requiring a separate prefab asset.</summary>
    [DisallowMultipleComponent]
    public sealed class ParachuteVisual : MonoBehaviour
    {
        private const string ReadyMadeCanopyResource = "Parachute/Parachute_Canopy";
        private const int RadialSegments = 24;
        private const int RadialRings = 7;
        private readonly List<LineRenderer> suspensionLines = new List<LineRenderer>(12);
        private static Material readyMadeCanopyMaterial;
        private GameObject canopyRoot;
        private Material canopyMaterial;
        private Material lineMaterial;

        public void SetDeployed(bool deployed)
        {
            if (deployed)
                BuildCanopy();
            else if (canopyRoot != null)
                canopyRoot.SetActive(false);
        }

        private void BuildCanopy()
        {
            if (canopyRoot != null)
            {
                canopyRoot.SetActive(true);
                return;
            }

            canopyRoot = new GameObject("Parachute_Canopy");
            canopyRoot.transform.SetParent(transform, false);
            canopyRoot.transform.localPosition = new Vector3(0f, 4.1f, -0.12f);
            canopyRoot.transform.localRotation = Quaternion.Euler(-5f, 0f, 0f);

            GameObject readyMadeCanopy = Resources.Load<GameObject>(ReadyMadeCanopyResource);
            if (readyMadeCanopy != null)
            {
                canopyRoot.name = "Parachute_ReadyMadeCanopy";
                GameObject model = Instantiate(readyMadeCanopy, canopyRoot.transform, false);
                model.name = "Fabric_And_Suspension_Lines";
                model.transform.localPosition = new Vector3(0f, -0.2f, 0f);
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one * 2.8f;
                ApplyDoubleSidedCanopyMaterial(model);
                return;
            }

            GameObject canopy = new GameObject("Fabric");
            canopy.transform.SetParent(canopyRoot.transform, false);
            MeshFilter filter = canopy.AddComponent<MeshFilter>();
            MeshRenderer renderer = canopy.AddComponent<MeshRenderer>();
            filter.sharedMesh = CreateDomeMesh();
            canopyMaterial = CreateMaterial(Color.white);
            renderer.sharedMaterial = canopyMaterial;
            lineMaterial = CreateMaterial(new Color(0.12f, 0.16f, 0.20f, 1f));
            for (int i = 0; i < 12; i++)
            {
                GameObject rope = new GameObject($"Suspension_{i + 1}");
                rope.transform.SetParent(canopyRoot.transform, false);
                LineRenderer line = rope.AddComponent<LineRenderer>();
                line.useWorldSpace = false;
                line.positionCount = 2;
                line.startWidth = 0.014f;
                line.endWidth = 0.022f;
                line.sharedMaterial = lineMaterial;
                line.startColor = Color.white;
                line.endColor = Color.white;
                float a = i * Mathf.PI * 2f / 12f;
                line.SetPosition(0, new Vector3(Mathf.Cos(a) * 2.45f, -0.05f, Mathf.Sin(a) * 2.45f));
                line.SetPosition(1, new Vector3(Mathf.Cos(a) * 0.22f, -3.05f, Mathf.Sin(a) * 0.22f));
                suspensionLines.Add(line);
            }
        }

        private static void ApplyDoubleSidedCanopyMaterial(GameObject model)
        {
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return;

            Material source = renderers[0].sharedMaterial;
            if (source == null)
                return;

            if (readyMadeCanopyMaterial == null)
            {
                readyMadeCanopyMaterial = new Material(source);
                if (readyMadeCanopyMaterial.HasProperty("_Cull"))
                    readyMadeCanopyMaterial.SetFloat("_Cull", 0f);
            }

            foreach (Renderer canopyRenderer in renderers)
                canopyRenderer.sharedMaterial = readyMadeCanopyMaterial;
        }

        private static Mesh CreateDomeMesh()
        {
            Mesh mesh = new Mesh { name = "Runtime_ParachuteDome" };
            Vector3[] vertices = new Vector3[1 + RadialRings * RadialSegments];
            int[] triangles = new int[RadialSegments * 3 + (RadialRings - 1) * RadialSegments * 6];
            var colors = new Color[vertices.Length];
            vertices[0] = new Vector3(0f, 1.75f, 0f);
            colors[0] = new Color(0.96f, 0.98f, 1f);
            int v = 1;
            for (int ring = 1; ring <= RadialRings; ring++)
            {
                float t = ring / (float)RadialRings;
                float radius = 2.5f * t;
                float height = 1.75f * (1f - t * t);
                for (int seg = 0; seg < RadialSegments; seg++)
                {
                    float angle = seg * Mathf.PI * 2f / RadialSegments;
                    vertices[v++] = new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
                    int panel = seg / 2;
                    colors[v - 1] = panel % 4 == 0
                        ? new Color(0.94f, 0.20f, 0.16f)
                        : panel % 4 == 1
                            ? new Color(0.96f, 0.78f, 0.16f)
                            : panel % 4 == 2
                                ? new Color(0.10f, 0.48f, 0.78f)
                                : new Color(0.92f, 0.94f, 0.92f);
                }
            }

            int ti = 0;
            for (int seg = 0; seg < RadialSegments; seg++)
            {
                int current = 1 + seg;
                int next = 1 + (seg + 1) % RadialSegments;
                triangles[ti++] = 0;
                triangles[ti++] = current;
                triangles[ti++] = next;
            }
            for (int ring = 0; ring < RadialRings - 1; ring++)
            {
                int inner = 1 + ring * RadialSegments;
                int outer = inner + RadialSegments;
                for (int seg = 0; seg < RadialSegments; seg++)
                {
                    int next = (seg + 1) % RadialSegments;
                    triangles[ti++] = inner + seg;
                    triangles[ti++] = outer + seg;
                    triangles[ti++] = inner + next;
                    triangles[ti++] = inner + next;
                    triangles[ti++] = outer + seg;
                    triangles[ti++] = outer + next;
                }
            }
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.colors = colors;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Material CreateMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            Material material = new Material(shader) { color = color };
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Cull"))
                material.SetFloat("_Cull", 0f);
            return material;
        }

        private void OnDestroy()
        {
            if (canopyRoot != null)
                Destroy(canopyRoot);
            if (canopyMaterial != null)
                Destroy(canopyMaterial);
            if (lineMaterial != null)
                Destroy(lineMaterial);
        }
    }
}
