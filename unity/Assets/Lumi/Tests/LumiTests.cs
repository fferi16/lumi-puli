using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

namespace Lumi.Tests
{
    /// Próbaszoba szemüveg nélkül: 5x5 m, középen asztal, oldalt kanapé.
    public class LumiTests
    {
        LumiRoom room;
        LumiCharacter lumi;
        Camera cam;
        readonly List<GameObject> made = new();
        static readonly LumiRoom.Box Table = new() { name = "asztal", center = new Vector3(0, 0.37f, 0),
            size = new Vector3(1.2f, 0.74f, 0.8f), rotation = Quaternion.identity };
        static readonly LumiRoom.Box Couch = new() { name = "kanapé", center = new Vector3(-2, 0.4f, 0),
            size = new Vector3(0.9f, 0.8f, 1.9f), rotation = Quaternion.identity };

        static readonly List<Vector2> Square = new() { new(-2.5f, -2.5f), new(2.5f, -2.5f), new(2.5f, 2.5f), new(-2.5f, 2.5f) };

        GameObject Make(string n) { var g = new GameObject(n); made.Add(g); return g; }

        [UnitySetUp]
        public IEnumerator Up()
        {
            room = Make("szoba").AddComponent<LumiRoom>();
            room.Build(0, Square, new() { Table, Couch });
            var user = Make("szemuveg").transform;
            user.position = new Vector3(0, 1.6f, -2);
            cam = Make("kamera").AddComponent<Camera>();
            cam.backgroundColor = new Color(0.16f, 0.15f, 0.14f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.fieldOfView = 40;
            var go = Object.Instantiate(Resources.Load<GameObject>("Lumi"));
            made.Add(go);
            lumi = go.GetComponent<LumiCharacter>();
            lumi.user = user;
            yield return null;
        }

        [TearDown]
        public void Down() { foreach (var g in made) Object.Destroy(g); made.Clear(); }

        void Shot(string file, Vector3 from, Vector3 look)
        {
            cam.transform.position = from;
            cam.transform.LookAt(look);
            var rt = new RenderTexture(700, 700, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(700, 700, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 700, 700), 0, 0);
            Directory.CreateDirectory("TestShots");
            File.WriteAllBytes($"TestShots/{file}.png", tex.EncodeToPNG());
            cam.targetTexture = null;
            RenderTexture.active = null;
            Object.Destroy(rt);
            Object.Destroy(tex);
        }

        [UnityTest]
        public IEnumerator MegkeruliAzAsztaltEsMegerkezik()
        {
            Assert.IsTrue(lumi.Place(new Vector3(0, 0, 1.6f)));
            var goal = new Vector3(0, 0, -1.4f);
            Assert.IsTrue(lumi.GoTo(goal));
            yield return null;
            float closest = 9, end = Time.time + 25;
            while (lumi.Moving && Time.time < end)
            {
                var p = lumi.transform.position;
                float dx = Mathf.Max(0, Mathf.Abs(p.x) - 0.6f), dz = Mathf.Max(0, Mathf.Abs(p.z) - 0.4f);
                closest = Mathf.Min(closest, Mathf.Sqrt(dx * dx + dz * dz));
                Assert.Less(p.y, 0.15f, "felmászott a bútorra");
                yield return null;
            }
            Assert.Less(Vector3.Distance(lumi.transform.position, goal), 0.25f);
            Assert.Greater(closest, 0.1f, "átment az asztalon");
            Assert.Less(closest, 1.5f);
        }

        [UnityTest]
        public IEnumerator ButorraKuldveMellettaAllMeg()
        {
            lumi.Place(new Vector3(1.8f, 0, 1.6f));
            Assert.IsTrue(lumi.GoTo(Table.center));
            yield return lumi.WaitArrive();
            var p = lumi.transform.position;
            Assert.Less(p.y, 0.15f);
            Assert.IsFalse(Mathf.Abs(p.x) < 0.6f && Mathf.Abs(p.z) < 0.4f);
            Assert.Less(Vector3.Distance(p, Table.center), 1.4f);
        }

        [UnityTest]
        public IEnumerator AgyHangjaraCselekszik()
        {
            var brain = Make("agy").AddComponent<LumiBrain>();
            brain.enabled = false;
            brain.lumi = lumi;
            brain.room = room;
            brain.autonomous = false;
            lumi.Place(new Vector3(1.8f, 0, 1.6f));
            yield return brain.Do(new LumiBrain.Answer { intent = "come_to_user", speech = "Megyek!" });
            var d = lumi.transform.position - lumi.user.position;
            d.y = 0;
            Assert.Less(d.magnitude, 1.3f);
            Assert.Less(Vector3.Angle(lumi.transform.forward, -d), 6, "nem felém néz");
            Assert.Less(Vector3.Angle(Vector3.ProjectOnPlane(lumi.user.forward, Vector3.up), d), 35, "nem a látómezőbe jött");
            // ismeretlen tárgyra nem akad el
            yield return brain.Do(new LumiBrain.Answer { intent = "go_to", target = "hűtő" });
            Assert.Less(Vector3.Distance(lumi.transform.position, lumi.user.position), 2.2f);
        }

        LumiBrain Brain()
        {
            var brain = Make("agy").AddComponent<LumiBrain>();
            brain.enabled = false;
            brain.autonomous = false;
            brain.lumi = lumi;
            brain.room = room;
            brain.photo = brain.gameObject.AddComponent<LumiCamera>();
            return brain;
        }

        static Texture2D Pattern()          // bal felül piros, jobb felül zöld, alul kék
        {
            var t = new Texture2D(64, 48);
            for (int x = 0; x < 64; x++)
                for (int y = 0; y < 48; y++)
                    t.SetPixel(x, y, y < 24 ? Color.blue : x < 32 ? Color.red : Color.green);
            t.Apply();
            return t;
        }

        [UnityTest]
        public IEnumerator FelmaszikEsLejon()
        {
            var brain = Brain();
            lumi.Place(new Vector3(1.4f, 0, -0.9f));
            brain.StartCoroutine(brain.Do(new LumiBrain.Answer { intent = "climb", target = "asztal" }));
            for (float end = Time.time + 12; !lumi.Climbing && Time.time < end;) yield return null;
            Assert.IsTrue(lumi.Climbing, "nem kezdett mászni");
            yield return new WaitForSeconds(1.6f);
            var p = lumi.transform.position;
            Shot("6_maszik", p + new Vector3(0.9f, 0.5f, -1.5f), p + Vector3.up * 0.2f);
            brain.StopAllCoroutines();          // új parancs közben sem maradhat a levegőben
            lumi.Interrupt();
            for (float end = Time.time + 6; lumi.Climbing && Time.time < end;) yield return null;
            p = lumi.transform.position;
            Assert.IsTrue(lumi.OnTop);
            Assert.AreEqual(0.74f, p.y, 0.01f);
            Assert.IsTrue(Mathf.Abs(p.x) < 0.5f && Mathf.Abs(p.z) < 0.3f, "nem az asztalon áll: " + p);
            yield return lumi.StrollOnTop(new Vector2(-1, 1));
            p = lumi.transform.position;
            Assert.IsTrue(Mathf.Abs(p.x) < 0.5f && Mathf.Abs(p.z) < 0.3f, "leesne: " + p);
            Shot("7_asztalon", p + new Vector3(0.3f, 0.5f, -1.6f), p);
            yield return brain.Do(new LumiBrain.Answer { intent = "come_to_user" });
            p = lumi.transform.position;
            Assert.IsFalse(lumi.OnTop);
            Assert.Less(p.y, 0.1f);
            var d = p - lumi.user.position;
            d.y = 0;
            Assert.Less(d.magnitude, 1.35f, "nem jött oda");
        }

        [Test]
        public void MagasraNemMaszik()
        {
            var b = Table;
            Assert.IsTrue(room.TryTop(b, out var t));
            Assert.AreEqual(0.74f, t.center.y, 0.001f);
            // a szemüveg bútorai fektetett tengellyel jönnek: a z néz felfelé
            b.rotation = Quaternion.Euler(-90, 30, 0);
            b.size = new Vector3(1.2f, 0.8f, 0.74f);
            Assert.IsTrue(room.TryTop(b, out t));
            Assert.AreEqual(0.74f, t.center.y, 0.001f);
            Assert.AreEqual(1f, t.hu + t.hv, 0.001f);
            b.center.y = 1;
            b.size.z = 2;
            Assert.IsFalse(room.TryTop(b, out _));
        }

        [UnityTest]
        public IEnumerator TabletenMutat()
        {
            var brain = Brain();
            brain.photo.fake = Pattern;
            lumi.tablet.user = lumi.user;
            lumi.Place(new Vector3(0, 0, -1));
            var run = brain.StartCoroutine(brain.Do(new LumiBrain.Answer { intent = "take_photo" }));
            for (float end = Time.time + 12; lumi.tablet.Shown < 1 && Time.time < end;) yield return null;
            Assert.AreEqual(1, lumi.tablet.Shown, 0.01f, "nem vette elő");
            yield return new WaitForSeconds(0.5f);
            var p = lumi.transform.position;
            Shot("8_fenykep", lumi.user.position, p + Vector3.up * 0.25f);
            Shot("9_fenykep_oldalrol", p + new Vector3(0.9f, 0.5f, -0.6f), p + Vector3.up * 0.22f);
            brain.StopCoroutine(run);
            lumi.tablet.ShowText("Budapest\nMa: 3 fok, derült\nVasárnap: 2-6 fok, szitálás\nHétfő: 1-5 fok, eső");
            yield return new WaitForSeconds(0.3f);
            Shot("10_idojaras", lumi.user.position, p + Vector3.up * 0.25f);
            lumi.Interrupt();
            yield return new WaitForSeconds(1);
            Assert.AreEqual(0, lumi.tablet.Shown, 0.01f, "nem tette el");
        }

        [UnityTest]
        public IEnumerator GondolkodasLatszik()
        {
            lumi.Place(new Vector3(0, 0, -1.2f));
            yield return lumi.Face(lumi.user.position);
            Assert.IsFalse(lumi.bubble.gameObject.activeSelf);
            lumi.Thinking = true;
            yield return new WaitForSeconds(1.3f);
            Assert.IsTrue(lumi.bubble.gameObject.activeSelf);
            StringAssert.Contains("•", lumi.bubble.text);
            var p = lumi.transform.position;
            Shot("11_gondolkodik", p + new Vector3(-0.25f, 0.5f, -1.4f), p + Vector3.up * 0.32f);
            lumi.Interrupt();
            yield return new WaitForSeconds(0.2f);
            Assert.IsFalse(lumi.bubble.gameObject.activeSelf, "ottmaradt a jelzés");
        }

        static PropPart P(string s, string c, params float[] v) => new() { s = s, c = c, v = v };

        [System.Serializable] class Made { public List<LumiBrain.Answer> list; }

        [UnityTest, Timeout(240000)]
        public IEnumerator Targyak()
        {
            var brain = Brain();
            var props = lumi.props;
            lumi.Place(new Vector3(0, 0, -0.85f));
            yield return lumi.Face(lumi.user.position);
            var cases = new List<LumiBrain.Answer> {
                new() { prop_name = "labda", prop_use = "ball" }, new() { prop_name = "esernyő", prop_use = "umbrella" },
                new() { prop_name = "gitár", prop_use = "music" },
                new() { prop_name = "dob", prop_use = "music", parts = new() { P("cylinder", "#c0392b", 0, 6, 0, 20, 12, 20), P("cylinder", "#f5f0e0", 0, 12, 0, 19, 1, 19) } },
                new() { prop_name = "kard", prop_use = "hold", parts = new() { P("box", "#d0d8e0", 0, 22, 0, 3, 26, 1), P("box", "#c9a227", 0, 9, 0, 10, 2, 2), P("cylinder", "#5a3418", 0, 4, 0, 2, 8, 2) } },
                new() { prop_name = "torta", prop_use = "hold", parts = new() { P("cylinder", "#f4b6c8", 0, 4, 0, 20, 8, 20), P("cylinder", "#ffffff", 0, 8.5f, 0, 20, 1, 20), P("cylinder", "#66aaff", 0, 10.5f, 0, 1, 4, 1), P("cone", "#ffcc33", 0, 14, 0, 1.5f, 4, 1.5f) } },
                new() { prop_name = "alma", prop_use = "eat", parts = new() { P("sphere", "#e03030", 0, 5, 0, 10, 10, 10), P("cylinder", "#5a3418", 0, 10.5f, 0, 1, 3, 1) } },
                new() { prop_name = "gördeszka", prop_use = "ride", parts = new() { P("box", "#2f7de1", 0, 5, 0, 14, 1.5f, 44), P("cylinder", "#333333", 0, 2, 14, 4, 13, 4, 0, 0, 90), P("cylinder", "#333333", 0, 2, -14, 4, 13, 4, 0, 0, 90) } },
                new() { prop_name = "szék", prop_use = "sit", parts = new() { P("box", "#c9782f", 0, 14, 0, 26, 3, 26), P("cylinder", "#8a5a2b", 0, 6.5f, 0, 8, 13, 8), P("box", "#c9782f", 0, 22, -12, 26, 16, 2) } },
            };
            // amit az agy a próbán összerakott (ha van ilyen fájl)
            if (File.Exists("TestShots/targyak.json")) cases.AddRange(JsonUtility.FromJson<Made>(File.ReadAllText("TestShots/targyak.json")).list);
            foreach (var a in cases)
            {
                lumi.Place(new Vector3(0, 0, -0.85f));
                yield return lumi.Face(lumi.user.position);
                yield return props.Conjure(a.prop_name, a.prop_use, a.parts);
                Assert.IsTrue(props.Has);
                if (a.prop_use is "ride" or "sit")
                {
                    brain.StartCoroutine(props.Act(_ => null));
                    yield return new WaitForSeconds(2.2f);
                    Assert.IsTrue(props.Mounted, a.prop_name);
                    Assert.Greater(lumi.Lift, 0.03f);
                    Assert.Less(lumi.Lift, 0.35f);
                }
                else yield return new WaitForSeconds(0.8f);
                foreach (int side in new[] { 1, -1 })
                    if ((side > 0 ? lumi.HandR : lumi.HandL) is Vector3 want)
                        Assert.Less(Vector3.Distance(lumi.HandAt(side), lumi.transform.TransformPoint(want)), 0.035f, a.prop_name + ": nem éri el a keze");
                var p = lumi.transform.position - Vector3.up * lumi.Lift;
                Shot("t_" + a.prop_name, p + new Vector3(0.5f, 0.75f, -1.3f), p + Vector3.up * 0.3f);
                brain.StopAllCoroutines();
                lumi.Interrupt();
            }
            yield return props.PutAway();
            Assert.IsFalse(props.Has);
            Assert.AreEqual(0, lumi.Lift, 0.001f);
        }

        /// Bármelyik tartás váltja a másikat, a kézfej nem ugorhat nagyot, és nem kerülhet a testébe.
        [UnityTest]
        public IEnumerator KezeNemUgrik()
        {
            lumi.tablet.user = lumi.user;
            lumi.Place(new Vector3(0, 0, -0.85f));
            yield return lumi.Face(lumi.user.position);
            yield return new WaitForSeconds(1);
            Vector3 wasR = default, wasL = default;
            float jump = 0;
            IEnumerator Watch(float seconds)
            {
                for (float end = Time.time + seconds; Time.time < end;)
                {
                    yield return null;        // a WaitForEndOfFrame batchmode-ban sosem tér vissza
                    Vector3 r = lumi.transform.InverseTransformPoint(lumi.HandAt(1)), l = lumi.transform.InverseTransformPoint(lumi.HandAt(-1));
                    float dt = Mathf.Max(Time.deltaTime, 0.005f);
                    if (wasR != default) jump = Mathf.Max(jump, (r - wasR).magnitude / dt, (l - wasL).magnitude / dt);
                    wasR = r;
                    wasL = l;
                }
            }
            yield return Watch(0.3f);
            lumi.Thinking = true;
            yield return Watch(1);
            Shot("k_gondolkodik", lumi.transform.position + new Vector3(0.3f, 0.6f, -1.3f), lumi.transform.position + Vector3.up * 0.25f);
            lumi.Thinking = false;
            lumi.tablet.ShowText("Szia!");
            yield return Watch(0.25f);
            yield return Watch(1.2f);
            Shot("k_tablet", lumi.transform.position + new Vector3(0.3f, 0.9f, -1.2f), lumi.transform.position + Vector3.up * 0.25f);
            lumi.Interrupt();
            lumi.Thinking = true;
            yield return Watch(0.4f);
            lumi.Interrupt();
            lumi.StartCoroutine(lumi.PointAt(lumi.transform.position + new Vector3(0.8f, 0.2f, -1)));
            yield return Watch(1.2f);
            Shot("k_mutat", lumi.transform.position + new Vector3(0.3f, 0.6f, -1.3f), lumi.transform.position + Vector3.up * 0.25f);
            yield return Watch(1.5f);
            Debug.Log($"KEZ legnagyobb sebesség {jump:F2} m/s");
            Assert.Less(jump, 3f, "ugrik a keze");
        }

        [UnityTest]
        public IEnumerator LabdaASzobabanMarad()
        {
            var props = lumi.props;
            lumi.Place(new Vector3(1.6f, 0, 0));
            yield return props.Conjure("labda", "ball", null);
            foreach (var dir in new[] { Vector3.left, Vector3.right, new Vector3(-1, 0, 1) })
            {
                props.Launch(dir * 4 + Vector3.up);
                for (float end = Time.time + 3; Time.time < end;)
                {
                    var p = props.Position;
                    Assert.Less(Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)), 2.5f, "kirepült a szobából");
                    Assert.IsFalse(Mathf.Abs(p.x) < 0.6f && Mathf.Abs(p.z) < 0.4f, "átment az asztalon");
                    Assert.Greater(p.y, -0.05f, "átesett a padlón");
                    yield return null;
                }
            }
            // a felhasználó keze meglöki
            var hand = Make("kez").transform;
            hand.position = props.Position + Vector3.up * 0.6f;
            props.hands = new() { hand };
            yield return new WaitForSeconds(0.3f);
            hand.position = props.Position + new Vector3(0.1f, 0.08f, 0);
            yield return new WaitForSeconds(0.1f);
            Assert.Greater(props.Velocity.magnitude, 0.3f);
        }

