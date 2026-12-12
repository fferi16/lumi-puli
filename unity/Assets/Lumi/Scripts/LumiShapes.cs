using System.Collections.Generic;
using UnityEngine;

namespace Lumi
{
    /// Egyszerű, színezett testek (a Lumi/Targy árnyaló a csúcsszínt rajzolja ki).
    public static class LumiShapes
    {
        public static GameObject Box(string name, Transform parent, Vector3 center, Vector3 size, Color color, Material material)
        {
            var v = new List<Vector3>();
            var t = new List<int>();
            Vector3 h = size / 2;
            foreach (var n in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
            {
                Vector3 a = new(n.y, n.z, n.x), b = Vector3.Cross(n, a);
                int i = v.Count;
                foreach (var (x, y) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }) v.Add(Vector3.Scale(n + a * x + b * y, h));
                t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            return Make(name, parent, center, v, t, color, material);
        }

        /// Álló henger; a teteje lehet szélesebb (tál).
        public static GameObject Cylinder(string name, Transform parent, Vector3 center, float bottom, float top, float height,
                                          Color color, Material material, int sides = 24)
        {
            var v = new List<Vector3>();
            var t = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                float a0 = Mathf.PI * 2 * i / sides, a1 = Mathf.PI * 2 * (i + 1) / sides;
                Vector3 d0 = new(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new(Mathf.Cos(a1), 0, Mathf.Sin(a1)), up = Vector3.up * height / 2;
                int k = v.Count;
                v.AddRange(new[] { d0 * bottom - up, d1 * bottom - up, d1 * top + up, d0 * top + up,      // palást
                                   up, d0 * top + up, d1 * top + up, -up, d1 * bottom - up, d0 * bottom - up });
                t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3, k + 4, k + 5, k + 6, k + 7, k + 8, k + 9 });
            }
            return Make(name, parent, center, v, t, color, material);
        }

        static GameObject Make(string name, Transform parent, Vector3 center, List<Vector3> v, List<int> t, Color color, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            Paint(go, color);
            return go;
        }

        public static void Paint(GameObject go, Color color)
        {
            var mesh = go.GetComponent<MeshFilter>().sharedMesh;
            var c = new Color[mesh.vertexCount];
            for (int i = 0; i < c.Length; i++) c[i] = color;
            mesh.colors = c;
        }

        public static TextMesh Label(string text, Transform parent, Vector3 pos, float size, Color color)
        {
            var go = new GameObject("Felirat");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var tm = go.AddComponent<TextMesh>();
            tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.fontSize = 64;
            tm.characterSize = size;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
            tm.text = text;
            go.GetComponent<MeshRenderer>().sharedMaterial = tm.font.material;
            return tm;
        }
    }
}
