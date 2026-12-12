using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

namespace Lumi
{
    /// Lumi teste: járás, gesztusok, ránézés, mutatás, pislogás, szájmozgás, feliratos beszéd.
    [RequireComponent(typeof(NavMeshAgent))]
    public class LumiCharacter : MonoBehaviour
    {
        public Animator animator;
        public SkinnedMeshRenderer skin;
        public TextMesh bubble;
        public AudioSource voice;
        public Transform user;                 // a szemüveg
        public LumiTablet tablet;
        public LumiProps props;
        public Vector3? LookTarget;            // null: a felhasználót nézi

        NavMeshAgent agent;
        Transform body;
        readonly Arm right = new() { side = 1 }, left = new() { side = -1 };

        /// Egy kar: váll és könyök csont; a kézfej a könyöktől tip helyen van.
        class Arm
        {
            public int side;
            public Transform upper, fore;
            public Vector3 tip, rest, at;
            public float upperLength, foreLength, weight;
        }
        public static readonly string[] Gestures = { "Wave", "Point", "Flip", "Shake", "Wag", "Happy", "Sad", "Curious", "Dance", "Yawn", "Stretch", "Roll" };
        static readonly int PoseId = Animator.StringToHash("Pose");
        public bool Asleep;                    // alszik: csukva a szeme
        float yawnUntil, lapUntil;
        int blink, mouth, tongue;
        float tongueNow, pantUntil, nextPant = 6;
        public float Tongue => tongueNow;
        float lookYaw, lookPitch, talkUntil, hintUntil, blinkNow, mouthNow;
        Vector3? pointAt;
        readonly float[] samples = new float[256];
        static readonly int Speed = Animator.StringToHash("Speed");

        LumiRoom.Top? top;                    // ezen a bútoron áll
        Coroutine climb;
        float ownSpeed, reach;                 // saját járás a bútor tetején; kinyújtott karok mászáskor
        Vector3 reachL, reachR;
        public bool Climbing { get; private set; }

        /// Figyel (épp a hangot írja át) vagy gondolkodik: pontok pulzálnak felette, felfelé néz, állához emeli a kezét.
        public bool Listening, Thinking;
        bool Busy => (Listening || Thinking) && !Talking;
        float ponder;
        public bool OnTop => top.HasValue;

        // ---- az elővarázsolt tárgyakhoz
        public Vector3? HandL, HandR;          // ide nyúl a két keze, Lumihoz képest
        [System.NonSerialized] public bool Noisy;   // zenél: a fül addig nem figyel
        /// A kézfej helye (side: 1 jobb, -1 bal).
        public Vector3 HandAt(int side) { var a = side > 0 ? right : left; return a.fore.TransformPoint(a.tip); }
        public bool Rolling => animator.GetCurrentAnimatorStateInfo(0).IsName("Flip");
        float munchUntil;
        Vector3 headAt;
        Quaternion headTurn = Quaternion.identity;

        /// Ennyivel áll a padló fölött (ül vagy utazik valamin, illetve ugrik).
        public float Lift { get => agent.baseOffset; set => agent.baseOffset = Mathf.Max(0, value); }
        public void Move(Vector3 by) { by.y = 0; if (OnNav) agent.Move(by); }
        public void Munch(float seconds) => munchUntil = Time.time + seconds;

        public void HeadTop(out Vector3 at, out Quaternion turn)
        {
            turn = body.rotation * headTurn;
            at = body.TransformPoint(headAt);
        }

        public IEnumerator Hop()
        {
            float from = Lift;
            for (float s = 0; s < 1; s += Time.deltaTime / 0.3f)
            {
                Lift = from + 0.07f * Mathf.Sin(s * Mathf.PI);
                yield return null;
            }
            Lift = from;
        }

