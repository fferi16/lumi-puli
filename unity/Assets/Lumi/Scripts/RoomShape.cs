using System.Collections.Generic;
using UnityEngine;

namespace Lumi
{
    /// A padló körvonala felülnézetben (x, z): benne van-e egy pont, és háromszögekre bontás.
    public static class RoomShape
    {
        public static bool Contains(IReadOnlyList<Vector2> poly, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if (poly[i].y > p.y != poly[j].y > p.y &&
                    p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            return inside;
        }

        static float Cross(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        /// Fülvágás; a háromszögek felfelé néznek, ha a pontok a padlón fekszenek.
        public static int[] Triangulate(IReadOnlyList<Vector2> p)
        {
            var idx = new List<int>();
            float area = 0;
            for (int i = 0; i < p.Count; i++)
            {
                idx.Add(i);
                var q = p[(i + 1) % p.Count];
                area += p[i].x * q.y - q.x * p[i].y;
            }
            if (area < 0) idx.Reverse();
            var tri = new List<int>();
            for (int guard = p.Count * p.Count; idx.Count > 2 && guard > 0; guard--)
            {
                bool cut = false;
                for (int i = 0; i < idx.Count && !cut; i++)
                {
                    int a = idx[(i + idx.Count - 1) % idx.Count], b = idx[i], c = idx[(i + 1) % idx.Count];
                    float turn = Cross(p[a], p[b], p[c]);
                    if (turn < -1e-7f) continue;                          // beugró sarok
                    bool ear = true;
                    if (turn > 1e-7f)
                        foreach (int k in idx)
                            if (k != a && k != b && k != c && Cross(p[a], p[b], p[k]) >= 0 &&
                                Cross(p[b], p[c], p[k]) >= 0 && Cross(p[c], p[a], p[k]) >= 0) { ear = false; break; }
                    if (!ear) continue;
                    if (turn > 1e-7f) { tri.Add(a); tri.Add(c); tri.Add(b); }
                    idx.RemoveAt(i);
                    cut = true;
                }
                if (!cut) break;
            }
            return tri.ToArray();
        }
    }
}
