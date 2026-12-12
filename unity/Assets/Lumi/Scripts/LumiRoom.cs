using System;
using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.AI;

namespace Lumi
{
    /// A szoba: járható terület a bútorok kikerüléséhez, és a magyarul megnevezett tárgyak.
    public class LumiRoom : MonoBehaviour
    {
        public const float AgentRadius = 0.2f, AgentHeight = 0.5f;

        public struct Box
        {
            public string name;          // null: csak akadály (pl. fal)
            public Vector3 center, size;
            public Quaternion rotation;
        }

        /// Egy bútor vízszintes teteje, amelyen meg lehet állni.
        public struct Top
        {
            public Vector3 center, u, v;
            public float hu, hv;

            /// A ponthoz legközelebbi hely a tetőn; a ráhagyás beljebb, negatív érték kijjebb visz.
            public Vector3 Clamp(Vector3 p, float margin)
            {
                var d = p - center;
                float a = Mathf.Max(0, hu - margin), b = Mathf.Max(0, hv - margin);
                return center + u * Mathf.Clamp(Vector3.Dot(d, u), -a, a) + v * Mathf.Clamp(Vector3.Dot(d, v), -b, b);
            }
        }

        public const float MaxClimb = 1.15f;

        public bool TryTop(Box b, out Top top)
        {
            top = default;
            var ax = new[] { b.rotation * Vector3.right, b.rotation * Vector3.up, b.rotation * Vector3.forward };
            int up = 0;
            for (int i = 1; i < 3; i++) if (Mathf.Abs(ax[i].y) > Mathf.Abs(ax[up].y)) up = i;
            if (Mathf.Abs(ax[up].y) < 0.95f) return false;
            int i1 = (up + 1) % 3, i2 = (up + 2) % 3;
            top.u = Vector3.ProjectOnPlane(ax[i1], Vector3.up).normalized;
            top.v = Vector3.ProjectOnPlane(ax[i2], Vector3.up).normalized;
            top.hu = b.size[i1] / 2;
            top.hv = b.size[i2] / 2;
            top.center = b.center + Vector3.up * (b.size[up] / 2);
            float h = top.center.y - FloorY;
            return h > 0.08f && h < MaxClimb && top.hu > 0.17f && top.hv > 0.17f;
        }

        public float FloorY { get; private set; }
        public bool Ready { get; private set; }
        public bool Changed { get; private set; }     // másik szoba, nem csak pontosítás
        public event Action RoomReady;

        public Material occluder;            // láthatatlan anyag, eltakarja a bútor mögötti Lumit
        readonly List<GameObject> covers = new();
        readonly Dictionary<string, Box> things = new();
        NavMeshDataInstance nav;
        NavMeshData navData;
        Mesh floorMesh;

        public IEnumerable<string> ThingNames => things.Keys;
        /// Melyik bútorra mutat a sugár (a legközelebbire), és hol éri el.
        public bool Pointed(Ray ray, out string name, out Vector3 point, float reach = 8)
        {
            name = "";
            point = default;
            float best = reach;
            foreach (var (key, b) in things)
            {
                var back = Quaternion.Inverse(b.rotation);
                var local = new Ray(back * (ray.origin - b.center), back * ray.direction);
                if (!new Bounds(Vector3.zero, b.size).IntersectRay(local, out float d) || d <= 0 || d >= best) continue;
                best = d;
                name = key;
            }
            point = ray.GetPoint(best);
            return name.Length > 0;
        }

        /// Eltakarja-e valamelyik bútor a két pont közti rálátást.
        public bool Hidden(Vector3 from, Vector3 to)
        {
            float length = (to - from).magnitude;
            foreach (var b in things.Values)
            {
                var back = Quaternion.Inverse(b.rotation);
                var ray = new Ray(back * (from - b.center), back * (to - from));
                if (new Bounds(Vector3.zero, b.size).IntersectRay(ray, out float d) && d > 0 && d < length) return true;
            }
            return false;
        }

        /// A pont alatti (vagy épp elért) legmagasabb bútor teteje.
        public float? Surface(Vector3 p)
        {
            float? best = null;
            foreach (var b in things.Values)
                if (TryTop(b, out var t) && p.y > t.center.y - 0.04f && Mathf.Abs(Vector3.Dot(p - t.center, t.u)) <= t.hu
                    && Mathf.Abs(Vector3.Dot(p - t.center, t.v)) <= t.hv && (best == null || t.center.y > best)) best = t.center.y;
            return best;
        }

        public bool TryGetThing(string thing, out Box box) => things.TryGetValue(thing ?? "", out box);

        static readonly (MRUKAnchor.SceneLabels label, string name)[] Names =
        {
            (MRUKAnchor.SceneLabels.TABLE, "asztal"), (MRUKAnchor.SceneLabels.COUCH, "kanapé"),
            (MRUKAnchor.SceneLabels.BED, "ágy"), (MRUKAnchor.SceneLabels.STORAGE, "szekrény"),
            (MRUKAnchor.SceneLabels.SCREEN, "képernyő"), (MRUKAnchor.SceneLabels.LAMP, "lámpa"),
            (MRUKAnchor.SceneLabels.PLANT, "növény"), (MRUKAnchor.SceneLabels.DOOR_FRAME, "ajtó"),
            (MRUKAnchor.SceneLabels.WINDOW_FRAME, "ablak"), (MRUKAnchor.SceneLabels.WALL_ART, "kép"),
        };