        bool OnNav => agent.enabled && agent.isOnNavMesh;
        public bool Moving => OnNav && (agent.pathPending
            || agent.remainingDistance > agent.stoppingDistance + 0.02f);

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            agent.enabled = false;             // csak kész szobában kapcsol be
            agent.radius = LumiRoom.AgentRadius;
            agent.height = LumiRoom.AgentHeight;
            agent.speed = 0.45f;
            agent.acceleration = 1.6f;
            agent.angularSpeed = 260;
            agent.stoppingDistance = 0.03f;
            foreach (var t in GetComponentsInChildren<Transform>())
            {
                if (t.name == "Body") body = t;
                else if (t.name is "UpperArm.R" or "UpperArm_R") right.upper = t;
                else if (t.name is "ForeArm.R" or "ForeArm_R") right.fore = t;
                else if (t.name is "UpperArm.L" or "UpperArm_L") left.upper = t;
                else if (t.name is "ForeArm.L" or "ForeArm_L") left.fore = t;
            }
            foreach (var a in new[] { right, left })
            {
                // alaphelyzetben a kar egyenes: a kézfej a könyökön túl, ugyanabban az irányban van
                var d = a.fore.position - a.upper.position;
                a.upperLength = d.magnitude;
                a.foreLength = a.upperLength * 0.89f;
                a.tip = a.fore.InverseTransformPoint(a.fore.position + d * 0.89f);
                a.rest = a.upper.localPosition;
            }
            if (body != null)
            {
                var head = transform.TransformPoint(new Vector3(0, skin.bounds.max.y - transform.position.y, 0));
                headAt = body.InverseTransformPoint(head);
                headTurn = Quaternion.Inverse(body.rotation) * transform.rotation;
            }
            blink = skin.sharedMesh.GetBlendShapeIndex("Blink");
            mouth = skin.sharedMesh.GetBlendShapeIndex("MouthOpen");
            tongue = skin.sharedMesh.GetBlendShapeIndex("TongueOut");
            skin.enabled = false;              // amíg nincs helye a szobában, nem látszik
            StartCoroutine(BlinkLoop());
        }

        public bool Place(Vector3 wanted)
        {
            if (!NavMesh.SamplePosition(wanted, out var hit, 3f, NavMesh.AllAreas)) return false;
            if (climb != null) StopCoroutine(climb);
            climb = null;
            Climbing = false;
            top = null;
            reach = ownSpeed = 0;
            agent.enabled = false;
            transform.position = hit.position;
            agent.enabled = true;
            skin.enabled = true;
            return agent.isOnNavMesh;
        }

        public bool GoTo(Vector3 wanted)
        {
            if (!OnNav || !LumiRoom.TryReach(transform.position, wanted, out var spot)) return false;
            animator.SetInteger(PoseId, 0);     // ülésből, fekvésből feláll
            return agent.SetDestination(spot);
        }

        public void Stop() { if (OnNav) agent.ResetPath(); }

        /// Új parancs érkezett: az előző mozdulat félbeszakad.
        public void Interrupt(bool keepTablet = false)
        {
            pointAt = null;
            LookTarget = null;
            Thinking = false;
            if (props != null) props.Calm();
            if (!Climbing) ownSpeed = 0;       // a megkezdett mászást befejezi, nem marad a levegőben
            if (tablet != null && !keepTablet) tablet.Hide();
            foreach (var g in Gestures) animator.ResetTrigger(g);
            animator.SetInteger(PoseId, 0);
            Asleep = false;
            yawnUntil = lapUntil = munchUntil = 0;
            Stop();
        }

        public IEnumerator WaitArrive(float timeout = 25)
        {
            float end = Time.time + timeout;
            yield return null;
            while (Moving && Time.time < end) yield return null;
            Stop();
        }

