using System.Collections.Generic;
using UnityEngine;

namespace Lumi
{
    /// Lumi kis tabletje: a háta mögül kerül elő, képet vagy rövid szöveget mutat, aztán eltűnik.
    public class LumiTablet : MonoBehaviour
    {
        public const float W = 0.32f, H = 0.245f, ScreenW = 0.296f, ScreenH = 0.222f;
        public Material frameMaterial, screenMaterial;
        public Transform user;

        Transform panel;
        MeshRenderer screen;
        TextMesh text;
        MaterialPropertyBlock block;
        Texture photo;
        float shown, big;
        bool wantBig;
        bool wanted;

        public bool Visible => wanted;
        public float Shown => Mathf.SmoothStep(0, 1, shown);
        public float Big => Mathf.SmoothStep(0, 1, big);      // weboldalnál kinagyítva, a feje fölé tartja
        public const float BigScale = 1.8f;
        public string Text => text.text;
        public Vector3 Grip(float side) => panel.TransformPoint(Vector3.Lerp(
            new Vector3(side * W * 0.48f, 0.02f, 0), new Vector3(side * W * 0.24f, -H * 0.5f, 0), Big));

        void Awake()
        {
            block = new MaterialPropertyBlock();
            panel = new GameObject("Tablet").transform;
            panel.SetParent(transform, false);
            Part("Keret", Slab(W, H, 0.018f, 0.012f), frameMaterial, 0);
            screen = Part("Kijelző", Slab(ScreenW, ScreenH, 0.008f, 0), screenMaterial, 0.0075f);
            var go = new GameObject("Szöveg");
            go.transform.SetParent(panel, false);
            // a tablet +z felé néz, a TextMesh viszont -z felől olvasható
            go.transform.localPosition = new Vector3(0, 0, 0.01f);
            go.transform.localRotation = Quaternion.Euler(0, 180, 0);
            text = go.AddComponent<TextMesh>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            go.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;
            text.fontSize = 64;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = new Color(0.95f, 0.98f, 1);
            panel.gameObject.SetActive(false);
        }

        MeshRenderer Part(string n, Mesh m, Material mat, float z)
        {
            var g = new GameObject(n);
            g.transform.SetParent(panel, false);
            g.transform.localPosition = new Vector3(0, 0, z);
            g.AddComponent<MeshFilter>().sharedMesh = m;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        public void ShowPhoto(Texture t) { photo = t; text.text = ""; Open(t, Color.white); }

        public void ShowWeb(Texture t) { photo = null; text.text = ""; Open(t, Color.white); wantBig = true; }

        public void ShowText(string s)
        {
            var lines = Layout(s, out float size);
            text.text = lines;
            text.characterSize = size;
            Open(null, new Color(0.07f, 0.16f, 0.24f));
        }

        void Open(Texture t, Color c)
        {
            block.Clear();
            if (t != null) block.SetTexture("_BaseMap", t);
            block.SetColor("_BaseColor", c);
            screen.SetPropertyBlock(block);
            wanted = true;
            wantBig = false;
            panel.gameObject.SetActive(true);
            Move();
        }

        public void Hide() => wanted = false;

        /// Úgy tördel, hogy a szöveg kiférjen a kijelzőre: hosszabb szöveg kisebb betűkkel.
        public static string Layout(string s, out float characterSize)
        {
            s = (s ?? "").Replace("\r", "").Trim();
            string best = "";
            characterSize = 0;
            foreach (int width in new[] { 14, 18, 22, 27, 32 })
            {
                var all = new List<string>();
                foreach (var l in s.Split('\n')) all.AddRange(LumiCharacter.Wrap(l.Trim(), width).Split('\n'));
                int longest = 1;
                foreach (var l in all) longest = Mathf.Max(longest, l.Length);
                // egy sor magassága kb. 0,115 × 64 × méret, egy betű szélessége átlagosan 3,1 × méret
                float byHeight = ScreenH * 0.9f / (all.Count * 7.4f), byWidth = ScreenW * 0.92f / (longest * 3.1f);
                float size = Mathf.Min(byHeight, byWidth, 0.0065f);
                if (size <= characterSize) continue;
                characterSize = size;
                best = string.Join("\n", all);
            }
            return best;
        }

        void LateUpdate()
        {
            if (!panel.gameObject.activeSelf) return;
            big = Mathf.MoveTowards(big, wantBig && wanted ? 1 : 0, Time.deltaTime / 0.6f);
            shown = Mathf.MoveTowards(shown, wanted ? 1 : 0, Time.deltaTime / 0.7f);
            Move();
            if (!wanted && shown <= 0)
            {
                panel.gameObject.SetActive(false);
                if (photo != null) { block.Clear(); screen.SetPropertyBlock(block); photo = null; }
            }
        }

        void Move()
        {
            // háta mögül, a jobb oldalán át elölre
            Vector3 back = new(0.02f, 0.24f, -0.15f), side = new(0.27f, 0.27f, 0.04f), front = Vector3.Lerp(new(0, 0.165f, 0.215f), new(0, 0.71f, 0.07f), Big);
            float t = Shown;
            panel.localPosition = Vector3.Lerp(Vector3.Lerp(back, side, t), Vector3.Lerp(side, front, t), t);
            panel.localScale = Vector3.one * Mathf.Lerp(0.25f, Mathf.Lerp(1, BigScale, Big), t);
            var face = transform.forward;
            if (user != null)
            {
                var d = transform.InverseTransformDirection(user.position - transform.TransformPoint(front));
                // a felhasználó szeme felé dől, de nem fordul ki Lumi kezéből
                float pitch = Mathf.Clamp(Mathf.Atan2(d.y, Mathf.Max(0.01f, new Vector2(d.x, d.z).magnitude)) * Mathf.Rad2Deg, 0, 65);
                float yaw = Mathf.Clamp(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -30, 30);
                face = transform.rotation * Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
            }
            panel.rotation = Quaternion.Slerp(transform.rotation * Quaternion.Euler(0, 180, 0),
                Quaternion.LookRotation(face, transform.up), t);
        }

        /// Lekerekített sarkú lap, +z felé néző előlappal; vastagság nélkül csak az előlap.
        static Mesh Slab(float w, float h, float r, float depth)
        {
            var outline = new List<Vector2>();
            for (int c = 0; c < 4; c++)
                for (int i = 0; i <= 6; i++)
                {
                    float a = (c * 90 + i * 15) * Mathf.Deg2Rad;
                    float cx = (c is 0 or 3 ? 1 : -1) * (w / 2 - r), cy = (c < 2 ? 1 : -1) * (h / 2 - r);
                    outline.Add(new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r));
                }
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            int n = outline.Count;
            void Face(float z, bool forward)
            {
                int at = v.Count;
                foreach (var p in outline)
                {
                    v.Add(new Vector3(p.x, p.y, z));
                    uv.Add(new Vector2(0.5f - p.x / w, p.y / h + 0.5f));    // szemből nézve nem tükrözött
                }
                for (int i = 1; i < n - 1; i++)
                    tri.AddRange(forward ? new[] { at, at + i, at + i + 1 } : new[] { at, at + i + 1, at + i });
            }
            Face(depth / 2, true);
            if (depth > 0)
            {
                Face(-depth / 2, false);
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    tri.AddRange(new[] { i, n + i, n + j, i, n + j, j });
                }
            }
            var m = new Mesh { name = "Lap" };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
