using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lumi
{
    /// Egy alkatrész: s = alak, v = középpont xyz, méret xyz (cm), forgatás xyz (fok), c = #rrggbb.
    [Serializable]
    public class PropPart { public string s = "box"; public float[] v; public string c = "#ffffff"; }

    /// Egyszerű alakokból egyetlen, csúcsszínes hálót épít, így egy tárgy egyetlen rajzolási hívás.
    public static class PropMesh
    {
        const int Seg = 20;

        public static PropPart Part(string shape, string color, float x, float y, float z, float sx, float sy, float sz,
            float rx = 0, float ry = 0, float rz = 0) => new() { s = shape, c = color, v = new[] { x, y, z, sx, sy, sz, rx, ry, rz } };

        /// Méterben, az alkatrészek megadott helyén (nem tolja el a középpontot).
        public static Mesh Build(IList<PropPart> parts)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var c = new List<Color>();
            var t = new List<int>();
            foreach (var p in parts)
            {
                if (p?.v == null || p.v.Length < 6) continue;
                var pos = new Vector3(p.v[0], p.v[1], p.v[2]) * 0.01f;
                var size = new Vector3(Mathf.Max(0.1f, p.v[3]), Mathf.Max(0.1f, p.v[4]), Mathf.Max(0.1f, p.v[5])) * 0.01f;
                var rot = p.v.Length >= 9 ? Quaternion.Euler(p.v[6], p.v[7], p.v[8]) : Quaternion.identity;
                if (!ColorUtility.TryParseHtmlString(p.c, out var col)) col = Color.white;
                col = col.linear;                       // a csúcsszín lineáris térben számolódik
                int at = v.Count;
                Shape(p.s, (a, b) =>
                {
                    v.Add(pos + rot * Vector3.Scale(a, size));
                    n.Add((rot * new Vector3(b.x / size.x, b.y / size.y, b.z / size.z)).normalized);
                    c.Add(col);
                }, i => t.Add(at + i));
            }
            var m = new Mesh { name = "Tárgy", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetColors(c);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        /// Egységnyi (1×1×1-es) alak a középpont körül.
        static void Shape(string s, Action<Vector3, Vector3> vert, Action<int> index)
        {
            if (s == "torus") { Torus(vert, index); return; }
            if (s is not ("sphere" or "cylinder" or "cone" or "dome")) { Box(vert, index); return; }
            // forgástest: sugár, magasság, és a normális a két irányban
            var prof = new List<(float r, float y, float nr, float ny)>();
            if (s == "sphere")
                for (int i = 0; i <= 12; i++)
                {
                    float a = Mathf.PI * i / 12 - Mathf.PI / 2;
                    prof.Add((Mathf.Cos(a) / 2, Mathf.Sin(a) / 2, Mathf.Cos(a), Mathf.Sin(a)));
                }
            else if (s == "dome")                       // alul nyitott félgömb
                for (int i = 0; i <= 8; i++)
                {
                    float a = Mathf.PI / 2 * i / 8;
                    prof.Add((Mathf.Cos(a) / 2, Mathf.Sin(a) - 0.5f, Mathf.Cos(a) * 2, Mathf.Sin(a)));
                }
            else
            {
                float top = s == "cone" ? 0 : 0.5f, slope = s == "cone" ? 0.5f : 0;
                prof.AddRange(new[] { (0f, -0.5f, 0f, -1f), (0.5f, -0.5f, 0f, -1f), (0.5f, -0.5f, 1f, slope), (top, 0.5f, 1f, slope) });
                if (top > 0) prof.AddRange(new[] { (top, 0.5f, 0f, 1f), (0f, 0.5f, 0f, 1f) });
            }
            foreach (var p in prof)
                for (int j = 0; j <= Seg; j++)
                {
                    float a = 2 * Mathf.PI * j / Seg, cs = Mathf.Cos(a), sn = Mathf.Sin(a);
                    vert(new Vector3(p.r * cs, p.y, p.r * sn), new Vector3(p.nr * cs, p.ny, p.nr * sn));
                }
            Grid(prof.Count, index);
        }

        static void Grid(int rows, Action<int> index)
        {
            for (int i = 0; i < rows - 1; i++)
                for (int j = 0; j < Seg; j++)
                {
                    int a = i * (Seg + 1) + j, b = a + Seg + 1;
                    foreach (int k in new[] { a, b, b + 1, a, b + 1, a + 1 }) index(k);
                }
        }

        static void Torus(Action<Vector3, Vector3> vert, Action<int> index)
        {
            const float R = 0.39f, r = 0.11f;           // vízszintesen fekvő gyűrű
            for (int i = 0; i <= 10; i++)
                for (int j = 0; j <= Seg; j++)
                {
                    float a = 2 * Mathf.PI * i / 10, b = 2 * Mathf.PI * j / Seg;
                    float d = R + r * Mathf.Cos(a);
                    vert(new Vector3(d * Mathf.Cos(b), Mathf.Sin(a) / 2, d * Mathf.Sin(b)),
                         new Vector3(Mathf.Cos(a) * Mathf.Cos(b) * 0.5f / r, Mathf.Sin(a), Mathf.Cos(a) * Mathf.Sin(b) * 0.5f / r));
                }
            Grid(11, index);
        }

        static void Box(Action<Vector3, Vector3> vert, Action<int> index)
        {
            int at = 0;
            foreach (var d in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
            {
                var u = Mathf.Abs(d.y) > 0 ? Vector3.right : Vector3.up;
                var w = Vector3.Cross(d, u);
                vert((d - u - w) / 2, d);
                vert((d + u - w) / 2, d);
                vert((d + u + w) / 2, d);
                vert((d - u + w) / 2, d);
                foreach (int k in new[] { 0, 1, 2, 0, 2, 3 }) index(at + k);
                at += 4;
            }
        }
    }
}