        /// A padló körvonala a világban, felülnézetben.
        public static List<Vector2> Outline(MRUKRoom room)
        {
            var list = new List<Vector2>();
            var f = room.FloorAnchor;
            if (f.PlaneBoundary2D != null)
                foreach (var p in f.PlaneBoundary2D)
                {
                    var w = f.transform.TransformPoint(new Vector3(p.x, p.y, 0));
                    list.Add(new Vector2(w.x, w.z));
                }
            return list;
        }

        public void BuildFromMruk(MRUKRoom room, bool changed)
        {
            var floor = room.FloorAnchor;
            if (floor == null) return;
            const MRUKAnchor.SceneLabels walls =
                MRUKAnchor.SceneLabels.WALL_FACE | MRUKAnchor.SceneLabels.INNER_WALL_FACE;
            var boxes = new List<Box>();
            foreach (var a in room.Anchors)
            {
                if (a == null || a == floor) continue;
                string thing = null;
                foreach (var n in Names)
                    if (a.HasAnyLabel(n.label)) { thing = n.name; break; }
                if (a.VolumeBounds is Bounds v)
                    boxes.Add(new Box { name = thing, rotation = a.transform.rotation,
                        center = a.transform.TransformPoint(v.center), size = v.size });
                else if (a.PlaneRect is Rect r && (thing != null || a.HasAnyLabel(walls)))
                    boxes.Add(new Box { name = thing, rotation = a.transform.rotation,
                        center = a.transform.TransformPoint(r.center), size = new Vector3(r.width, r.height, 0.08f) });
            }
            Build(floor.transform.position.y, Outline(room), boxes, changed);
        }

        public void Build(float floorY, List<Vector2> outline, List<Box> boxes, bool changed = true)
        {
            var tris = RoomShape.Triangulate(outline);
            if (tris.Length == 0) { Debug.LogWarning("LUMI_SZOBA hibás padlókörvonal"); return; }
            Changed = changed;
            Clear();
            floorMesh = new Mesh { name = "Padló" };
            floorMesh.SetVertices(outline.ConvertAll(p => new Vector3(p.x, floorY, p.y)));
            floorMesh.SetTriangles(tris, 0);
            floorMesh.RecalculateBounds();
            var bounds = floorMesh.bounds;
            FloorY = floorY;
            things.Clear();
            var src = new List<NavMeshBuildSource>
            {
                new()
                {
                    shape = NavMeshBuildSourceShape.Mesh, area = 0,
                    sourceObject = floorMesh, transform = Matrix4x4.identity
                }
            };
            var count = new Dictionary<string, int>();
            foreach (var b in boxes)
            {
                // area 1 = nem járható, így a bútor tetejére sem mászik fel
                src.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, area = 1, size = b.size,
                    transform = Matrix4x4.TRS(b.center, b.rotation, Vector3.one) });
                if (b.name == null) continue;
                count.TryGetValue(b.name, out int c);
                count[b.name] = ++c;
                things[c == 1 ? b.name : $"{b.name} {c}"] = b;
            }

            var s = NavMesh.GetSettingsByIndex(0);
            s.agentRadius = AgentRadius;
            s.agentHeight = AgentHeight;
            s.agentClimb = 0.04f;
            s.agentSlope = 5;
            s.overrideVoxelSize = true;
            s.voxelSize = 0.04f;
            s.minRegionArea = 0.1f;
            var area = new Bounds(new Vector3(bounds.center.x, floorY + 1, bounds.center.z),
                new Vector3(bounds.size.x + 1, 3, bounds.size.z + 1));
            navData = NavMeshBuilder.BuildNavMeshData(s, src, area, Vector3.zero, Quaternion.identity);
            if (navData != null) nav = NavMesh.AddNavMeshData(navData);
            foreach (var b in boxes) Cover(b);
            Debug.Log($"LUMI_SZOBA {boxes.Count} doboz, tárgyak: {string.Join(", ", things.Keys)}");
            Ready = navData != null;
            if (Ready) RoomReady?.Invoke();
        }

        /// A kért ponthoz legközelebbi járható hely, amely Lumi felől el is érhető.
        public static bool TryReach(Vector3 from, Vector3 wanted, out Vector3 spot)
        {
            spot = from;
            if (!NavMesh.SamplePosition(from, out var a, 1f, NavMesh.AllAreas)) return false;
            if (!NavMesh.SamplePosition(wanted, out var b, 2.5f, NavMesh.AllAreas)) return false;
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) || path.corners.Length == 0)
                return false;
            spot = path.corners[^1];      // részleges útnál a legközelebbi elérhető pont
            return true;
        }

        void Cover(Box b)
        {
            // a falak és képek vékony lapjai kimaradnak
            if (occluder == null || Mathf.Min(b.size.x, b.size.y, b.size.z) < 0.1f) return;
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = "Takarás " + b.name;
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(transform, false);
            g.transform.SetPositionAndRotation(b.center, b.rotation);
            g.transform.localScale = b.size;
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = occluder;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            covers.Add(g);
        }

        void Clear()
        {
            foreach (var g in covers) if (g != null) Destroy(g);
            covers.Clear();
            if (nav.valid) nav.Remove();
            if (navData != null) Destroy(navData);
            navData = null;
            if (floorMesh != null) Destroy(floorMesh);
        }

        void OnDestroy() => Clear();
    }
}
