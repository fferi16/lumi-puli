using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Lumi
{
    /// Lumi döntései. A PC-s agy szándékot választ, a mozgást a LumiCharacter végzi.
    /// Ha a szerver nem elérhető, saját egyszerű viselkedéssel él tovább.
    public class LumiBrain : MonoBehaviour
    {
        [Serializable]
        class Ask { public string said; public bool unsure; public List<string> objects; public List<string> recent;
                    public List<string> near; public string place; public string image; public string shown; public string page;
                    public string prop, pointing, mood; }

        [Serializable]
        class Line { public string text; }

        [Serializable]
        public class Answer { public string intent = "", target = "", speech = "", tablet = "", picture = "", title = "", web = "", arg = "",
                                prop = "", prop_name = "", prop_use = ""; public List<PropPart> parts = new(); }

        public LumiCharacter lumi;
        public LumiRoom room;
        public LumiCamera photo;
        public LumiBrowser web;
        LumiProps Props => lumi.props;
        bool Browsing => web != null && web.Active;
        public string server = "http://127.0.0.1:8790";
        public Vector2 idleSeconds = new(7, 16);
        public bool autonomous = true;

        readonly List<string> recent = new();
        bool placed;
        [NonSerialized] public bool Awakened;      // az agya és a hangja már elérhető
        string pending = "";                       // ezen a kérésen épp gondolkodik
        Texture2D found, onTablet;         // a neten keresett és a tableten legutóbb mutatott kép
        string shown = "";

        void Start()
        {
            room.RoomReady += OnRoom;
            if (Props != null) { Props.surface = room.Surface; Props.UserDid += OnUserDid; }
            if (room.Ready) OnRoom();
        }

        void OnDestroy() { if (room != null) room.RoomReady -= OnRoom; }

        void OnRoom()
        {
            // másik szobában újra megjelenik a felhasználó előtt; pontosításnál csak a padlóra igazodik
            if (room.Changed || !placed || !lumi.Place(lumi.transform.position))
            {
                placed = false;
                Run(Greet());
            }
        }

        void Run(IEnumerator what)
        {
            StopAllCoroutines();
            if (photo != null) photo.Cancel();
            lumi.Interrupt(Browsing);          // a nyitott weboldal beszélgetés közben is kint marad
            StartCoroutine(Chain(what));
        }

        IEnumerator Chain(IEnumerator what)
        {
            yield return what;
            while (autonomous)
            {
                yield return new WaitForSeconds(UnityEngine.Random.Range(idleSeconds.x, idleSeconds.y));
                if (Browsing && Time.time - web.LastUsed < LumiBrowser.IdleClose) continue;     // olvasás közben nem mászkál
                CloseWeb();
                if (Time.time - lastHeard > sleepAfter && !lumi.OnTop && (Props == null || !Props.Has)) { yield return Sleep(); lastHeard = Time.time; continue; }
                yield return ThinkAndDo("");
            }
        }

        Vector3 UserFloor => new(lumi.user.position.x, room.FloorY, lumi.user.position.z);

        Vector3 NearUser(float distance)
        {
            var dir = lumi.transform.position - UserFloor;
            dir.y = 0;
            return UserFloor + (dir.sqrMagnitude < 0.01f ? Vector3.forward : dir.normalized) * distance;
        }

        IEnumerator Appear()
        {
            var fwd = lumi.user.forward;
            fwd.y = 0;
            while (!lumi.Place(UserFloor + fwd.normalized * 2.2f)) yield return new WaitForSeconds(1);
            placed = true;
        }

        IEnumerator Greet()
        {
            yield return Appear();
            yield return Do(new Answer { intent = "come_to_user" });
            lumi.Thinking = true;                  // ébredezik, amíg a hangja elindul
            for (float end = Time.time + 60; !Awakened && Time.time < end;) yield return null;
            lumi.Thinking = false;
            yield return Speak("Szia! Lumi vagyok.");
            yield return lumi.Gesture("Wave", 2.6f);
        }

        /// A felhasználó rámutatott a padlóra.
        public void SendTo(Vector3 point) { CloseWeb(); if (room.Ready) Run(GoThenWave(point)); }

        IEnumerator GoThenWave(Vector3 point)
        {
            if (!placed) yield return Appear();
            yield return OnFloor(point);
            if (!lumi.GoTo(point)) { yield return Speak("Oda nem tudok eljutni."); yield break; }
            yield return lumi.WaitArrive();
            yield return lumi.Face(lumi.user.position);
            yield return lumi.Gesture("Wave", 2.6f);
            Remember("odament, ahová a felhasználó mutatott");
        }

        /// A felhasználó mondott valamit (a LumiEars hívja).
        public void Hear(string said, bool sure = true)
        {
            lastHeard = Time.time;
            if (menu != null && System.Text.RegularExpressions.Regex.IsMatch(said, @"^\W*(?:lumi\W+)?menü\w*\W*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                menu.Toggle();
                return;
            }
            if (placed) Run(ThinkAndDo(said, !sure));
        }
        float lastHeard;
        public float sleepAfter = 300;          // ennyi csend után elalszik
        public LumiMenu menu;
        public LumiCare care;
        public string Pointing = "";            // a bútor, amelyre a felhasználó épp mutat
        GameObject bowl;

        /// A menüből választott parancs.
        public void Command(string intent)
        {
            lastHeard = Time.time;
            if (!placed) return;
            string speech = intent switch { "eat_bowl" => "Hú, ennivaló!", "drink_bowl" => "De jó, víz!", "come_to_user" => "Jövök már!",
                                            "sit" => "Már ülök is!", "dance" => "Ezt nézd!", "hide" => "Elbújok, számolj tízig!",
                                            "sleep" => "Jó éjt, szundítok egyet.", _ => "" };
            Remember("a felhasználó a menüből ezt kérte: " + intent);
            Run(Do(new Answer { intent = intent, speech = speech }));
        }

        /// A felhasználó rámutatott egy bútorra, és megnyomta a ravaszt (csippentett).
        public void PointedAt(string thing)
        {
            lastHeard = Time.time;
            CloseWeb();
            if (!placed || !room.Ready) return;
            Remember("a felhasználó rámutatott erre, ezért odamentél: " + thing);
            Run(Do(new Answer { intent = "go_to", target = thing, speech = "Megyek, megnézem!" }));
        }

        /// Kap egy tál ennivalót vagy vizet, és elfogyasztja.
        IEnumerator Bowl(bool water)
        {
            if (lumi.OnTop) yield return lumi.ClimbDown(UserFloor);
            yield return Close();
            if (bowl != null) Destroy(bowl);
            var m = lumi.props != null ? lumi.props.material : null;
            var spot = lumi.transform.position + lumi.transform.forward * 0.24f;
            bowl = new GameObject(water ? "Vizes tál" : "Etetőtál");
            bowl.transform.position = spot;
            LumiShapes.Cylinder("tál", bowl.transform, new Vector3(0, 0.022f, 0), 0.06f, 0.085f, 0.044f,
                                water ? new Color(0.25f, 0.5f, 0.95f) : new Color(0.9f, 0.3f, 0.3f), m);
            var fill = LumiShapes.Cylinder("tartalom", bowl.transform, new Vector3(0, 0.04f, 0), 0.07f, 0.076f, 0.012f,
                                           water ? new Color(0.6f, 0.85f, 1f) : new Color(0.55f, 0.33f, 0.16f), m).transform;
            Destroy(bowl, 40);                   // megszakítás után se maradjon a padlón
            for (float t = 0; t < 1; t += Time.deltaTime / 0.35f)          // előpattan
            {
                bowl.transform.localScale = Vector3.one * Mathf.SmoothStep(0, 1, t);
                yield return null;
            }
            bowl.transform.localScale = Vector3.one;
            lumi.StartCoroutine(lumi.Pose(4, 5.2f));
            yield return new WaitForSeconds(0.7f);
            if (water) lumi.Lap(4.2f); else lumi.Munch(4.2f);
            for (float t = 0; t < 1; t += Time.deltaTime / 4.2f)
            {
                fill.localScale = new Vector3(1 - 0.5f * t, 1, 1 - 0.5f * t);
                fill.localPosition = new Vector3(0, 0.04f - 0.028f * t, 0);
                yield return null;
            }
            fill.gameObject.SetActive(false);
            if (care != null) care.Fed(water);
            Remember(water ? "ittál a tálból, amit a felhasználó adott" : "megetted, amit a felhasználó a tálba tett");
            yield return new WaitForSeconds(0.9f);
            yield return lumi.Face(lumi.user.position);
            lumi.Play("Wag");
            yield return Speak(water ? "Ááá, ez jólesett, köszönöm!" : "Nyami, ez finom volt, köszönöm!");
            yield return new WaitForSeconds(1.5f);
            if (bowl != null) Destroy(bowl);
        }

        /// Kimondja a szöveget a szerver magyar hangján; szerver nélkül csak feliratként jelenik meg.
        public IEnumerator Speak(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) yield break;
            AudioClip clip = null;
            using (var req = new UnityWebRequest(server + "/speak", "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Line { text = text })));
                req.downloadHandler = new DownloadHandlerAudioClip(server + "/speak", AudioType.WAV);
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 5;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success) clip = DownloadHandlerAudioClip.GetContent(req);
            }
            lumi.Say(text, clip);
        }

        /// A bútorok neve a felhasználótól mért távolság szerint, hogy több egyforma közül a közeli legyen a jó.
        List<string> Nearest(List<string> names) => names
            .Select(n => (n, d: room.TryGetThing(n, out var b) ? Vector3.Distance(b.center, lumi.user.position) : 99))
            .OrderBy(x => x.d).Select(x => $"{x.n}: {x.d:F1} m").ToList();

        IEnumerator Post(string path, Ask ask, int timeout, Action<Answer> done)
        {
            Answer a = null;
            using (var req = new UnityWebRequest(server + path, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(ask)));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = timeout;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                    try { a = JsonUtility.FromJson<Answer>(req.downloadHandler.text); }
                    catch (ArgumentException) { }
            }
            done(a);
        }

        IEnumerator ThinkAndDo(string said, bool unsure = false)
        {
            if (pending.Length > 0 && said.Length > 0)
                Remember("a felhasználó közbeszólt, ezért ez a kérése még NEM teljesült, a mostanival együtt ezt is vedd figyelembe: " + pending);
            pending = said;
            Answer a = null;
            var things = room.ThingNames.ToList();
            var ask = new Ask { said = said, unsure = unsure, objects = things, recent = recent,
                                near = Nearest(things), shown = shown, prop = Props != null && Props.Has ? $"{Props.Name} ({Props.Use})" + (Props.HeldByUser ? ", a felhasználó kezében" : "") : "", page = Browsing ? web.Info : "", place = lumi.OnTop ? "egy bútor tetején állsz" : "a padlón állsz",
                                pointing = said.Length > 0 ? Pointing : "", mood = care != null ? care.Mood : "" };
            if (said.Length == 0) yield return Post("/think", ask, 15, x => a = x);
            else yield return Ponder(Post("/think", ask, 60, x => a = x), !unsure);
            pending = "";
            if (Browsing && said.Length > 0) web.Touch();
            if (a == null)
                a = said.Length > 0
                    ? new Answer { intent = "look_at_user", speech = "Most nem érem el az agyamat." }
                    : Props != null && Props.Has && !Props.HeldByUser && UnityEngine.Random.value < 0.25f ? new Answer { prop = "use" }
                    : Instinct(things, UnityEngine.Random.value, UnityEngine.Random.Range(0, 1000));
            if (said.Length > 0) Remember("a felhasználó mondta: " + said);
            if (a.intent is "look_photo" or "look_tablet") CloseWeb();
            if (a.intent == "look_photo") yield return LookAtPhoto(a, said);
            else if (a.web.Length > 0) yield return Browse(a, said);
            else if (a.intent == "look_tablet") yield return LookAtTablet(a, said);
            else yield return Do(a);
        }

        void Show(Texture2D t, string what)
        {
            onTablet = t;
            shown = what;
            lumi.tablet.ShowPhoto(t);
        }

        /// Megnézi a saját tabletjén lévő képet, és arról beszél.
        IEnumerator LookAtTablet(Answer a, string said)
        {
            if (onTablet == null) { onTablet = photo.Latest(); shown = "korábbi fénykép"; }
            if (onTablet == null) { shown = ""; yield return Speak("Most nincs kép a tabletemen."); yield break; }
            yield return Speak(a.speech);
            yield return Close();
            Show(onTablet, shown);
            Answer seen = null;
            var jpg = Convert.ToBase64String(onTablet.EncodeToJPG(80));
            yield return Ponder(Post("/see", new Ask { said = said, image = jpg, shown = shown }, 60, x => seen = x), false);
            yield return Speak(seen != null && seen.speech.Length > 0 ? seen.speech : "Most nem sikerült megnéznem a képet.");
            yield return HoldTablet();
            Remember("megnézte a tabletjén lévő képet");
        }

        static readonly string[] Fillers = { "Hmm, ennek utánanézek.", "Várj csak, mindjárt kiderítem!", "Hmm, gondolkodom rajta." };

        /// Amíg az agy dolgozik, Lumi láthatóan gondolkodik; ha sokáig tart, mond is valamit.
        IEnumerator Ponder(IEnumerator work, bool speakIfLong)
        {
            bool done = false;
            IEnumerator Run() { yield return work; done = true; }
            lumi.Thinking = true;
            StartCoroutine(Run());
            float start = Time.time;
            while (!done)
            {
                if (speakIfLong && Time.time - start > 5)
                {
                    speakIfLong = false;
                    yield return Speak(Fillers[UnityEngine.Random.Range(0, Fillers.Length)]);
                }
                yield return null;
            }
            lumi.Thinking = false;
            for (float end = Time.time + 4; lumi.Talking && Time.time < end;) yield return null;   // ne vágjon a saját szavába
        }

        /// Lefényképezi, amit a felhasználó lát, az agy megnézi, Lumi pedig elmondja. Csak kérésre történik.
        IEnumerator LookAtPhoto(Answer a, string said)
        {
            yield return Speak(a.speech);
            yield return photo.Shoot();
            if (photo.Problem.Length > 0) { yield return Speak(photo.Problem); yield break; }
            Show(photo.Last, "a most készült fénykép");
            Answer seen = null;
            var jpg = photo.Last.EncodeToJPG(75);
            yield return Ponder(Post("/see", new Ask { said = said, image = Convert.ToBase64String(jpg) }, 60, x => seen = x), false);
            yield return Speak(seen != null && seen.speech.Length > 0 ? seen.speech : "Megvan a kép, de most nem tudom megnézni.");
            yield return HoldTablet();
            Remember("lefényképezte és megnézte, amit a felhasználó lát");
        }

        IEnumerator OnFloor(Vector3 toward)
        {
            while (lumi.Climbing) yield return null;
            if (lumi.OnTop) yield return lumi.ClimbDown(toward);
        }

        /// A látómezőbe jön, nem a felhasználó háta mögé; ha ott nincs hely, oda, ahol közel van.
        IEnumerator ComeToUser()
        {
            yield return OnFloor(UserFloor);
            var ahead = lumi.user.forward;
            ahead.y = 0;
            if (lumi.GoTo(UserFloor + ahead.normalized * 1.15f) || lumi.GoTo(NearUser(0.95f))) yield return lumi.WaitArrive();
            yield return lumi.Face(lumi.user.position);
        }

        IEnumerator HoldTablet()
        {
            yield return new WaitForSeconds(4);
            while (lumi.Talking) yield return null;
            yield return new WaitForSeconds(6);
            lumi.tablet.Hide();
        }

        /// Olvasható közelségbe megy; bútor tetejéről nem mászik le, ha onnan is látszik.
        IEnumerator Close()
        {
            while (lumi.Climbing) yield return null;
            var d = lumi.user.position - lumi.transform.position;
            d.y = 0;
            var seen = Vector3.Angle(Vector3.ProjectOnPlane(lumi.user.forward, Vector3.up), -d);
            if (d.magnitude > 1.5f || seen > 40) yield return ComeToUser();
            else yield return lumi.Face(lumi.user.position);
        }

        /// Ásít, lefekszik és alszik, amíg meg nem szólítják (vagy le nem telik az idő).
        IEnumerator Sleep(float seconds = 600)
        {
            lumi.Yawn(1.5f);
            yield return lumi.Gesture("Yawn", 2.7f);
            lumi.Asleep = true;
            yield return lumi.Pose(2, seconds);
            lumi.Asleep = false;
            yield return lumi.Gesture("Stretch", 3);
        }

        /// Bújócska: elbújik egy bútor mögé, és leülve várja, hogy megtalálják.
        IEnumerator Hide()
        {
            Vector3 eye = lumi.user.position, me = lumi.transform.position;
            Vector3? spot = null, far = null;
            for (int i = 0; i < 60 && spot == null; i++)
            {
                var r = UnityEngine.Random.insideUnitCircle * 3.5f;
                if (!LumiRoom.TryReach(me, me + new Vector3(r.x, 0, r.y), out var p) || (p - UserFloor).magnitude < 1.2f) continue;
                if (room.Hidden(eye, p + Vector3.up * 0.25f)) spot = p;
                else if (far == null || (p - UserFloor).sqrMagnitude > (far.Value - UserFloor).sqrMagnitude) far = p;
            }
            spot ??= far;
            if (spot == null || !lumi.GoTo(spot.Value)) { yield return Speak("Itt most nincs hová bújnom."); yield break; }
            yield return lumi.WaitArrive();
            Remember("elbújtál, a felhasználó keres");
            lumi.StartCoroutine(lumi.Pose(1, 60));
            bool found = false;
            for (float end = Time.time + 60; Time.time < end && !found; )
            {
                var d = lumi.user.position - lumi.transform.position;
                d.y = 0;
                found = d.magnitude < 1.4f && !room.Hidden(lumi.user.position, lumi.transform.position + Vector3.up * 0.25f);
                yield return null;
            }
            lumi.Interrupt();
            yield return lumi.Face(lumi.user.position);
            lumi.Play("Happy");
            yield return Speak(found ? "Megtaláltál! Ügyes vagy!" : "Kukucs, itt vagyok! Nem találtál meg!");
            Remember(found ? "a felhasználó megtalált a bújócskában" : "a felhasználó nem talált meg a bújócskában");
            if (!found) yield return ComeToUser();
        }

        /// Szerver nélküli, véletlenszerű viselkedés.
        public static Answer Instinct(List<string> things, float roll, int pick)
        {
            string t = things.Count > 0 ? things[pick % things.Count] : "";
            string[] moves = { "shake", "wag", "sit", "yawn", "stretch", "curious", "lie_down", "happy", "dance", "roll", "beg" };
            if (roll < 0.24f || (t == "" && roll < 0.6f)) return new Answer { intent = "wander" };
            if (roll < 0.35f || (t == "" && roll < 0.75f)) return new Answer { intent = moves[pick % moves.Length] };
            if (roll < 0.55f) return new Answer { intent = "go_to", target = t };
            if (roll < 0.65f) return new Answer { intent = "look_at", target = t };
            if (roll < 0.75f) return new Answer { intent = "point_at", target = t };
            if (roll < 0.88f) return new Answer { intent = "come_to_user" };
            if (roll < 0.94f && t.StartsWith("asztal")) return new Answer { intent = "climb", target = t };
            return new Answer { intent = roll < 0.95f ? "wave" : "flip" };
        }

        void CloseWeb()
        {
            if (!Browsing) return;
            web.Close();
            lumi.tablet.Hide();
        }

        /// A tablet böngészője: megnyitás, görgetés, link követése, felolvasás, bezárás.
        IEnumerator Browse(Answer a, string said)
        {
            if (a.web == "close" || !Browsing && a.web != "open")
            {
                CloseWeb();
                yield return Speak(a.speech);
                yield break;
            }
            yield return Speak(a.speech);
            web.Touch();
            switch (a.web)
            {
                case "open":
                    bool fresh = !Browsing;
                    if (!web.Open(a.arg)) { yield return Speak("Ezt az oldalt nem tudom megnyitni."); yield break; }
                    if (fresh) yield return Close();
                    lumi.tablet.ShowWeb(web.Page);
                    break;
                case "down": web.Scroll(0.75f); break;
                case "up": web.Scroll(-0.75f); break;
                case "top": web.Scroll(-99); break;
                case "back": web.Back(); break;
                case "link": web.Link(a.arg); break;
                case "read":
                    string text = "";
                    yield return web.ReadText(t => text = t);
                    Answer seen = null;
                    yield return Ponder(Post("/read", new Ask { said = said, page = web.Title + "\n" + text }, 60, x => seen = x), false);
                    yield return Speak(seen != null && seen.speech.Length > 0 ? seen.speech : "Ezt most nem sikerült elolvasnom.");
                    break;
            }
            if (a.web is "open" or "back" or "link")
            {
                lumi.Thinking = true;             // töltés közben is látszik, hogy dolgozik
                yield return web.WaitLoaded();
                lumi.Thinking = false;
                if (web.Error.Length > 0)
                {
                    Debug.Log("LUMI_WEB " + web.Error);
                    if (a.web == "link") yield return Speak("Ilyen linket nem találok az oldalon.");
                    else { CloseWeb(); yield return Speak("Ez az oldal most nem töltődik be."); }
                }
                else Debug.Log($"LUMI_WEB kész: {web.Info.Split('\n').Skip(1).FirstOrDefault()}, {Mathf.Max(0, web.Info.Split('\n').Length - 2)} link");
            }
            Remember("böngésző: " + a.web + " " + a.arg);
        }

        float reactedAt = -99;

        /// A felhasználó kézzel csinált valamit a tárggyal: Lumi reagál rá, ha épp nem egy kérésén gondolkodik.
        void OnUserDid(string what)
        {
            string name = Props.Name;
            Remember(what switch
            {
                "took" => "a felhasználó elvette tőled a kezével: " + name,
                "gave" => "a felhasználó visszaadta: " + name,
                "caught" => "a felhasználó odadobta, te elkaptad: " + name,
                "ate" => "a felhasználó megette az ételt, amit elővarázsoltál",
                _ => "a felhasználó eldobta vagy letette: " + name
            });
            if (pending.Length == 0 && placed) Run(React(what));
        }

        static string Pick(params string[] s) => s[UnityEngine.Random.Range(0, s.Length)];

        IEnumerator React(string what)
        {
            bool talk = what is "ate" or "caught" || Time.time - reactedAt > 12;      // nem beszél minden mozdulathoz
            if (talk) reactedAt = Time.time;
            while (lumi.Climbing) yield return null;
            yield return lumi.Face(lumi.user.position);
            if (talk)
                yield return Speak(what switch
                {
                    "took" => Pick("Tessék, a tiéd!", "Ügyes! Vigyázz rá!", "Hé, de jó, hogy megfogtad!"),
                    "gave" => Pick("Köszönöm!", "De kedves vagy, köszi!"),
                    "caught" => Pick("Megvan!", "Hopp, elkaptam!"),
                    "ate" => Pick("Hé, megetted? Egészségedre!", "Nyami, ugye finom volt?"),
                    _ => ""
                });
            if (what == "caught") yield return lumi.Hop();
            if (what == "took")
            {
                // kíváncsian követi a szemével, amíg a felhasználónál van
                while (Props.HeldByUser) { lumi.LookTarget = Props.Position; yield return lumi.Face(Props.Position); yield return null; }
                lumi.LookTarget = null;
            }
            if (what == "threw" && Props.Use is "ball" or "throw")
            {
                yield return new WaitForSeconds(1.2f);
                yield return Props.Use == "ball" ? Props.Act(Walk) : Props.Retrieve(Walk);
            }
        }

        /// Odamegy valahova a padlón; a tárgyak használatához.
        IEnumerator Walk(Vector3 to)
        {
            yield return OnFloor(to);
            if (lumi.GoTo(to)) yield return lumi.WaitArrive(12);
        }

        /// Elővarázsol egy tárgyat, használja, eldobja vagy elteszi.
        IEnumerator UseProp(Answer a)
        {
            CloseWeb();
            lumi.tablet.Hide();
            while (lumi.Climbing) yield return null;
            yield return Speak(a.speech);
            if (a.prop == "put_away") { yield return Props.PutAway(); Remember("eltette a tárgyat"); yield break; }
            if (a.prop == "conjure" || a.prop == "give" && a.parts.Count > 0)
            {
                if (Props.Mounted) { Props.Dismount(); yield return null; }
                if (a.prop_use is "ball" or "sit" or "ride" or "place") yield return ComeToUser();
                else yield return Close();
                yield return Props.Conjure(a.prop_name, a.prop_use, a.parts);
                for (float end = Time.time + 8; lumi.Talking && Time.time < end;) yield return null;
                yield return new WaitForSeconds(0.6f);
            }
            if (!Props.Has) { yield return Speak("Most nincs nálam semmi."); yield break; }
            string name = Props.Name;
            if (Props.HeldByUser) { Remember("a tárgy most a felhasználónál van: " + name); yield break; }
            if (a.prop == "give")
            {
                yield return ComeToUser();
                yield return Props.Give();
                yield break;
            }
            yield return a.prop == "throw" && Props.Use != "ball" ? Props.Throw(Walk) : Props.Act(Walk);
            Remember((a.prop == "conjure" ? "elővarázsolta és használta: " : "használta: ") + name);
        }

        public IEnumerator Do(Answer a)
        {
            // amihez le kell tennie a tabletet, ahhoz a weboldalt is bezárja
            if (Browsing && (a.intent is not ("look_at_user" or "stay") || a.picture.Length > 0 || a.tablet.Length > 0)) CloseWeb();
            if (a.prop.Length > 0 && Props != null) { yield return UseProp(a); yield break; }
            if (Props != null && Props.Mounted && a.intent is "climb" or "flip" or "climb_down") { Props.Dismount(); yield return null; }
            if (a.intent != "climb") yield return Speak(a.speech);
            while (lumi.Climbing) yield return null;
            bool has = room.TryGetThing(a.target, out var thing);
            switch (a.intent)
            {
                case "go_to" when has:
                    yield return OnFloor(thing.center);
                    if (lumi.GoTo(thing.center)) yield return lumi.WaitArrive();
                    yield return lumi.Face(thing.center);
                    break;
                case "point_at" when has:
                    yield return lumi.PointAt(thing.center);
                    break;
                case "look_at" when has:
                    lumi.LookTarget = thing.center;
                    yield return lumi.Face(thing.center);
                    yield return new WaitForSeconds(2.5f);
                    lumi.LookTarget = null;
                    break;
                case "come_to_user":
                    yield return ComeToUser();
                    break;
                case "climb" when has:
                    yield return ClimbTo(thing, a.speech);
                    break;
                case "climb_down":
                    if (lumi.OnTop) yield return lumi.ClimbDown(UserFloor);
                    yield return lumi.Face(lumi.user.position);
                    break;
                case "take_photo":
                    yield return photo.Shoot();
                    if (photo.Problem.Length > 0) { yield return Speak(photo.Problem); break; }
                    yield return Close();
                    Show(photo.Last, "a most készült fénykép");
                    yield return HoldTablet();
                    break;
                case "show_photo":
                    var old = onTablet != null ? onTablet : photo.Latest();
                    if (old == null) { yield return Speak("Még nem készítettem képet."); break; }
                    yield return Close();
                    Show(old, shown.Length > 0 ? shown : "korábbi fénykép");
                    yield return HoldTablet();
                    break;
                case "wave":
                    yield return lumi.Face(lumi.user.position);
                    yield return lumi.Gesture("Wave", 2.6f);
                    break;
                case "flip":
                    yield return lumi.Gesture("Flip", 1.8f);
                    break;
                case "shake":
                    yield return lumi.Gesture("Shake", 1.7f);
                    break;
                case "roll":
                    yield return lumi.Gesture("Roll", 2.5f);
                    break;
                case "wag":
                    yield return lumi.Face(lumi.user.position);
                    yield return lumi.Gesture("Wag", 2.1f);
                    break;
                case "happy":
                    lumi.Play("Happy");
                    yield return lumi.Spin(1.7f);
                    yield return new WaitForSeconds(0.4f);
                    break;
                case "sad":
                    yield return lumi.Face(lumi.user.position);
                    yield return lumi.Gesture("Sad", 3.3f);
                    break;
                case "curious":
                    yield return lumi.Face(lumi.user.position);
                    yield return lumi.Gesture("Curious", 2.7f);
                    break;
                case "dance":
                    yield return lumi.Gesture("Dance", 6.1f);
                    break;
                case "yawn":
                    lumi.Yawn(1.5f);
                    yield return lumi.Gesture("Yawn", 2.7f);
                    break;
                case "stretch":
                    yield return lumi.Gesture("Stretch", 3);
                    break;
                case "sit":
                    yield return lumi.Face(lumi.user.position);
                    yield return lumi.Pose(1, 8);
                    break;
                case "lie_down":
                    yield return lumi.Pose(2, 10);
                    break;
                case "beg":
                    yield return lumi.Face(lumi.user.position);
                    yield return lumi.Pose(3, 4.5f);
                    break;
                case "sleep":
                    yield return Sleep();
                    break;
                case "eat_bowl":
                    yield return Bowl(false);
                    break;
                case "drink_bowl":
                    yield return Bowl(true);
                    break;
                case "hide":
                    yield return Hide();
                    break;
                case "wander" when lumi.OnTop:
                    yield return lumi.StrollOnTop(UnityEngine.Random.insideUnitCircle);
                    if (UnityEngine.Random.value < 0.35f) yield return lumi.ClimbDown(UserFloor);
                    break;
                case "wander":
                    var r = UnityEngine.Random.insideUnitCircle * 1.8f;
                    if (lumi.GoTo(lumi.transform.position + new Vector3(r.x, 0, r.y)))
                        yield return lumi.WaitArrive();
                    break;
                case "stay":
                    break;
                default:
                    yield return lumi.Face(lumi.user.position);
                    break;
            }
            if (a.picture.Length > 0)
            {
                using var req = UnityWebRequestTexture.GetTexture(server + a.picture, false);      // olvasható, hogy meg is nézhesse
                req.timeout = 10;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    if (found != null) Destroy(found);
                    found = DownloadHandlerTexture.GetContent(req);
                    yield return Close();
                    Show(found, a.title + ", a netről");
                    yield return HoldTablet();
                }
            }
            else if (a.tablet.Length > 0 && a.intent is not ("take_photo" or "show_photo"))
            {
                yield return Close();
                lumi.tablet.ShowText(a.tablet);
                yield return HoldTablet();
            }
            Remember(a.intent + (has ? " " + a.target : ""));
        }

        IEnumerator ClimbTo(LumiRoom.Box thing, string speech)
        {
            if (!room.TryTop(thing, out var top)) { yield return Speak("Oda nem tudok felmászni."); yield break; }
            yield return Speak(speech);
            if (lumi.OnTop && Vector3.Distance(top.Clamp(lumi.transform.position, 0), lumi.transform.position) < 0.1f)
            {
                yield return lumi.StrollOnTop(UnityEngine.Random.insideUnitCircle);
                yield break;
            }
            yield return OnFloor(thing.center);
            if (lumi.GoTo(thing.center)) yield return lumi.WaitArrive();
            var gap = top.Clamp(lumi.transform.position, 0) - lumi.transform.position;
            gap.y = 0;
            if (gap.magnitude > 0.7f) { yield return Speak("Nem férek oda hozzá."); yield break; }
            yield return lumi.ClimbOn(top);
            yield return lumi.Face(lumi.user.position);
            yield return lumi.Gesture("Wave", 2.6f);
        }

        void Remember(string what)
        {
            recent.Add(what);
            if (recent.Count > 6) recent.RemoveAt(0);
        }
    }
}
