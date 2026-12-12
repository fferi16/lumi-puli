using UnityEngine;

namespace Lumi
{
    /// A levegőben lebegő menü: a bal kontroller Y vagy menü gombjával, csupasz kézzel a bal kéz menü-mozdulatával
    /// (tenyér az arc felé, csippentés), vagy a "menü" szóval jön elő. Választani rámutatva (ravasz, csippentés)
    /// vagy az ujjal megbökve lehet.
    public class LumiMenu : MonoBehaviour
    {
        public LumiBrain brain;
        public LumiCare care;
        public Transform head;
        public Material material;
        public Transform[] tips;                 // a két kéz csippentési pontja: megbökéshez

        public static readonly (string id, string text)[] Items =
        {
            ("eat_bowl", "Etetés"), ("drink_bowl", "Itatás"), ("come_to_user", "Gyere ide"), ("sit", "Ül"),
            ("dance", "Tánc"), ("hide", "Bújócska"), ("sleep", "Alvás"), ("", "Bezár"),
        };
        const float W = 0.15f, H = 0.055f, Gap = 0.012f, Top = 0.09f;
        static readonly Color Back = new(0.1f, 0.09f, 0.12f), Idle = new(0.23f, 0.2f, 0.28f), Hot = new(0.95f, 0.6f, 0.25f),
                              FoodC = new(0.95f, 0.62f, 0.3f), WaterC = new(0.35f, 0.7f, 1f);

        GameObject panel;
        GameObject[] buttons;
        Transform foodBar, waterBar;
        int hot = -1;
        float usedAt, pokedAt;
        public string Last = "";                 // a legutóbb választott gomb
        public bool Open => panel != null && panel.activeSelf;

        static Vector3 Center(int i) => new((i % 2 - 0.5f) * (W + Gap), Top - 0.075f - (i / 2) * (H + Gap), 0);

        void Build()
        {
            panel = new GameObject("Menü");
            int rows = (Items.Length + 1) / 2;
            float height = 0.11f + rows * (H + Gap);
            LumiShapes.Box("Hát", panel.transform, new Vector3(0, Top - height / 2 + 0.02f, 0.008f), new Vector3(2 * W + 3 * Gap, height, 0.006f), Back, material);
            foodBar = Bar("Jóllakott", 0.045f, FoodC);
            waterBar = Bar("Víz", 0.015f, WaterC);
            buttons = new GameObject[Items.Length];
            for (int i = 0; i < Items.Length; i++)
            {
                buttons[i] = LumiShapes.Box(Items[i].text, panel.transform, Center(i), new Vector3(W, H, 0.006f), Idle, material);
                LumiShapes.Label(Items[i].text, buttons[i].transform, new Vector3(0, 0, -0.006f), 0.0034f, Color.white);
            }
            panel.SetActive(false);
        }

        Transform Bar(string text, float y, Color color)
        {
            LumiShapes.Label(text, panel.transform, new Vector3(-W * 0.62f, Top + y - 0.03f, -0.002f), 0.0022f, new Color(0.85f, 0.85f, 0.9f));
            var pivot = new GameObject(text + " sáv").transform;
            pivot.SetParent(panel.transform, false);
            pivot.localPosition = new Vector3(-0.01f, Top + y - 0.03f, 0);
            LumiShapes.Box("sáv", pivot, new Vector3(0.075f, 0, 0), new Vector3(0.15f, 0.012f, 0.004f), color, material);
            return pivot;
        }

        /// Megjelenik a felhasználó előtt, kézközelben.
        public void Show()
        {
            if (panel == null) Build();
            var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            panel.transform.SetPositionAndRotation(head.position + fwd * 0.5f + Vector3.down * 0.18f, Quaternion.LookRotation(fwd));
            panel.SetActive(true);
            usedAt = Time.time;
            pokedAt = Time.time + 0.5f;          // amíg megjelenik, ne bökje meg véletlenül
            Light(-1);
        }

        public void Hide() { if (panel != null) panel.SetActive(false); }

        public void Toggle() { if (Open) Hide(); else Show(); }

        void Light(int i)
        {
            if (i == hot) return;
            if (hot >= 0) LumiShapes.Paint(buttons[hot], Idle);
            if (i >= 0) LumiShapes.Paint(buttons[i], Hot);
            hot = i;
        }

        int ButtonAt(Vector3 local)
        {
            for (int i = 0; i < Items.Length; i++)
            {
                var d = local - Center(i);
                if (Mathf.Abs(d.x) < W / 2 && Mathf.Abs(d.y) < H / 2) return i;
            }
            return -1;
        }

        /// A sugár a menün van-e; ha igen, megadja a pontot, kiemeli a gombot, és lenyomásra ki is választja.
        public bool Aim(Ray ray, bool pressed, out Vector3 point)
        {
            point = default;
            if (!Open) return false;
            var t = panel.transform;
            if (!new Plane(-t.forward, t.position).Raycast(ray, out float d) || d > 3) { Light(-1); return false; }
            point = ray.GetPoint(d);
            var local = t.InverseTransformPoint(point);
            if (Mathf.Abs(local.x) > W + 2 * Gap || local.y > Top + 0.03f || local.y < Center(Items.Length - 1).y - H) { Light(-1); return false; }
            int i = ButtonAt(local);
            Light(i);
            usedAt = Time.time;
            if (pressed && i >= 0) Choose(i);
            return true;
        }

        public void Choose(int i)
        {
            Last = Items[i].id;
            Hide();
            if (Last.Length > 0 && brain != null) brain.Command(Last);
        }

        void Update()
        {
            if (OVRInput.GetDown(OVRInput.RawButton.Y) || OVRInput.GetDown(OVRInput.Button.Start)) Toggle();
            if (!Open) return;
            if (care != null)
            {
                foodBar.localScale = new Vector3(Mathf.Max(0.02f, care.Food), 1, 1);
                waterBar.localScale = new Vector3(Mathf.Max(0.02f, care.Water), 1, 1);
            }
            // megbökés ujjal
            if (tips != null && Time.time > pokedAt)
                foreach (var tip in tips)
                {
                    if (tip == null || !tip.gameObject.activeInHierarchy) continue;
                    var local = panel.transform.InverseTransformPoint(tip.position);
                    int i = ButtonAt(local);
                    if (i < 0 || Mathf.Abs(local.z) > 0.02f) continue;
                    pokedAt = Time.time + 0.8f;
                    Choose(i);
                    return;
                }
            if (Time.time - usedAt > 25 || (head.position - panel.transform.position).magnitude > 1.6f) Hide();
        }
    }
}
