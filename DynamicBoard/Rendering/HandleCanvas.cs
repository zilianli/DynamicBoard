using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DynamicBoard.Rendering
{
    /// <summary>
    /// Flat shapes that always face the camera, in handle units (x right, y up, origin at the pivot).
    /// The game's overlay lines lie in a plane and vanish when seen edge-on, so the position
    /// handles are real meshes instead: one per colour, rebuilt each frame while adjusting.
    /// </summary>
    internal sealed class HandleCanvas : IDisposable
    {
        private sealed class Ink
        {
            public Material Material;
            public Mesh Mesh;
            public readonly List<Vector3> Points = new List<Vector3>(256);
            public readonly List<int> Indices = new List<int>(768);
        }

        private readonly Dictionary<int, Ink> m_Inks = new Dictionary<int, Ink>();
        private readonly Func<Color32, Material> m_CreateMaterial;

        public HandleCanvas(Func<Color32, Material> createMaterial) => m_CreateMaterial = createMaterial;

        private Ink Of(Color32 color)
        {
            int key = color.r << 16 | color.g << 8 | color.b;
            if (!m_Inks.TryGetValue(key, out Ink ink))
                m_Inks[key] = ink = new Ink { Material = m_CreateMaterial(color), Mesh = new Mesh { name = "DynamicBoard_Handle" } };
            return ink;
        }

        // A higher layer is nearer the camera. Both windings, so no face is ever culled.
        public void Triangle(Vector2 a, Vector2 b, Vector2 c, Color32 color, int layer)
        {
            Ink ink = Of(color);
            int n = ink.Points.Count;
            float z = -layer * .6f;
            ink.Points.Add(new Vector3(a.x, a.y, z));
            ink.Points.Add(new Vector3(b.x, b.y, z));
            ink.Points.Add(new Vector3(c.x, c.y, z));
            ink.Indices.Add(n); ink.Indices.Add(n + 1); ink.Indices.Add(n + 2);
            ink.Indices.Add(n); ink.Indices.Add(n + 2); ink.Indices.Add(n + 1);
        }

        public void Line(Vector2 a, Vector2 b, float width, Color32 color, int layer)
        {
            Vector2 along = b - a;
            if (along.sqrMagnitude < 1e-6f) return;
            Vector2 side = new Vector2(-along.y, along.x).normalized * (width * .5f);
            Triangle(a + side, b + side, b - side, color, layer);
            Triangle(a + side, b - side, a - side, color, layer);
        }

        public void Dot(Vector2 centre, float radius, Color32 color, int layer)
        {
            const int sides = 14;
            Vector2 last = centre + new Vector2(radius, 0f);
            for (int i = 1; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                Vector2 next = centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                Triangle(centre, last, next, color, layer);
                last = next;
            }
        }

        public void Submit(Camera camera, Vector3 origin, float scale, uint renderingLayerMask)
        {
            Matrix4x4 matrix = Matrix4x4.TRS(origin, camera.transform.rotation, Vector3.one * scale);
            foreach (Ink ink in m_Inks.Values)
            {
                if (ink.Indices.Count == 0) continue;
                ink.Mesh.Clear();
                ink.Mesh.SetVertices(ink.Points);
                ink.Mesh.SetTriangles(ink.Indices, 0);
                var parameters = new RenderParams(ink.Material)
                {
                    camera = camera,
                    renderingLayerMask = renderingLayerMask,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false,
                    worldBounds = new Bounds(Vector3.zero, Vector3.one * 100000f)
                };
                Graphics.RenderMesh(in parameters, ink.Mesh, 0, matrix);
                ink.Points.Clear();
                ink.Indices.Clear();
            }
        }

        public void Dispose()
        {
            foreach (Ink ink in m_Inks.Values)
            {
                UnityEngine.Object.Destroy(ink.Mesh);
                UnityEngine.Object.Destroy(ink.Material);
            }
            m_Inks.Clear();
        }
    }
}