        public IEnumerator Face(Vector3 point)
        {
            for (float end = Time.time + 2; Time.time < end;)
            {
                var d = point - transform.position;
                d.y = 0;
                if (d.sqrMagnitude < 1e-4f) yield break;
                var q = Quaternion.LookRotation(d);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, q, 220 * Time.deltaTime);
                if (Quaternion.Angle(transform.rotation, q) < 2) yield break;
                yield return null;
            }
        }

        // ------------------------------------------------------------ bútorra fel és le
        /// Felmászik a bútorra, amely mellett áll. A mozdulat megszakításkor is végigfut.
        public IEnumerator ClimbOn(LumiRoom.Top t)
        {
            while (Climbing) yield return null;
            climb = StartCoroutine(Up(t));
            while (Climbing) yield return null;
        }

        /// Leugrik a padlóra, lehetőleg a megadott pont felé.
        public IEnumerator ClimbDown(Vector3 toward)
        {
            while (Climbing) yield return null;
            if (top == null) yield break;
            climb = StartCoroutine(Down(top.Value, toward));
            while (Climbing) yield return null;
        }

        IEnumerator Up(LumiRoom.Top t)
        {
            Climbing = true;
            if (tablet != null) tablet.Hide();
            agent.enabled = false;
            var from = transform.position;
            var foot = t.Clamp(from, -0.13f);
            foot.y = from.y;
            var land = t.Clamp(from, 0.2f);
            var dir = Vector3.ProjectOnPlane(land - foot, Vector3.up);
            var facing = Quaternion.LookRotation(dir.sqrMagnitude < 1e-4f ? transform.forward : dir);
            yield return Slide(from, foot, facing, 0.5f);

            // kapaszkodik: felváltva nyúl a bútor pereme felé, közben ringatózva emelkedik
            float height = t.center.y - from.y, hang = Mathf.Max(0, height - 0.2f);
            var edge = t.Clamp(foot, 0);
            var right = facing * Vector3.right;
            float time = hang < 0.05f ? 0 : Mathf.Clamp(hang * 2.6f, 0.6f, 2.6f);
            for (float s = 0; s < 1; s += Time.deltaTime / Mathf.Max(0.01f, time))
            {
                float swing = Mathf.Sin(s * time * 9);
                ownSpeed = 1;
                reach = Mathf.Min(1, reach + 5 * Time.deltaTime);
                reachR = edge + right * 0.12f + Vector3.up * (0.06f + 0.1f * swing);
                reachL = edge - right * 0.12f + Vector3.up * (0.06f - 0.1f * swing);
                transform.position = foot + Vector3.up * (hang * s);
                transform.rotation = facing * Quaternion.Euler(0, 0, 7 * swing);
                yield return null;
            }
            yield return Leap(foot + Vector3.up * hang, land, facing, 0.1f, 0.65f);
            top = t;
            Climbing = false;
        }

        IEnumerator Down(LumiRoom.Top t, Vector3 toward)
        {
            Climbing = true;
            if (tablet != null) tablet.Hide();
            float floor = t.center.y - LumiRoom.MaxClimb;
            Vector3? best = null;
            foreach (var side in new[] { t.u * t.hu, -t.u * t.hu, t.v * t.hv, -t.v * t.hv })
            {
                // az adott oldal mellett, a célhoz legközelebb eső pont
                var across = Vector3.Dot(side, t.u) != 0 ? t.v : t.u;
                var p = t.center + side + side.normalized * 0.34f
                        + across * Vector3.Dot(t.Clamp(toward, 0.1f) - t.center, across);
                p.y = floor;
                if (!NavMesh.SamplePosition(p, out var hit, LumiRoom.MaxClimb + 0.1f, NavMesh.AllAreas)) continue;
                if (hit.position.y > t.center.y - 0.04f) continue;
                var off = t.Clamp(hit.position, 0) - hit.position;
                off.y = 0;
                if (off.magnitude > 0.6f) continue;
                if (best == null || (hit.position - toward).sqrMagnitude < (best.Value - toward).sqrMagnitude) best = hit.position;
            }
            if (best == null && NavMesh.SamplePosition(t.center, out var any, 4, NavMesh.AllAreas)) best = any.position;
            if (best is Vector3 goal)
            {
                var rim = t.Clamp(goal, 0.1f);
                yield return Slide(transform.position, rim, Quaternion.LookRotation(Flat(rim - transform.position, goal - rim)), 0);
                var facing = Quaternion.LookRotation(Flat(goal - rim, transform.forward));
                yield return Slide(rim, rim, facing, 0.3f);
                yield return Leap(rim, goal, facing, 0.16f, 0.6f);
                transform.position = goal;
            }
            top = null;
            Climbing = false;
            agent.enabled = true;
        }

        static Vector3 Flat(Vector3 a, Vector3 instead)
        {
            a.y = instead.y = 0;
            return a.sqrMagnitude > 1e-4f ? a : instead.sqrMagnitude > 1e-4f ? instead : Vector3.forward;
        }

        IEnumerator Slide(Vector3 from, Vector3 to, Quaternion facing, float min)
        {
            float time = Mathf.Max(min, Vector3.Distance(from, to) / 0.35f);
            var start = transform.rotation;
            ownSpeed = Vector3.Distance(from, to) > 0.03f ? 0.8f : 0;
            for (float s = 0; s < 1 && time > 0; s += Time.deltaTime / time)
            {
                transform.position = Vector3.Lerp(from, to, s);
                transform.rotation = Quaternion.Slerp(start, facing, Mathf.Min(1, s * time / 0.3f));
                yield return null;
            }
            transform.SetPositionAndRotation(to, facing);
            ownSpeed = 0;
        }

        IEnumerator Leap(Vector3 from, Vector3 to, Quaternion facing, float lift, float time)
        {
            ownSpeed = 0;
            float peak = Mathf.Max(from.y, to.y) + lift;
            for (float s = 0; s < 1; s += Time.deltaTime / time)
            {
                reach = Mathf.Max(0, reach - 2.5f * Time.deltaTime);
                var p = Vector3.Lerp(from, to, Mathf.SmoothStep(0, 1, s));
                // parabola a két magasság és a csúcs között
                float k = 2 * s - 1;
                p.y = Mathf.Lerp(s < 0.5f ? from.y : to.y, peak, 1 - k * k);
                transform.SetPositionAndRotation(p, facing * Quaternion.Euler(10 * Mathf.Sin(s * Mathf.PI), 0, 0));
                yield return null;
            }
            reach = 0;
            transform.SetPositionAndRotation(to, facing);
        }

        /// Sétál egyet a bútor tetején.
        public IEnumerator StrollOnTop(Vector2 pick)
        {
            if (top is not LumiRoom.Top t) yield break;
            var to = t.Clamp(t.center + t.u * (pick.x * t.hu) + t.v * (pick.y * t.hv), 0.17f);
            yield return Slide(transform.position, to, Quaternion.LookRotation(Flat(to - transform.position, transform.forward)), 0.2f);
        }

        /// Éppen ezt a mozdulatot vagy pózt játssza-e.
        public bool In(string state) => animator.GetCurrentAnimatorStateInfo(0).IsName(state) && !animator.IsInTransition(0)
                                        || animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsName(state);

        public void Play(string trigger) => animator.SetTrigger(trigger);

        public void Yawn(float seconds) => yawnUntil = Time.time + seconds;

        /// Lefetyel: a nyelve ki-be jár.
        public void Lap(float seconds) => lapUntil = Time.time + seconds;

        /// Kitartott póz: 1 ül, 2 fekszik, 3 pitizik. Megszakításnál az Interrupt állítja fel.
        public IEnumerator Pose(int pose, float seconds)
        {
            animator.SetInteger(PoseId, pose);
            yield return new WaitForSeconds(seconds);
            animator.SetInteger(PoseId, 0);
            yield return new WaitForSeconds(0.4f);
        }

        /// Egyszer körbefordul a helyén.
        public IEnumerator Spin(float seconds)
        {
            float start = transform.eulerAngles.y;
            for (float t = 0; t < 1; t += Time.deltaTime / seconds)
            {
                transform.rotation = Quaternion.Euler(0, start + 360 * Mathf.SmoothStep(0, 1, t), 0);
                yield return null;
            }
            transform.rotation = Quaternion.Euler(0, start, 0);
        }

        public IEnumerator Gesture(string trigger, float seconds)
        {
            animator.SetTrigger(trigger);
            yield return new WaitForSeconds(seconds);
        }

        public IEnumerator PointAt(Vector3 target)
        {
            yield return Face(target);
            LookTarget = pointAt = target;
            yield return Gesture("Point", 2.1f);
            pointAt = null;
            LookTarget = null;
        }

        public void Say(string text, AudioClip clip = null)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            float length = Mathf.Clamp(1.2f + text.Length * 0.065f, 2, 12);
            hintUntil = 0;
            if (voice != null)
            {
                voice.Stop();
                if (voice.clip != null && voice.clip != clip) Destroy(voice.clip);   // minden mondat új hangfájl
                voice.clip = null;
            }
            if (clip != null && voice != null)
            {
                voice.clip = clip;
                voice.Play();
                length = clip.length + 0.4f;
            }
            if (bubble != null) bubble.text = Wrap(text, 26);
            talkUntil = Time.time + length;
        }

        public bool Talking => Time.time < talkUntil || (voice != null && voice.isPlaying);

        /// Felirat beszéd és szájmozgás nélkül (gondolkodik).
        public void Hint(string text, float seconds)
        {
            if (Time.time < talkUntil) return;
            hintUntil = Time.time + seconds;
            if (bubble != null && text.Length > 0) bubble.text = Wrap(text, 26);
        }

        public static string Wrap(string text, int width)
        {
            var sb = new StringBuilder();
            int line = 0;
            foreach (var w in text.Split(' '))
            {
                if (line > 0 && line + 1 + w.Length > width) { sb.Append('\n'); line = 0; }
                else if (line > 0) { sb.Append(' '); line++; }
                sb.Append(w);
                line += w.Length;
            }
            return sb.ToString();
        }

        IEnumerator BlinkLoop()
        {
            while (true)
            {
                yield return new WaitForSeconds(Random.Range(2f, 5.5f));
                for (float t = 0; t < 1; t += Time.deltaTime / 0.16f)
                {
                    blinkNow = Mathf.Sin(Mathf.PI * t);
                    yield return null;
                }
                blinkNow = 0;
            }
        }

        void Update()
        {
            animator.SetFloat(Speed, props != null && props.Mounted ? 0 : agent.enabled ? agent.velocity.magnitude / agent.speed : ownSpeed, 0.1f, Time.deltaTime);

            bool talking = Time.time < Mathf.Max(talkUntil, hintUntil);
            float open = 0;
            if (voice != null && voice.isPlaying)
            {
                voice.GetOutputData(samples, 0);
                float sum = 0;
                foreach (var s in samples) sum += s * s;
                open = Mathf.Clamp01(Mathf.Sqrt(sum / samples.Length) * 9);
            }
            else if (Time.time < talkUntil - 0.6f)   // hang nélkül csak jelzi a beszédet
                open = 0.15f + 0.55f * Mathf.PerlinNoise(Time.time * 9, 0);
            if (Time.time < munchUntil) open = 0.5f + 0.5f * Mathf.Sin(Time.time * 22);
            if (Time.time < yawnUntil) open = 1;
            if (Asleep) pantUntil = 0;
            mouthNow = Mathf.Lerp(mouthNow, open, 18 * Time.deltaTime);
            // néha kilógatja a nyelvét és liheg; beszéd és evés közben nem
            if (Time.time > nextPant) { pantUntil = Time.time + UnityEngine.Random.Range(2.5f, 5); nextPant = pantUntil + UnityEngine.Random.Range(7f, 18); }
            bool pant = Time.time < pantUntil && open < 0.05f && !talking;
            if (!pant && Time.time < pantUntil && (talking || open > 0.05f)) pantUntil = 0;
            tongueNow = Mathf.Lerp(tongueNow, pant ? 0.85f + 0.15f * Mathf.Sin(Time.time * 9) : 0, 9 * Time.deltaTime);
            if (Time.time < lapUntil) tongueNow = 0.5f + 0.5f * Mathf.Sin(Time.time * 15);

            if (bubble == null) return;
            // a kinagyított tablet fölé kerül a felirat
            float above = tablet != null ? Mathf.Lerp(0.52f, 1.0f, tablet.Big * tablet.Shown) : 0.52f;
            if (props != null) above = Mathf.Max(above, props.Above);
            bubble.transform.localPosition = new Vector3(0, above, 0);
            if (Busy)
            {
                bubble.text = Dots(Time.time);
                talking = true;
            }
            bubble.gameObject.SetActive(talking);
            if (talking && user != null)
                bubble.transform.rotation = Quaternion.LookRotation(bubble.transform.position - user.position);
        }

        /// Három pont, amelyek közül mindig más világít és nagyobb.
        public static string Dots(float time)
        {
            int on = (int)(time * 3.2f) % 4;             // a negyedik ütem szünet
            var sb = new StringBuilder();
            for (int i = 0; i < 3; i++)
                sb.Append(i > 0 ? " " : "").Append(i == on ? "<size=190><color=#8FE6FF>•</color></size>"
                                                           : "<size=130><color=#8FE6FF66>•</color></size>");
            return sb.ToString();
        }

        void LateUpdate()
        {
            // az animáció után írjuk, hogy a klipek ne állítsák vissza
            skin.SetBlendShapeWeight(blink, Asleep ? 100 : blinkNow * 100);
            skin.SetBlendShapeWeight(mouth, mouthNow * 100);
            if (tongue >= 0) skin.SetBlendShapeWeight(tongue, tongueNow * (1 - mouthNow) * 100);
            if (body == null) return;
            float yaw = 0, pitch = 0;
            Vector3? target = LookTarget ?? (user != null ? user.position : null);
            bool rolling = animator.GetCurrentAnimatorStateInfo(0).IsName("Flip");
            if (target is Vector3 t && !rolling && !Climbing)
            {
                var d = transform.InverseTransformDirection(t - (transform.position + Vector3.up * 0.34f));
                yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
                if (Mathf.Abs(yaw) > 110) yaw = pitch = 0;      // mögötte van, nem tekeredik ki
                yaw = Mathf.Clamp(yaw, -38, 38);
                pitch = Mathf.Clamp(pitch, -22, 16);
            }
            ponder = Mathf.MoveTowards(ponder, Thinking && !Talking && !Climbing ? 1 : 0, 2.5f * Time.deltaTime);
            if (ponder > 0)
            {
                // elgondolkodva felnéz, és lassan ringatja a fejét
                yaw = Mathf.Lerp(yaw, yaw + 20 + 7 * Mathf.Sin(Time.time * 1.6f), ponder);
                pitch = Mathf.Lerp(pitch, -16 + 4 * Mathf.Sin(Time.time * 2.3f), ponder);
            }
            float k = 1 - Mathf.Exp(-5 * Time.deltaTime);
            lookYaw = Mathf.Lerp(lookYaw, yaw, k);
            lookPitch = Mathf.Lerp(lookPitch, pitch, k);
            body.rotation = Quaternion.AngleAxis(lookYaw, transform.up)
                          * Quaternion.AngleAxis(lookPitch, transform.right) * body.rotation;

            // mit csinál most a két kar: mászik, tabletet fog, tárgyat tart, gondolkodik vagy mutat
            var state = animator.GetCurrentAnimatorStateInfo(0);
            bool none = Rolling || Climbing, free = none || state.IsName("Wave");
            Vector3? r = null, l = null;
            if (reach > 0.3f) { r = transform.InverseTransformPoint(reachR); l = transform.InverseTransformPoint(reachL); }
            else if (none) { }
            else if (tablet != null && tablet.Visible)
            {
                if (tablet.Shown > 0.1f) r = transform.InverseTransformPoint(NearTo(1));
                if (tablet.Shown > 0.5f) l = transform.InverseTransformPoint(NearTo(-1));
            }
            else
            {
                l = HandL;
                if (pointAt is Vector3 p)
                {
                    var from = transform.InverseTransformPoint(right.upper.position);
                    var d = (transform.InverseTransformPoint(p) - from).normalized;
                    d = Vector3.RotateTowards(new Vector3(0.35f, -0.1f, 1).normalized, d, 0.8f, 0);      // nem nyúl át a testén
                    r = from + d * 0.185f;
                }
                else if (!free) r = HandR ?? (ponder > 0.2f ? new Vector3(0.025f, 0.262f + 0.006f * Mathf.Sin(Time.time * 5), 0.125f) : null);
            }
            Reach(right, r);
            Reach(left, l);
        }

        /// A tablet fogása az adott oldali kézzel.
        Vector3 NearTo(int side)
        {
            Vector3 p = tablet.Grip(1), q = tablet.Grip(-1);
            return (transform.InverseTransformPoint(p).x - transform.InverseTransformPoint(q).x) * side > 0 ? p : q;
        }

        /// Könyökből hajló kar: a kézfej a kért pontra kerül. A célt és az erősséget is simítja, így két tartás között nem ugrik.
        void Reach(Arm a, Vector3? want)
        {
            if (want is Vector3 w)
                a.at = a.weight <= 0 ? w : Vector3.Lerp(a.at, w, 1 - Mathf.Exp(-16 * Time.deltaTime));
            a.weight = Mathf.MoveTowards(a.weight, want.HasValue ? 1 : 0, 3.5f * Time.deltaTime);
            a.upper.localPosition = a.rest;
            if (a.weight <= 0) return;
            float k = Mathf.SmoothStep(0, 1, a.weight);
            Vector3 s = a.upper.position, goal = transform.TransformPoint(a.at), d = goal - s;
            float u = a.upperLength, f = a.foreLength, far = d.magnitude;
            if (far < 1e-4f) return;
            var dir = d / far;
            // ha nem éri el, a vállát is előretolja egy kicsit
            float shrug = Mathf.Clamp(far - (u + f) * 0.97f, 0, 0.03f) * k;
            s += dir * shrug;
            a.upper.position = s;
            far = Mathf.Clamp(far - shrug, Mathf.Abs(u - f) + 0.03f, (u + f) * 0.985f);
            // a könyök kifelé és lefelé áll, nem a testébe
            var pole = Vector3.ProjectOnPlane(transform.TransformDirection(new Vector3(a.side, -0.55f, -0.15f)), dir).normalized;
            float along = (u * u - f * f + far * far) / (2 * far), off = Mathf.Sqrt(Mathf.Max(0, u * u - along * along));
            var elbow = s + dir * along + pole * off;
            Turn(a.upper, a.fore.position - s, elbow - s, k);
            Turn(a.fore, a.fore.TransformPoint(a.tip) - a.fore.position, s + dir * far - elbow, k);
        }

        static void Turn(Transform t, Vector3 now, Vector3 want, float weight) =>
            t.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(now, want), weight) * t.rotation;
    }
}