        [Test]
        public void RamutatButorra()
        {
            Assert.IsTrue(room.TryGetThing("asztal", out var table));
            var eye = new Vector3(0, 1.6f, -2);
            Assert.IsTrue(room.Pointed(new Ray(eye, table.center - eye), out var name, out var at));
            Assert.AreEqual("asztal", name);
            Assert.Less((at - table.center).magnitude, table.size.magnitude);
            Assert.IsFalse(room.Pointed(new Ray(eye, Vector3.up), out name, out _));
            Assert.AreEqual("", name);
        }

        [UnityTest]
        public IEnumerator MenuEtetesItatas()
        {
            var brain = Make("agy").AddComponent<LumiBrain>();
            brain.enabled = false;
            brain.lumi = lumi;
            brain.room = room;
            brain.autonomous = false;
            double now = 1000000;
            var care = brain.care = brain.gameObject.AddComponent<LumiCare>();
            care.prefix = "teszt_";
            care.Clock = () => now;
            care.Set("etel", 1);
            care.Set("viz", 1);
            now += 2.5 * 3600;                       // két és fél óra múlva
            Assert.That(care.Food, Is.EqualTo(1 - 2.5f / 6).Within(0.01f));
            Assert.AreEqual("szomjas vagy", care.Mood);
            now += 3 * 3600;
            Assert.AreEqual("éhes és szomjas vagy", care.Mood);

            var menu = brain.gameObject.AddComponent<LumiMenu>();
            menu.head = lumi.user;
            menu.care = care;
            menu.material = lumi.props.material;
            menu.Show();
            yield return null;
            Assert.IsTrue(menu.Open);
            var panel = GameObject.Find("Menü");
            made.Add(panel);
            Shot("n_menu", lumi.user.position, panel.transform.position);
            // rámutat az Itatás gombra, és megnyomja
            var button = panel.transform.Find("Itatás").position;
            Assert.IsTrue(menu.Aim(new Ray(lumi.user.position, button - lumi.user.position), false, out _));
            Assert.IsTrue(menu.Open);
            Assert.IsTrue(menu.Aim(new Ray(lumi.user.position, button - lumi.user.position), true, out _));
            Assert.AreEqual("drink_bowl", menu.Last);
            Assert.IsFalse(menu.Open);
            Assert.IsFalse(menu.Aim(new Ray(lumi.user.position, Vector3.up), true, out _));

            lumi.Place(new Vector3(0, 0, -1));
            bool done = false;
            IEnumerator Run() { yield return brain.Do(new LumiBrain.Answer { intent = "drink_bowl" }); done = true; }
            brain.StartCoroutine(Run());
            float tongue = 0;
            bool eating = false;
            for (float end = Time.time + 20; Time.time < end && !done;)
            {
                if (lumi.In("Eat") && !eating && lumi.Tongue > 0.5f)
                {
                    eating = true;
                    var p = lumi.transform.position;
                    Shot("n_iszik", p + new Vector3(0.6f, 0.3f, -0.9f), p + Vector3.up * 0.15f);
                }
                tongue = Mathf.Max(tongue, lumi.Tongue);
                yield return null;
            }
            Assert.IsTrue(done, "nem fejezte be az ivást");
            Assert.IsTrue(eating, "nem hajolt a tál fölé");
            Assert.Greater(tongue, 0.8f, "nem lefetyelt");
            Assert.Greater(care.Water, 0.99f);
            Assert.Less(care.Food, 0.3f);
            yield return brain.Do(new LumiBrain.Answer { intent = "eat_bowl" });
            Assert.Greater(care.Food, 0.99f);
            Assert.AreEqual("", care.Mood);
            foreach (var k in new[] { "etel", "viz" }) { PlayerPrefs.DeleteKey("teszt_" + k); PlayerPrefs.DeleteKey("teszt_" + k + "_ido"); }
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator UjMozgasok()
        {
            lumi.Place(new Vector3(0, 0, -1));
            yield return lumi.Face(lumi.user.position);
            var p = lumi.transform.position;
            float standing = lumi.skin.bounds.max.y;
            foreach (var (name, seconds) in new[] { ("Shake", 1.7f), ("Wag", 2.1f), ("Happy", 2.1f), ("Sad", 3.3f), ("Curious", 2.7f),
                                                    ("Dance", 6.1f), ("Yawn", 2.7f), ("Stretch", 3f), ("Roll", 2.5f) })
            {
                lumi.StartCoroutine(lumi.Gesture(name, seconds));
                yield return new WaitForSeconds(seconds * 0.45f);
                Assert.IsTrue(lumi.In(name), name + " nem indult el");
                Shot("m_" + name, p + new Vector3(0.45f, 0.35f, -1), p + Vector3.up * 0.22f);
                yield return new WaitForSeconds(seconds * 0.55f + 0.6f);
                Assert.IsTrue(lumi.In("Idle"), name + " után nem állt vissza");
            }
            string[] poses = { "Sit", "Lie", "Beg" };
            for (int i = 0; i < 3; i++)
            {
                lumi.StartCoroutine(lumi.Pose(i + 1, 1.6f));
                yield return new WaitForSeconds(1.2f);
                Assert.IsTrue(lumi.In(poses[i]), poses[i]);
                if (i < 2) Assert.Less(lumi.skin.bounds.max.y, standing - 0.03f, poses[i] + ": nem került lejjebb");
                Shot("m_" + poses[i], p + new Vector3(0.45f, 0.35f, -1), p + Vector3.up * 0.22f);
                yield return new WaitForSeconds(1.4f);
                Assert.IsTrue(lumi.In("Idle"), poses[i] + " után nem állt fel");
            }
            // alvás: fekszik, csukott szemmel; megszólításra (megszakításra) felkel
            lumi.Asleep = true;
            lumi.StartCoroutine(lumi.Pose(2, 30));
            yield return new WaitForSeconds(1.2f);
            int blink = lumi.skin.sharedMesh.GetBlendShapeIndex("Blink");
            Assert.IsTrue(lumi.In("Lie"));
            Assert.Greater(lumi.skin.GetBlendShapeWeight(blink), 99, "alvás közben nyitva a szeme");
            Shot("m_Alszik", p + new Vector3(0.45f, 0.35f, -1), p + Vector3.up * 0.22f);
            lumi.Interrupt();
            yield return new WaitForSeconds(1.2f);
            Assert.IsFalse(lumi.Asleep);
            Assert.IsTrue(lumi.In("Idle"), "ébresztés után nem kelt fel");
        }

        [UnityTest]
        public IEnumerator BundaLeng()
        {
            lumi.Place(new Vector3(0, 0, -1));
            var fur = lumi.GetComponent<Bunda>();
            yield return new WaitForSeconds(1.5f);
            Assert.Less(fur.Sway.magnitude, 0.004f, "állva is lobog");
            var p = lumi.transform.position;
            Shot("k_puli_arc", p + new Vector3(0.05f, 0.36f, -0.6f), p + Vector3.up * 0.3f);
            lumi.GoTo(new Vector3(1.6f, 0, -1.2f));
            float most = 0;
            for (float t = 0; t < 1.6f; t += Time.deltaTime)
            {
                most = Mathf.Max(most, fur.Sway.magnitude);
                if (t > 0.5f && t - Time.deltaTime <= 0.5f)
                {
                    p = lumi.transform.position;
                    Shot("k_puli_jar", p + new Vector3(0.2f, 0.3f, -1), p + Vector3.up * 0.22f);
                }
                yield return null;
            }
            Assert.Greater(most, 0.006f, "járás közben nem leng a bunda");
            Assert.Less(Quaternion.Angle(fur.Tilt, Quaternion.identity), 25, "állva és járva alig dől");
            Assert.LessOrEqual(most, fur.limit + 1e-4f);
            while (lumi.Moving) yield return null;
            yield return new WaitForSeconds(3);
            Assert.Less(fur.Sway.magnitude, 0.004f, "megállás után nem nyugszik meg");
            // szaltó közben a teste átfordul, a zsinórok a világban lefelé lógnak
            lumi.StartCoroutine(lumi.Gesture("Flip", 1.8f));
            float turned = 0;
            bool shot = false;
            for (float t = 0; t < 2.2f; t += Time.deltaTime)
            {
                float a = Quaternion.Angle(fur.Tilt, Quaternion.identity);
                turned = Mathf.Max(turned, a);
                if (!shot && a > 120)
                {
                    shot = true;
                    p = lumi.transform.position;
                    Shot("k_puli_szalto", p + new Vector3(0.9f, 0.3f, -0.6f), p + Vector3.up * 0.25f);
                }
                yield return null;
            }
            Assert.Greater(turned, 150, "a szaltót nem érzi a bunda");
            yield return new WaitForSeconds(1.5f);
            Assert.Less(Quaternion.Angle(fur.Tilt, Quaternion.identity), 12);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator FelhasznaloElveszi()
        {
            var props = lumi.props;
            var did = new List<string>();
            props.UserDid += did.Add;
            props.surface = room.Surface;
            lumi.Place(new Vector3(0, 0, -1));
            yield return lumi.Face(lumi.user.position);
            var hand = Make("kez").transform;
            props.hands = new() { hand };
            hand.position = new Vector3(1, 1, -1);
            yield return props.Conjure("alma", "eat", new() { P("sphere", "#e03030", 0, 5, 0, 10, 10, 10) });
            // messziről csippentve nem, odanyúlva megfogja
            props.gripping[0] = true;
            yield return null;
            yield return null;
            Assert.IsFalse(props.HeldByUser);
            props.gripping[0] = false;
            hand.position = props.Position + Vector3.up * 0.05f;
            yield return null;
            Assert.IsTrue(props.InReach(0));
            props.gripping[0] = true;
            yield return null;
            yield return null;
            Assert.IsTrue(props.HeldByUser);
            // viszi magával, és új parancsnál sem veszik el tőle
            hand.position = new Vector3(0.2f, 1.2f, 0);
            lumi.Interrupt();
            yield return null;
            yield return null;
            Assert.Less(Vector3.Distance(props.Position, hand.position), 0.15f);
            yield return new WaitForSeconds(0.5f);
            // az asztalra teszi
            props.gripping[0] = false;
            yield return new WaitForSeconds(1.5f);
            Assert.AreEqual(0.74f, props.Position.y, 0.03f, "nem maradt az asztalon");
            Assert.Less(Mathf.Abs(props.Position.x), 0.6f);
            // felveszi, és visszaadja Luminak
            hand.position = props.Position + Vector3.up * 0.05f;
            yield return null;
            props.gripping[0] = true;
            yield return null;
            yield return null;
            hand.position = lumi.transform.TransformPoint(new Vector3(0, 0.25f, 0.2f));
            yield return new WaitForSeconds(0.6f);
            props.gripping[0] = false;
            yield return new WaitForSeconds(0.3f);
            CollectionAssert.AreEqual(new[] { "took", "threw", "took", "gave" }, did);
            // odakínálja: szemmagasság alatt, karnyújtásnyira lebeg
            lumi.StartCoroutine(props.Give());
            yield return new WaitForSeconds(1.3f);
            Assert.IsTrue(props.Offered);
            Assert.Less(Vector3.Distance(props.Position, lumi.user.position), 0.75f);
            // megeszi
            hand.position = props.Position + Vector3.up * 0.05f;
            yield return null;
            props.gripping[0] = true;
            yield return null;
            yield return null;
            hand.position = lumi.user.position - Vector3.up * 0.08f + Vector3.forward * 0.08f;
            yield return new WaitForSeconds(4);
            Assert.IsFalse(props.Has, "nem fogyott el");
            Assert.AreEqual("ate", did[^1]);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator TargyatHasznalEsMegszakithato()
        {
            var brain = Brain();
            lumi.Place(new Vector3(0, 0, -1.2f));
            yield return brain.Do(new LumiBrain.Answer { prop = "conjure", prop_name = "alma", prop_use = "eat",
                parts = new() { P("sphere", "#e03030", 0, 5, 0, 10, 10, 10) } });
            Assert.IsFalse(lumi.props.Has, "nem ette meg");
            brain.StartCoroutine(brain.Do(new LumiBrain.Answer { prop = "conjure", prop_name = "gitár", prop_use = "music" }));
            for (float end = Time.time + 12; !lumi.Noisy && Time.time < end;) yield return null;
            Assert.IsTrue(lumi.Noisy, "nem zenél");
            yield return new WaitForSeconds(0.5f);
            brain.StopAllCoroutines();
            lumi.Interrupt();
            Assert.IsFalse(lumi.Noisy);
            Assert.IsTrue(lumi.props.Has);
            yield return brain.Do(new LumiBrain.Answer { prop = "throw" });
            Assert.AreEqual("gitár", lumi.props.Name, "nem hozta vissza");
            yield return brain.Do(new LumiBrain.Answer { prop = "put_away" });
            Assert.IsFalse(lumi.props.Has);
        }

        [UnityTest]
        public IEnumerator BongeszoATableten()
        {
            Assert.IsTrue(LumiBrowser.Allowed("https://index.hu/belfold?a=1"));
            foreach (var bad in new[] { "http://index.hu", "https://127.0.0.1", "https://localhost", "file:///a", "", null, "https://router.lan" })
                Assert.IsFalse(LumiBrowser.Allowed(bad), bad);
            var brain = Brain();
            var web = brain.web = brain.gameObject.AddComponent<LumiBrowser>();
            lumi.tablet.user = lumi.user;
            lumi.Place(new Vector3(0, 0, -0.85f));
            yield return lumi.Face(lumi.user.position);
            Assert.IsTrue(web.Open("https://index.hu"));
            lumi.tablet.ShowWeb(web.Page);
            yield return new WaitForSeconds(1.6f);
            var p = lumi.transform.position;
            Shot("12_weboldal", lumi.user.position + Vector3.back * 0.5f, p + Vector3.up * 0.45f);
            lumi.Interrupt(true);
            yield return new WaitForSeconds(0.8f);
            Assert.AreEqual(1, lumi.tablet.Shown, 0.01f, "beszélgetéskor eltette a weboldalt");
            yield return brain.Do(new LumiBrain.Answer { intent = "wave" });
            Assert.IsFalse(web.Active, "integetéshez le kell tennie");
            Assert.AreEqual(0, lumi.tablet.Shown, 0.01f);
        }

        [Test]
        public void TabletSzovegeKifer()
        {
            var s = LumiTablet.Layout("Ez egy hosszabb mondat, amelyet több sorba kell tördelni, hogy olvasható legyen.", out var size);
            Assert.Greater(size, 0.0015f);
            Assert.LessOrEqual(s.Split('\n').Length * 7.4f * size, LumiTablet.ScreenH);
            LumiTablet.Layout("Szia!", out var big);
            Assert.Greater(big, size);
        }

        [UnityTest]
        public IEnumerator ButorEltakarja()
        {
            room.occluder = new Material(Shader.Find("Lumi/Takaras"));
            room.Build(0, Square, new() { Table, Couch });
            int Blue(float z)          // ennyi képpontban látszik Lumi
            {
                Assert.IsTrue(lumi.Place(new Vector3(0, 0, z)));
                cam.transform.position = new Vector3(0, 0.3f, -2.4f);
                cam.transform.rotation = Quaternion.identity;
                var rt = new RenderTexture(200, 200, 24);
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(200, 200, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 200, 200), 0, 0);
                cam.targetTexture = null;
                RenderTexture.active = null;
                int n = 0;
                foreach (var c in tex.GetPixels32()) if (c.b > c.r + 40) n++;
                Object.Destroy(rt);
                Object.Destroy(tex);
                return n;
            }
            yield return null;
            foreach (var m in lumi.skin.sharedMaterials) m.SetFloat("_Hologram", 1);      // kéken könnyű megszámolni
            int front = Blue(-1), behind = Blue(1.2f);
            foreach (var m in lumi.skin.sharedMaterials) m.SetFloat("_Hologram", 0);
            Assert.Greater(front, 300, "az asztal előtt látszania kell");
            Assert.Less(behind, 10, "átlátszik az asztalon");
        }

        [UnityTest]
        public IEnumerator Kepek()
        {
            lumi.Place(new Vector3(0, 0, -1.2f));
            yield return lumi.Face(lumi.user.position);
            yield return new WaitForSeconds(0.6f);
            var at = lumi.transform.position + Vector3.up * 0.24f;
            Shot("1_hologram", at + new Vector3(0.15f, 0.12f, -0.95f), at);
            lumi.StartCoroutine(lumi.Gesture("Wave", 2.6f));
            yield return new WaitForSeconds(1.1f);
            Shot("2_integet", at + new Vector3(0.35f, 0.12f, -0.9f), at);
            yield return new WaitForSeconds(1.8f);
            lumi.StartCoroutine(lumi.PointAt(Couch.center));
            yield return new WaitForSeconds(1.9f);
            Shot("3_kanapera_mutat", at + new Vector3(-0.7f, 0.2f, -0.75f), at);
            yield return new WaitForSeconds(2);
            var mat = lumi.skin.sharedMaterials;
            foreach (var m in mat) m.SetFloat("_Hologram", 0);
            yield return lumi.Face(lumi.user.position);
            lumi.Say("Szia! Őrült jó ez a szoba, körbenézek.");
            yield return new WaitForSeconds(0.5f);
            Shot("4_pluss_felirat", at + new Vector3(0, 0.15f, -1.1f), at + Vector3.up * 0.08f);
            lumi.GoTo(new Vector3(1.7f, 0, -1.2f));
            yield return new WaitForSeconds(1.3f);
            at = lumi.transform.position + Vector3.up * 0.24f;
            Shot("5_setal", at + new Vector3(0.1f, 0.12f, -1), at);
            foreach (var m in mat) m.SetFloat("_Hologram", 0);
        }

        [UnityTest]
        public IEnumerator SzemeNyitvaSzajaBeszednelMozog()
        {
            lumi.Place(new Vector3(0, 0, -1.2f));
            var s = lumi.skin;
            int blink = s.sharedMesh.GetBlendShapeIndex("Blink"), mouth = s.sharedMesh.GetBlendShapeIndex("MouthOpen");
            yield return new WaitForSeconds(1);      // az első pislogás legkorábban 2 mp-nél jön
            Assert.Less(s.GetBlendShapeWeight(blink), 1);
            Assert.Less(s.GetBlendShapeWeight(mouth), 1);
            lumi.Say("Ez egy próbamondat, amelyet Lumi elmond.");
            float max = 0, closed = 0;
            for (float end = Time.time + 8; Time.time < end;)
            {
                yield return null;
                max = Mathf.Max(max, s.GetBlendShapeWeight(mouth));
                closed = Mathf.Max(closed, s.GetBlendShapeWeight(blink));
            }
            Assert.Greater(max, 25, "nem mozog a szája");
            Assert.Greater(closed, 50, "nem pislog");
            Assert.Less(s.GetBlendShapeWeight(mouth), 3, "nyitva maradt a szája");
            // a nyelve alapból bent van, néha kilógatja, aztán visszahúzza
            int tongue = s.sharedMesh.GetBlendShapeIndex("TongueOut");
            Assert.GreaterOrEqual(tongue, 0);
            float outMax = 0, outMin = 100;
            for (float end = Time.time + 30; Time.time < end && !(outMax > 60 && outMin < 3 && s.GetBlendShapeWeight(tongue) < 3);)
            {
                yield return null;
                float w = s.GetBlendShapeWeight(tongue);
                outMax = Mathf.Max(outMax, w);
                if (outMax > 60) outMin = Mathf.Min(outMin, w);
            }
            Assert.Greater(outMax, 60, "soha nem lógatja ki a nyelvét");
            Assert.Less(outMin, 3, "kint maradt a nyelve");
        }

        static float[] Tone(float seconds, float volume)
        {
            var s = new float[(int)(seconds * SpeechGate.Rate)];
            var r = new System.Random(1);
            for (int i = 0; i < s.Length; i++) s[i] = (float)(r.NextDouble() * 2 - 1) * volume;
            return s;
        }

        [Test]
        public void SzemuvegenFutoAgyAzElso()
        {
            Assert.AreEqual(LumiHome.Local, LumiHome.Choose(2, 2));
            Assert.AreEqual(LumiHome.Pc, LumiHome.Choose(1, 2), "bejelentkezés nélkül a gép felel");
            Assert.AreEqual(LumiHome.Local, LumiHome.Choose(1, 0));
            Assert.AreEqual(LumiHome.Pc, LumiHome.Choose(0, 0));
        }

        [Test]
        public void FulKivagjaAMondatot()
        {
            var g = new SpeechGate();
            float[] Feed(params float[][] parts)
            {
                float[] got = null;
                foreach (var p in parts) got = g.Feed(p, p.Length) ?? got;
                return got;
            }
            Assert.IsNull(Feed(Tone(2, 0.003f)), "csendre is megszólalt");
            Assert.IsNull(Feed(Tone(0.06f, 0.4f), Tone(1.5f, 0.003f)), "koppanást beszédnek vett");
            var said = Feed(Tone(1.2f, 0.2f), Tone(1.5f, 0.003f));
            Assert.IsNotNull(said);
            float sec = said.Length / (float)SpeechGate.Rate;
            Assert.That(sec, Is.InRange(1.9f, 2.7f));
            Assert.AreEqual(44 + said.Length * 2, SpeechGate.ToWav(said).Length);
            Assert.IsNull(Feed(Tone(1, 0.003f)), "ugyanazt kétszer adta vissza");
        }

        [Test]
        public void NevetFelismeri()
        {
            foreach (var t in new[] { "Lumi, gyere ide!", "Szia Lümi!", "Hé, Lummi", "Szia, Numi!", "Lumikám, gyere", "Hívd ide Lumit" }) Assert.IsTrue(LumiEars.SaysName(t), t);
            foreach (var t in new[] { "Hozd ide a gumit", "Jó reggelt!", "Ez alumínium", "Milyen luminózus" }) Assert.IsFalse(LumiEars.SaysName(t), t);
        }

        /// Csak futó szerverrel: LUMI_LIVE=1
        [UnityTest]
        public IEnumerator EloHangEsHallas()
        {
            if (System.Environment.GetEnvironmentVariable("LUMI_LIVE") != "1") Assert.Ignore("nincs szerver");
            var brain = Make("agy").AddComponent<LumiBrain>();
            brain.enabled = false;
            brain.lumi = lumi;
            brain.room = room;
            lumi.Place(new Vector3(0, 0, -1.2f));
            yield return brain.Speak("Lumi, menj az asztalhoz!");
            Assert.IsNotNull(lumi.voice.clip, "nem jött hang");
            Assert.IsTrue(lumi.Talking);
            var clip = lumi.voice.clip;
            Assert.AreEqual(SpeechGate.Rate, clip.frequency);
            var data = new float[clip.samples * clip.channels];
            clip.GetData(data, 0);
            string text = null;
            yield return LumiEars.Transcribe(brain.server, SpeechGate.ToWav(data), t => text = t);
            StringAssert.Contains("asztal", text);
        }

        static float Area(List<Vector2> p)
        {
            var t = RoomShape.Triangulate(p);
            float sum = 0;
            for (int i = 0; i < t.Length; i += 3)
                sum += Mathf.Abs((p[t[i + 1]].x - p[t[i]].x) * (p[t[i + 2]].y - p[t[i]].y)
                               - (p[t[i + 1]].y - p[t[i]].y) * (p[t[i + 2]].x - p[t[i]].x)) / 2;
            return sum;
        }

        [Test]
        public void LAlakuSzobaPadloja()
        {
            var l = new List<Vector2> { new(0, 0), new(4, 0), new(4, 2), new(2, 2), new(2, 4), new(0, 4) };
            Assert.AreEqual(12, Area(l), 0.01f);
            l.Reverse();
            Assert.AreEqual(12, Area(l), 0.01f);
            Assert.IsTrue(RoomShape.Contains(l, new Vector2(1, 3)));
            Assert.IsFalse(RoomShape.Contains(l, new Vector2(3, 3)), "a beugró sarok kívül van");
            room.Build(0, l, new());
            Assert.IsTrue(NavMesh.SamplePosition(new Vector3(1, 0, 3), out _, 0.2f, NavMesh.AllAreas));
            Assert.IsFalse(NavMesh.SamplePosition(new Vector3(3, 0, 3), out _, 0.5f, NavMesh.AllAreas), "a falon túl is járható");
        }

        [Test]
        public void PadloSugar()
        {
            Assert.IsTrue(LumiPointer.HitFloor(new Ray(new Vector3(0, 1.5f, 0), new Vector3(0, -1, 1).normalized), 0, out var p));
            Assert.AreEqual(1.5f, p.z, 0.01f);
            Assert.IsFalse(LumiPointer.HitFloor(new Ray(Vector3.up, Vector3.up), 0, out _));
        }

        [Test]
        public void OsztonUresSzobabanIsErvenyes()
        {
            for (int i = 0; i < 100; i++)
            {
                var a = LumiBrain.Instinct(new(), i / 100f, i);
                Assert.IsNotEmpty(a.intent);
                Assert.IsFalse(a.intent is "go_to" or "point_at" or "look_at");
            }
        }
    }
}
