using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace Lumi
{
    /// Lumi elővarázsolt tárgya: felépíti, fogja, és a rendeltetése szerint használja. Egyszerre egy van nála.
    [DefaultExecutionOrder(50)]                    // a karok és a törzs beállítása után igazítja a tárgyat
    public class LumiProps : MonoBehaviour
    {
        public const string Uses = "hold throw ball umbrella music eat wear sit ride glow place";
        enum At { Hands, Head, Under, World, Offer, User }     // Offer: lebegve kínálja; User: a felhasználó kezében

        public LumiCharacter lumi;
        public Material material;
        public List<Transform> hands = new();      // a felhasználó csippentési pontjai (bal, jobb); ha nem látszik, kikapcsolva
        public readonly bool[] gripping = new bool[2];     // melyik kezével markol
        public Func<Vector3, float?> surface;      // a pont alatti bútor tetejének magassága
        public event Action<string> UserDid;       // took, gave, threw, caught, ate
        public bool HeldByUser => Has && at == At.User;
        public bool Offered => Has && at == At.Offer;
        readonly bool[] wasGripping = new bool[2];
        int holder;
        Vector3 gripAt, handSpeed, handWas;
        Quaternion gripTurn;
        float bittenAt, tossedAt = -9;
        public AudioSource sound;

        public string Name { get; private set; } = "";
        public string Use { get; private set; } = "";
        public bool Has => prop != null;
        public bool Mounted => Has && at == At.Under;
        public Vector3 Position => prop != null ? prop.position : transform.position;
        public Vector3 Velocity => vel;

        /// A felirat legalább ilyen magasan legyen, hogy a tárgy ne takarja.
        public float Above => !Has ? 0 : Use == "umbrella" ? 0.82f : at == At.Head ? 0.46f + size.y : lift > 0 ? 0.5f + lift * size.y : 0;

        Transform prop, top;                       // top: az esernyő nyíló ernyője
        Mesh mesh, topMesh;
        Material mine;
        Vector3 size;                              // a kész tárgy mérete méterben
        At at;
        float grow, bite = 1, open, hiding;        // hiding = 1: épp nem látszik (tablet van nála, bukfencezik, mászik)
        float lift, strum;                         // lift: felemeli megmutatni; strum: játszik a hangszeren
        Vector3 vel;
        Vector3? catching;
        Quaternion spin = Quaternion.identity;
        float radius, kickedAt;
        bool flying, bothHands;
        readonly Dictionary<Transform, Vector3> lastHand = new();
        Vector3 lastUser;
        Transform sparks;
        float spark = 1;
        AudioClip chime, thud, crunch, song;

        bool Guitar => Use == "music" && size.y > 2 * size.x;

        void Awake()
        {
            var parts = new List<PropPart>();
            for (int i = 0; i < 14; i++)
            {
                var d = (Quaternion.Euler(0, i * 137.5f, 0) * Vector3.forward + Vector3.up * (i / 7f - 1)).normalized * 50;
                parts.Add(PropMesh.Part("sphere", i % 2 == 0 ? "#fff2a8" : "#8fe6ff", d.x, d.y, d.z, 5, 5, 5));
            }
            sparks = Child("Szikrák", transform, PropMesh.Build(parts), out _);
            sparks.gameObject.SetActive(false);
        }

        Transform Child(string n, Transform parent, Mesh m, out MeshRenderer r)
        {
            var g = new GameObject(n);
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = m;
            r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return g.transform;
        }

        // ------------------------------------------------------------ beépített tárgyak
        /// Labda, esernyő és gitár: ezekhez nem kellenek alkatrészek a szervertől.
        public static List<PropPart> BuiltIn(string use)
        {
            var p = new List<PropPart>();
            void Add(string s, string c, float x, float y, float z, float sx, float sy, float sz, float rx = 0, float ry = 0, float rz = 0)
                => p.Add(PropMesh.Part(s, c, x, y, z, sx, sy, sz, rx, ry, rz));
            if (use == "ball")
            {
                Add("sphere", "#f4f4f4", 0, 8, 0, 16, 16, 16);
                Add("torus", "#e8423f", 0, 8, 0, 16.4f, 3.4f, 16.4f);
                Add("torus", "#2f7de1", 0, 8, 0, 16.4f, 3.4f, 16.4f, 90);
                Add("torus", "#f6c12c", 0, 8, 0, 16.4f, 3.4f, 16.4f, 0, 0, 90);
            }
            else if (use == "umbrella")
            {
                Add("cylinder", "#8a5a2b", 0, 30, 0, 1.2f, 60, 1.2f);
                Add("torus", "#8a5a2b", 2.2f, 0.5f, 0, 6, 1.4f, 6, 90);
                Add("dome", "#e8423f", 0, 53, 0, 46, 15, 46);                  // innentől a nyíló rész
                for (int i = 0; i < 4; i++) Add("dome", "#ffd84a", 0, 53.2f, 0, 46.6f, 15.2f, 7, 0, i * 45);
                Add("sphere", "#ffd84a", 0, 61.5f, 0, 2.6f, 2.6f, 2.6f);
            }
            else if (use == "music")                  // gitár, álló helyzetben, előlapja előre
            {
                Add("cylinder", "#a85f22", 0, 7.5f, 0, 15, 4, 15, 90);
                Add("cylinder", "#a85f22", 0, 16, 0, 11, 4, 11, 90);
                Add("cylinder", "#e9a557", 0, 7.5f, 0.2f, 13.6f, 4, 13.6f, 90);
                Add("cylinder", "#e9a557", 0, 16, 0.2f, 9.8f, 4, 9.8f, 90);
                Add("cylinder", "#2a1a10", 0, 13, 0.5f, 5, 4, 5, 90);
                Add("box", "#5a3418", 0, 30, 2, 2.4f, 24, 1.4f);
                Add("box", "#3a2010", 0, 43.5f, 1.8f, 3.8f, 5, 1.4f);
                Add("box", "#3a2010", 0, 5, 2.6f, 6, 1.2f, 1);
                for (int i = 0; i < 4; i++) Add("box", "#f5f0e0", -0.9f + i * 0.6f, 24, 3.1f, 0.2f, 38, 0.2f);
            }
            return p;
        }

        /// Ekkora lehet a legnagyobb oldala (méter).
        static (float min, float max) Limit(string use) => use switch
        {
            "eat" => (0.07f, 0.15f), "wear" => (0.12f, 0.24f), "hold" or "glow" => (0.1f, 0.36f), "throw" => (0.08f, 0.26f),
            "sit" => (0.22f, 0.5f), "ride" => (0.3f, 0.6f), "place" => (0.2f, 0.8f), "umbrella" => (0.55f, 0.7f),
            "ball" => (0.16f, 0.17f), _ => (0.2f, 0.48f)
        };

        // ------------------------------------------------------------ elővesz, eltesz
        public IEnumerator Conjure(string name, string use, List<PropPart> parts)
        {
            if (!Uses.Split(' ').Contains(use)) use = "hold";
            bool own = parts == null || parts.Count == 0;
            if (own) parts = BuiltIn(use);
            if (parts.Count == 0) yield break;
            yield return PutAway();
            Name = name;
            Use = use;
            int hinge = own && use == "umbrella" ? 2 : parts.Count;
            mesh = PropMesh.Build(parts.Take(hinge).ToList());
            var all = mesh.bounds;
            if (hinge < parts.Count) { topMesh = PropMesh.Build(parts.Skip(hinge).ToList()); all.Encapsulate(topMesh.bounds); }
            var lim = Limit(use);
            float big = Mathf.Max(all.size.x, all.size.y, all.size.z, 0.001f), scale = Mathf.Clamp(big, lim.min, lim.max) / big;
            if (use is "sit" or "ride") seat = Seat(mesh, all) * scale;
            size = all.size * scale;

            prop = new GameObject("Tárgy " + name).transform;
            var skin = Child("Forma", prop, mesh, out var r);
            mine = new Material(material);
            mine.SetFloat("_Glow", use == "glow" ? 1 : 0);
            r.sharedMaterial = mine;
            // a kész tárgy alja középen van a nullpontban
            skin.localScale = Vector3.one * scale;
            skin.localPosition = new Vector3(-all.center.x, -all.min.y, -all.center.z) * scale;
            if (topMesh != null)
            {
                top = Child("Ernyő", skin, topMesh, out var r2);
                r2.sharedMaterial = mine;
            }
            radius = Mathf.Max(0.04f, Mathf.Min(size.y, Mathf.Max(size.x, size.z)) / 2);
            bothHands = use is "ball" or "throw" or "eat" || size.y < 2.2f * Mathf.Max(size.x, size.z);
            at = use switch { "wear" => At.Head, "sit" or "ride" or "place" => At.World, _ => At.Hands };
            if (at == At.World) prop.SetPositionAndRotation(Spot(0.22f + Mathf.Max(size.x, size.z) / 2, use == "place"), transform.rotation);
            grow = open = lift = strum = hiding = 0;
            bite = 1;
            vel = Vector3.zero;
            spin = Quaternion.identity;
            catching = null;
            flying = false;
            Follow();
            Sparkle();
            chime = chime != null ? chime : PropSound.Chime();
            Play(chime, 0.5f);
            for (; grow < 1; grow = Mathf.Min(1, grow + Time.deltaTime / 0.6f)) yield return null;
            Debug.Log($"LUMI_TARGY {name} ({use}) {parts.Count} alkatrész, méret {size}");
        }

        float seat;

        /// Milyen magasan van a tárgy közepén az ülőfelület: ide kerül Lumi talpa.
        static float Seat(Mesh m, Bounds b)
        {
            float best = 0;                        // a középpont fölötti vízszintes lapok közül a legfelső
            var vs = m.vertices;
            var ns = m.normals;
            var t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                if (ns[t[i]].y < 0.9f) continue;
                Vector3 a = vs[t[i]], c = vs[t[i + 1]], d = vs[t[i + 2]];
                if (Mathf.Min(a.x, c.x, d.x) <= b.center.x + 0.01f && Mathf.Max(a.x, c.x, d.x) >= b.center.x - 0.01f
                    && Mathf.Min(a.z, c.z, d.z) <= b.center.z + 0.01f && Mathf.Max(a.z, c.z, d.z) >= b.center.z - 0.01f)
                    best = Mathf.Max(best, a.y - b.min.y);
            }
            return best > 0.02f ? best : b.size.y;
        }

        /// Szabad hely: nagy tárgynak Lumi mellett, hogy ne takarja el; amire ráül, annak előtte.
        Vector3 Spot(float far, bool beside)
        {
            Vector3 best = transform.position;
            float most = -1;
            foreach (float turn in beside ? new[] { -80f, 80, -115, 115 } : new[] { 0f, -60, 60 })
            {
                var p = Toward(far, turn);
                float room = Flat(p - transform.position).magnitude;
                if (room > most + 0.05f) { most = room; best = p; }
            }
            return best;
        }

        /// Arra a megadott távolságig; fal vagy bútor előtt megáll.
        Vector3 Toward(float far, float turn)
        {
            var from = transform.position;
            var to = from + Quaternion.Euler(0, turn, 0) * transform.forward * far;
            if (!lumi.OnTop && NavMesh.SamplePosition(from, out var a, 0.5f, NavMesh.AllAreas)
                && NavMesh.Raycast(a.position, to, out var hit, NavMesh.AllAreas)) return hit.position;
            return to;
        }

        public IEnumerator PutAway()
        {
            if (prop == null) yield break;
            Dismount();
            Quiet();
            Sparkle();
            var p = prop;
            for (; grow > 0 && prop == p; grow -= Time.deltaTime / 0.25f) yield return null;
            Clear();
        }

        void Clear()
        {
            if (prop != null) Destroy(prop.gameObject);
            foreach (var o in new UnityEngine.Object[] { mesh, topMesh, mine }) if (o != null) Destroy(o);
            prop = top = null;
            mesh = topMesh = null;
            Name = Use = "";
            lift = strum = 0;
            lumi.HandL = lumi.HandR = null;
        }

        void OnDestroy()
        {
            if (prop != null) Destroy(prop.gameObject);
            foreach (var o in new UnityEngine.Object[] { mesh, topMesh, mine, song, chime, thud, crunch }) if (o != null) Destroy(o);
        }

        /// Új parancs jött: abbahagyja a használatot, de a tárgy nála marad.
        public void Calm()
        {
            Quiet();
            strum = lift = 0;
            catching = null;
            lumi.HandL = lumi.HandR = null;
            if (Mounted) { if (Use == "sit") Dismount(); }
            else lumi.Lift = 0;                   // ha ugrás közben szakadt félbe
            if (Has) grow = 1;
            if (Offered) { at = At.World; flying = true; vel = Vector3.zero; }
        }

        void Quiet()
        {
            lumi.Noisy = false;
            if (song == null) return;
            sound.Stop();
            sound.clip = null;
            Destroy(song);
            song = null;
        }

        void Play(AudioClip c, float volume) { if (sound != null) sound.PlayOneShot(c, volume); }

        void Sparkle() { spark = 0; sparks.gameObject.SetActive(true); }

        /// Leszáll; amin ült, ott marad a padlón.
        public void Dismount()
        {
            if (!Mounted) return;
            at = At.World;
            prop.position = transform.position - Vector3.up * lumi.Lift;
            lumi.Lift = 0;
        }

        // ------------------------------------------------------------ használat
        /// goTo: odasétál a padlón egy ponthoz.
        public IEnumerator Act(Func<Vector3, IEnumerator> goTo)
        {
            if (!Has || HeldByUser) yield break;
            switch (Use)
            {
                case "ball": yield return PlayBall(goTo); break;
                case "throw": yield return Throw(goTo); break;
                case "umbrella":
                    yield return Roam(goTo, 1.2f);
                    yield return lumi.Face(lumi.user.position);
                    break;
                case "music": yield return Music(); break;
                case "eat": yield return Eat(); break;
                case "sit":
                case "ride":
                    if (!Mounted)
                    {
                        if (Flat(Position - transform.position).magnitude > 0.65f) yield return goTo(Position);
                        yield return Mount();
                    }
                    if (Use == "ride") yield return Roam(goTo, 1.6f);
                    yield return lumi.Face(lumi.user.position);
                    yield return new WaitForSeconds(Use == "sit" ? 6 : 1);
                    break;
                case "wear":
                    yield return lumi.Face(lumi.user.position);
                    for (float end = Time.time + 1.8f; Time.time < end;)
                    {
                        if (at != At.Head) break;
                        // megigazítja a fején
                        float s = 0.012f * Mathf.Sin(Time.time * 14);
                        lumi.HandL = new Vector3(-0.1f, 0.42f + s, 0.05f);
                        lumi.HandR = new Vector3(0.1f, 0.42f - s, 0.05f);
                        yield return null;
                    }
                    lumi.HandL = lumi.HandR = null;
                    break;
                case "place":
                    yield return lumi.PointAt(Position + Vector3.up * size.y * 0.6f);
                    yield return lumi.Face(lumi.user.position);
                    break;
                default:
                    // büszkén felemeli, és körbefordul vele
                    yield return lumi.Face(lumi.user.position);
                    for (lift = 0; lift < 1; lift += Time.deltaTime / 0.5f) yield return null;
                    float yaw = transform.eulerAngles.y;
                    for (float s = 0; s < 1; s += Time.deltaTime / 1.8f)
                    {
                        transform.rotation = Quaternion.Euler(0, yaw + 360 * Mathf.SmoothStep(0, 1, s), 0);
                        yield return null;
                    }
                    for (; lift > 0; lift -= Time.deltaTime / 0.5f) yield return null;
                    lift = 0;
                    break;
            }
        }

        IEnumerator Roam(Func<Vector3, IEnumerator> goTo, float far)
        {
            for (int i = 0; i < 3 && Has; i++)
            {
                var r = UnityEngine.Random.insideUnitCircle.normalized * far;
                yield return goTo(transform.position + new Vector3(r.x, 0, r.y));
            }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        IEnumerator Mount()
        {
            yield return lumi.Face(Position);
            var from = transform.position;
            var turn = transform.rotation;
            for (float s = 0; s < 1; s += Time.deltaTime / 0.6f)
            {
                lumi.Move(Vector3.Lerp(from, Position, s) - transform.position);
                lumi.Lift = seat * Mathf.SmoothStep(0, 1, s) + 0.16f * Mathf.Sin(s * Mathf.PI);
                transform.rotation = Quaternion.Slerp(turn, prop.rotation, s);
                yield return null;
            }
            at = At.Under;
            lumi.Lift = seat;
        }

        IEnumerator Music()
        {
            yield return lumi.Face(lumi.user.position);
            Quiet();
            song = Guitar ? PropSound.Guitar() : PropSound.Drums();
            float length = song.length;
            sound.clip = song;
            sound.volume = 0.6f;
            sound.Play();
            lumi.Noisy = true;                    // a saját zenéjét ne vegye beszédnek
            float yaw = transform.eulerAngles.y;
            for (float start = Time.time; Time.time < start + length && Has;)
            {
                strum = Mathf.MoveTowards(strum, 1, 3 * Time.deltaTime);
                transform.rotation = Quaternion.Euler(0, yaw + 12 * Mathf.Sin((Time.time - start) * Mathf.PI / (2 * PropSound.Beat)), 0);
                yield return null;
            }
            strum = 0;
            Quiet();
            sound.volume = 1;
        }

        IEnumerator Eat()
        {
            yield return lumi.Face(lumi.user.position);
            crunch = crunch != null ? crunch : PropSound.Thud(150, 0.8f);
            for (int i = 0; i < 4; i++)
            {
                for (lift = 0; lift < 1; lift += Time.deltaTime / 0.35f) yield return null;
                lift = 1;
                Play(crunch, 0.5f);
                lumi.Munch(0.7f);
                bite -= 0.22f;
                yield return new WaitForSeconds(0.75f);
                for (; lift > 0; lift -= Time.deltaTime / 0.35f) yield return null;
                lift = 0;
            }
            Sparkle();
            Clear();
        }

        // ------------------------------------------------------------ a felhasználó kezében
        /// Odakínálja: a tárgy a felhasználó elé lebeg, és ott várja, hogy megfogja.
        public IEnumerator Give()
        {
            if (!Has || HeldByUser) yield break;
            Dismount();
            catching = null;
            flying = false;
            lift = 0;
            at = At.Offer;
            Sparkle();
            var fwd = Flat(lumi.user.forward).normalized;
            var from = prop.position;
            for (float start = Time.time; at == At.Offer && Time.time - start < 20;)
            {
                var to = lumi.user.position + fwd * 0.42f + Vector3.down * (0.38f + size.y / 2 - 0.015f * Mathf.Sin(Time.time * 2));
                prop.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0, 1, Time.time - start));
                prop.Rotate(0, 25 * Time.deltaTime, 0, Space.World);
                yield return null;
            }
            if (at == At.Offer) { at = At.World; flying = true; vel = Vector3.zero; }     // nem kellett: leteszi
        }

        Bounds Box()
        {
            var b = new Bounds(prop.position + Vector3.up * size.y / 2, Vector3.zero);
            foreach (var r in prop.GetComponentsInChildren<MeshRenderer>()) b.Encapsulate(r.bounds);
            return b;
        }

        /// Elérhető-e a tárgy ezzel a kézzel (ilyenkor a csippentés nem Lumit küldi valahová).
        public bool InReach(int hand) => HeldByUser && holder == hand
            || Has && grow >= 1 && hiding < 0.5f && Seen(hand) && Mathf.Sqrt(Box().SqrDistance(hands[hand].position)) < 0.07f;

        bool Seen(int hand) => hand < hands.Count && hands[hand] != null && hands[hand].gameObject.activeInHierarchy;

        void UserHands(float dt)
        {
            for (int i = 0; i < 2; i++)
            {
                bool grip = Seen(i) && gripping[i];
                if (grip && !wasGripping[i] && !HeldByUser && InReach(i)) Take(i);
                wasGripping[i] = grip;
            }
            if (!HeldByUser) return;
            if (!Seen(holder)) { if (Time.time - seenAt > 0.6f) Release(Vector3.zero); return; }     // rövid kiesésnél nem ejti el
            seenAt = Time.time;
            var h = hands[holder];
            if (dt > 0) handSpeed = Vector3.Lerp(handSpeed, (h.position - handWas) / dt, 1 - Mathf.Exp(-18 * dt));
            handWas = h.position;
            if (!gripping[holder]) { Release(handSpeed); return; }
            prop.SetPositionAndRotation(h.TransformPoint(gripAt), h.rotation * gripTurn);
            // a szájához emelt ételt ő eszi meg
            var mouth = lumi.user.position - lumi.user.up * 0.08f + lumi.user.forward * 0.06f;
            if (Use != "eat" || Time.time - bittenAt < 0.8f || (Box().center - mouth).magnitude > 0.16f) return;
            bittenAt = Time.time;
            crunch = crunch != null ? crunch : PropSound.Thud(150, 0.8f);
            Play(crunch, 0.6f);
            bite -= 0.25f;
            if (bite > 0.15f) return;
            Sparkle();
            Clear();
            UserDid?.Invoke("ate");
        }
        float seenAt;

        void Take(int hand)
        {
            Dismount();
            Quiet();
            holder = hand;
            at = At.User;
            flying = false;
            catching = null;
            lift = strum = 0;
            var h = hands[hand];
            // ha csak a közelében csippentett, a kezébe ugrik
            prop.position += h.position - Box().ClosestPoint(h.position);
            gripAt = h.InverseTransformPoint(prop.position);
            gripTurn = Quaternion.Inverse(h.rotation) * prop.rotation;
            handWas = h.position;
            handSpeed = Vector3.zero;
            seenAt = Time.time;
            UserDid?.Invoke("took");
        }

        void Release(Vector3 speed)
        {
            var rel = transform.InverseTransformPoint(Box().center);
            bool near = new Vector2(rel.x, rel.z).magnitude < 0.33f + size.x / 2 && rel.y > -0.1f && rel.y < 0.75f;
            at = At.World;
            floor = transform.position.y - lumi.Lift;
            if (near && speed.magnitude < 0.9f && Use is not ("sit" or "ride" or "place"))
            {
                at = Use == "wear" ? At.Head : At.Hands;
                UserDid?.Invoke("gave");
                return;
            }
            prop.rotation = Quaternion.Euler(0, prop.eulerAngles.y, 0);
            flying = true;
            vel = Vector3.ClampMagnitude(speed * 1.1f, 5);
            kickedAt = tossedAt = Time.time;
            UserDid?.Invoke("threw");
        }

        // ------------------------------------------------------------ labda és dobás
        /// Elrúgja vagy eldobja a tárgyat a megadott sebességgel.
        public void Launch(Vector3 velocity)
        {
            if (!Has || HeldByUser) return;
            at = At.World;
            flying = true;
            vel = velocity;
            kickedAt = Time.time;
            thud = thud != null ? thud : PropSound.Thud(120, 0.15f);
            Play(thud, 0.6f);
        }

        IEnumerator Toss(Vector3 velocity)
        {
            for (lift = 0; lift < 1; lift += Time.deltaTime / 0.4f) yield return null;
            Launch(velocity);
            lift = 0;
        }

        IEnumerator Settle(float timeout)
        {
            for (float end = Time.time + timeout; flying && Time.time < end;) yield return null;
        }

        Vector3 ToUser()
        {
            var d = Flat(lumi.user.position - transform.position);
            return d.sqrMagnitude < 0.01f ? transform.forward : d.normalized;
        }

        /// Néhányszor a felhasználó felé rúgja; amit visszakap, azt is megkergeti.
        IEnumerator PlayBall(Func<Vector3, IEnumerator> goTo)
        {
            yield return lumi.Face(lumi.user.position);
            if (at == At.Hands) { yield return Toss(ToUser() * 1.1f + Vector3.up * 1.5f); yield return Settle(6); }
            for (int round = 0; round < 5 && Has && !HeldByUser; round++)
            {
                // a labda mögé kerül, hogy a felhasználó felé rúghassa
                yield return goTo(Position + Flat(Position - lumi.user.position).normalized * 0.22f);
                if (!Has || HeldByUser) yield break;
                yield return lumi.Face(Position);
                if (Flat(Position - transform.position).magnitude > 0.75f) { if (round > 1) break; continue; }
                yield return lumi.Hop();
                if (!Has || HeldByUser) yield break;
                Launch(ToUser() * UnityEngine.Random.Range(1.3f, 1.9f) + Vector3.up * UnityEngine.Random.Range(0.7f, 1.6f));
                yield return new WaitForSeconds(0.5f);
                yield return Settle(8);
                yield return new WaitForSeconds(1.2f);          // ideje van visszarúgni
                yield return Settle(6);
            }
            yield return lumi.Face(lumi.user.position);
        }

        /// Bármit el tud dobni, ami a kezében van, aztán visszahozza.
        public IEnumerator Throw(Func<Vector3, IEnumerator> goTo)
        {
            if (!Has || HeldByUser) yield break;
            if (at != At.Hands) yield return Fetch(goTo);
            var side = Quaternion.Euler(0, UnityEngine.Random.value < 0.5f ? 55 : -55, 0) * ToUser();
            yield return lumi.Face(transform.position + side);
            yield return Toss(side * 1.7f + Vector3.up * 2);
            yield return Settle(6);
            yield return Fetch(goTo);
            yield return lumi.Face(lumi.user.position);
        }

        public IEnumerator Retrieve(Func<Vector3, IEnumerator> goTo) { if (Has && !HeldByUser) yield return Fetch(goTo); }

        IEnumerator Fetch(Func<Vector3, IEnumerator> goTo)
        {
            Dismount();
            yield return goTo(Position);
            if (!Has || HeldByUser) yield break;
            yield return lumi.Face(Position);
            flying = false;
            at = At.Hands;
            // odarepül a kezébe, nem ugrik
            var from = prop.position;
            for (float s = 0; s < 1; s += Time.deltaTime / 0.4f)
            {
                if (at != At.Hands) break;         // közben elvették tőle
                catching = Vector3.Lerp(from, transform.TransformPoint(Center), s);
                yield return null;
            }
            catching = null;
        }

        void Fly(float dt)
        {
            Touch(dt);
            if (!flying) return;
            var p = prop.position;
            // ha a felhasználó felé dobja, elkapja
            if (Time.time - tossedAt < 2 && Time.time - tossedAt > 0.12f && Use is not ("sit" or "ride" or "place")
                && (p + Vector3.up * radius - transform.TransformPoint(new Vector3(0, 0.25f, 0.08f))).magnitude < 0.2f + radius)
            {
                tossedAt = -9;
                flying = false;
                at = Use == "wear" ? At.Head : At.Hands;
                UserDid?.Invoke("caught");
                return;
            }
            vel.y -= 5.5f * dt;                    // kicsit lassabb, mint a valódi: jobban követhető
            var next = p + vel * dt;
            float floorY = p.y;
            // bútor fölött annak a teteje a padló
            if (surface?.Invoke(p) is float desk && p.y > desk - 0.04f) floorY = desk;
            // a járható padlóhoz legközelebbi pont; a labda fölötte repül
            else if (NavMesh.SamplePosition(new Vector3(p.x, floor, p.z), out var here, 2.5f, NavMesh.AllAreas))
            {
                floor = floorY = here.position.y;
                var off = Flat(here.position - p);
                // a szélső sávból (pl. az asztal pereméről leesve) finoman a járható részre sodródik
                if (off.magnitude > 0.03f) next += Vector3.ClampMagnitude(off, 1.2f * dt);
                // a falról és a bútorokról visszapattan
                else if (NavMesh.Raycast(here.position, new Vector3(next.x, floorY, next.z), out var hit, NavMesh.AllAreas))
                {
                    var n = Flat(hit.normal);
                    if (n.sqrMagnitude > 0.01f && Vector3.Dot(Flat(vel), n) < 0)
                    {
                        var flat = Vector3.Reflect(Flat(vel), n.normalized) * 0.65f;
                        vel = new Vector3(flat.x, vel.y, flat.z);
                    }
                    next = new Vector3(hit.position.x, next.y, hit.position.z);
                }
            }
            if (next.y <= floorY)
            {
                next.y = floorY;
                if (vel.y < -0.45f)
                {
                    if (vel.y < -0.9f && thud != null) Play(thud, Mathf.Clamp01(-vel.y / 5));
                    vel.y *= -(Use == "ball" ? 0.68f : 0.35f);
                }
                else vel.y = 0;
                float slow = Mathf.Exp(-(Use == "ball" ? 0.9f : 4) * dt);
                vel.x *= slow;
                vel.z *= slow;
            }
            prop.position = next;
            var roll = new Vector3(vel.z, 0, -vel.x);
            if (Use == "ball" && roll.sqrMagnitude > 1e-6f)
                spin = Quaternion.AngleAxis(roll.magnitude / radius * Mathf.Rad2Deg * dt, roll.normalized) * spin;
            if (vel.magnitude < 0.09f && next.y - floorY < 0.01f) { vel = Vector3.zero; flying = false; }
        }
        float floor;

        /// A felhasználó keze vagy lába meglöki a labdát.
        void Touch(float dt)
        {
            var c = prop.position + Vector3.up * radius;
            foreach (var h in hands)
            {
                if (h == null || !h.gameObject.activeInHierarchy) { if (h != null) lastHand.Remove(h); continue; }
                bool known = lastHand.TryGetValue(h, out var was);
                lastHand[h] = h.position;
                if (!known || dt <= 0 || Time.time - kickedAt < 0.25f || (h.position - c).magnitude > radius + 0.1f) continue;
                var v = Vector3.ClampMagnitude((h.position - was) / dt, 3.5f);
                var push = (c - h.position).normalized;
                Launch(Vector3.ClampMagnitude(v * 1.1f + push * 0.7f + Vector3.up * 0.6f, 4));
                return;
            }
            var u = lumi.user.position;
            var uv = dt > 0 ? Flat(u - lastUser) / dt : Vector3.zero;
            lastUser = u;
            var d = Flat(c - u);
            if (u.y - c.y < 0.7f || prop.position.y - floor > 0.4f || d.magnitude > radius + 0.2f || Time.time - kickedAt < 0.5f) return;
            Launch(Vector3.ClampMagnitude(d.normalized * 1.3f + uv, 2.6f) + Vector3.up * 0.8f);
        }

        // ------------------------------------------------------------ hol van, hogyan fogja
        void Update()
        {
            if (spark < 1)
            {
                spark += Time.deltaTime / 0.7f;
                sparks.position = prop != null && at != At.Hands ? prop.position + Vector3.up * size.y / 2
                                                                 : transform.TransformPoint(new Vector3(0, 0.22f, 0.2f));
                sparks.localScale = Vector3.one * (0.5f * Mathf.Sqrt(Mathf.Clamp01(spark)));
                sparks.Rotate(0, 120 * Time.deltaTime, 0);
                if (spark >= 1) sparks.gameObject.SetActive(false);
            }
            if (prop == null) return;
            UserHands(Time.deltaTime);
            if (prop == null) return;
            if (at is At.Hands or At.Head or At.Under) floor = transform.position.y - lumi.Lift;
            else if (at == At.World && (flying || Use == "ball")) Fly(Mathf.Min(Time.deltaTime, 0.05f));
            open = Mathf.MoveTowards(open, grow >= 1 ? 1 : 0, Time.deltaTime / 0.5f);
            Grip();
        }

        /// Merre nyúljon a két kar (Lumihoz képest).
        void Grip()
        {
            if (Use == "wear") return;
            lumi.HandL = lumi.HandR = null;
            if (at != At.Hands || hiding > 0.5f) return;
            if (Use == "umbrella") { lumi.HandL = new Vector3(-0.17f, 0.2f, 0.12f); return; }
            if (Use == "music")
            {
                float s = strum * Mathf.Sin(Time.time * Mathf.PI / PropSound.Beat) * 0.03f;
                if (Guitar)
                {
                    lumi.HandR = new Vector3(0.05f, 0.185f + s, 0.19f);
                    lumi.HandL = transform.InverseTransformPoint(prop.TransformPoint(new Vector3(0, 0.3f, 0.02f)));
                    return;
                }
                float y = Center.y + size.y / 2 + 0.035f;         // a két kezével felváltva üti
                lumi.HandR = new Vector3(0.065f, y + s, 0.16f);
                lumi.HandL = new Vector3(-0.065f, y - s, 0.16f);
                return;
            }
            var c = Center;
            if (!bothHands) { lumi.HandR = c; return; }
            // két oldalról fogja; felemelve alulról tartja
            float w = Mathf.Clamp(size.x / 2, 0.035f, 0.13f), up = Use == "eat" ? 0 : Mathf.SmoothStep(0, 1, lift);
            c += Vector3.down * (size.y / 2 * up) + Vector3.back * (Mathf.Min(size.z / 2, 0.06f) * (1 - up));
            lumi.HandL = c + Vector3.left * w;
            lumi.HandR = c + Vector3.right * w;
        }

        /// A kézben tartott tárgy közepe, illetve fogási pontja.
        Vector3 Center
        {
            get
            {
                float l = Mathf.SmoothStep(0, 1, lift);
                if (!bothHands) return Vector3.Lerp(new(0.18f, 0.2f, 0.13f), new(0.16f, 0.4f, 0.09f), l);
                float y = Use == "music" ? Mathf.Max(0.02f, 0.2f - size.y) + size.y / 2 : 0.2f;
                var low = new Vector3(0, y, 0.115f + size.z / 2);
                return Vector3.Lerp(low, Use == "eat" ? new Vector3(0, 0.27f, 0.11f + size.z / 2) : new Vector3(0, 0.46f + size.y / 2, 0.05f), l);
            }
        }

        void Follow()
        {
            if (prop == null) return;
            bool hide = at == At.Hands && (lumi.Climbing || lumi.Rolling || lumi.tablet != null && lumi.tablet.Visible);
            hiding = Mathf.MoveTowards(hiding, hide ? 1 : 0, Time.deltaTime / 0.25f);
            float pop = grow < 1 ? Mathf.Max(0, 1.15f * Mathf.Sin(grow * Mathf.PI * 0.67f)) : 1;     // kicsit túllendül, mint a buborék
            prop.localScale = Vector3.one * Mathf.Max(0.001f, pop * (1 - hiding) * Mathf.Max(0.1f, bite));
            if (top != null)
            {
                float o = Mathf.Lerp(0.14f, 1, Mathf.SmoothStep(0, 1, open)), h = Mathf.Lerp(1.6f, 1, o);
                top.localScale = new Vector3(o, h, o);
                top.localPosition = new Vector3(0, 0.6f * (1 - h), 0);        // a csúcsa a helyén marad
            }
            switch (at)
            {
                case At.Head:
                    lumi.HeadTop(out var hp, out var hr);
                    prop.SetPositionAndRotation(hp + hr * Vector3.down * Mathf.Min(0.035f, size.y * 0.25f), hr);
                    break;
                case At.Under:
                    prop.SetPositionAndRotation(transform.position - Vector3.up * lumi.Lift, transform.rotation);
                    break;
                case At.Hands when catching is Vector3 c:
                    prop.position = c - Vector3.up * size.y / 2;
                    break;
                case At.Hands when Use == "umbrella":
                    prop.SetPositionAndRotation(transform.TransformPoint(new Vector3(-0.18f, 0.11f, 0.12f)),
                        transform.rotation * Quaternion.Euler(-8, 0, -8));
                    break;
                case At.Hands when Guitar:
                    // a hangszer teste a hasánál, a nyaka a bal keze felé
                    prop.SetPositionAndRotation(transform.TransformPoint(new Vector3(0.12f, 0.11f, 0.135f)),
                        transform.rotation * Quaternion.Euler(0, 0, 62));
                    break;
                case At.Hands:
                    prop.SetPositionAndRotation(transform.TransformPoint(Center)
                        - Vector3.up * (size.y * prop.localScale.x * (bothHands ? 0.5f : 0.3f)), transform.rotation);
                    break;
            }
            if (Use == "ball")                     // a saját középpontja körül gurul
                prop.GetChild(0).SetLocalPositionAndRotation(Vector3.up * radius + spin * (Vector3.down * radius), spin);
        }

        void LateUpdate() => Follow();
    }
}
