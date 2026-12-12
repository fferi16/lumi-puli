using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace Lumi
{
    /// Lumi füle: figyeli a mikrofont, a mondatot a PC-s szerver írja le, az agy pedig válaszol.
    /// Ha a nevét hallja, ránéznek, vagy épp beszélgetnek vele, biztosan neki szól; egyébként a szemüveg
    /// viselőjének hangjánál az agy dönti el a mondatból, hogy neki szólt-e.
    /// A jobb kontroller B gombja ki- és bekapcsolja a hallást.
    public class LumiEars : MonoBehaviour
    {
        [Serializable]
        class Heard { public string text = ""; }

        public LumiBrain brain;
        public LumiCharacter lumi;
        public LumiRoom room;
        public TextMesh heard;             // a felhasználó mondata, kicsiben a látómező alján

        const float TalkSeconds = 40, GazeAngle = 35, WearerLevel = 0.03f;
        readonly SpeechGate gate = new();
        AudioClip mic;
        int read;
        bool on = true, sending, attentive;
        float talkUntil, deafUntil, nextLog, heardUntil;
        float[] buffer = new float[SpeechGate.Rate];

        IEnumerator Start()
        {
            // a szobaengedély után kérjük, egyszerre csak egy ablak lehet a szemüvegben
            while (!room.Ready) yield return new WaitForSeconds(0.5f);
#if UNITY_ANDROID && !UNITY_EDITOR
            var p = UnityEngine.Android.Permission.Microphone;
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(p))
                UnityEngine.Android.Permission.RequestUserPermission(p);
            while (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(p)) yield return new WaitForSeconds(1);
#endif
            StartMic();
        }

        void StartMic()
        {
            if (!on || mic != null || Microphone.devices.Length == 0) return;
            mic = Microphone.Start(null, true, 10, SpeechGate.Rate);
            read = 0;
            gate.Reset();
        }

        void StopMic()
        {
            sending = false;
            if (lumi != null) lumi.Listening = false;
            if (mic == null) return;
            Microphone.End(null);
            Destroy(mic);
            mic = null;
            gate.Reset();
        }

        void OnDestroy() => StopMic();

        void OnApplicationPause(bool paused) { if (paused) StopMic(); else if (room != null && room.Ready) StartMic(); }

        // a beszédfelismerő gyakran elírja a nevét: Lümi, Lummi, Numi, Rumi, Lomi
        static readonly System.Text.RegularExpressions.Regex Name = new(
            @"\b(?:(?:[lnr]|gl|bl)?[uúü]m+|l[oó]m+)[iíy](?:t|nak|val|m|kám|ka|ke)?\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        public static bool SaysName(string text)
        {
            return Name.IsMatch(text);
        }

        bool LooksAtLumi()
        {
            var d = lumi.transform.position + Vector3.up * 0.25f - lumi.user.position;
            return Vector3.Angle(lumi.user.forward, d) < GazeAngle;
        }

        void Update()
        {
            if (heardUntil > 0 && Time.time > heardUntil) { heard.text = ""; heardUntil = 0; }
            if (OVRInput.GetDown(OVRInput.RawButton.B))
            {
                on = !on;
                if (on) StartMic(); else StopMic();
                brain.StartCoroutine(brain.Speak(on ? "Figyelek!" : "Most nem figyelek."));
            }
            if (mic == null) return;
            int pos = Microphone.GetPosition(null), n = (pos - read + mic.samples) % mic.samples;
            if (n == 0) return;
            if (n != buffer.Length) buffer = new float[n];
            mic.GetData(buffer, read);
            read = pos;
            // a saját hangját és a feldolgozás alatti zajt nem hallgatja
            if (lumi.Talking || lumi.Noisy) deafUntil = Time.time + 0.3f;
            if (sending || Time.time < deafUntil) { gate.Reset(); return; }

            if (Time.time > nextLog)
            {
                Debug.Log($"LUMI_FUL hangerő={gate.Peak:F4} zaj={gate.Noise:F4}");
                gate.Peak = 0;
                nextLog = Time.time + 5;
            }
            bool before = gate.Speaking;
            var said = gate.Feed(buffer, n);
            if (gate.Speaking && !before) attentive = LooksAtLumi() || Time.time < talkUntil;
            if (said != null) StartCoroutine(Send(said));
        }

        IEnumerator Send(float[] said)
        {
            sending = true;
            lumi.Listening = attentive;
            string text = null;
            yield return Transcribe(brain.server, SpeechGate.ToWav(said), t => text = t);
            lumi.Listening = false;
            sending = false;
            bool mine = attentive || LooksAtLumi() || text != null && SaysName(text);
            float level = Loudness(said);
            bool maybe = mine || level > WearerLevel;           // a tévé és a távoli beszéd ennél jóval halkabb
            Debug.Log($"LUMI_HALLOTTA nekem={mine} talán={maybe} szint={level:F3} hossz={said.Length / (float)SpeechGate.Rate:F1}s: {text ?? "(nincs válasz a fültől)"}");
            if (string.IsNullOrWhiteSpace(text)) yield break;
            if (heard != null)
            {
                // ha nem vette magára, az is látszik, így nem tűnik elromlottnak
                heard.text = LumiCharacter.Wrap(maybe ? "Te: " + text : "(nézz rám, ha nekem mondod: " + text + ")", 46);
                heardUntil = Time.time + 5;
            }
            if (!maybe) yield break;
            if (mine) talkUntil = Time.time + TalkSeconds;
            brain.Hear(text, mine);
        }

        /// A leghangosabb 0,3 másodperc átlagos hangereje.
        public static float Loudness(float[] x)
        {
            const int n = 4800;
            float best = 0;
            for (int i = 0; i + n <= x.Length; i += n / 2)
            {
                float sum = 0;
                for (int j = i; j < i + n; j++) sum += x[j] * x[j];
                best = Mathf.Max(best, Mathf.Sqrt(sum / n));
            }
            return best;
        }

        public static IEnumerator Transcribe(string server, byte[] wav, Action<string> done)
        {
            using var req = new UnityWebRequest(server + "/hear", "POST");
            req.uploadHandler = new UploadHandlerRaw(wav);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "audio/wav");
            req.timeout = 30;
            yield return req.SendWebRequest();
            string text = null;
            if (req.result == UnityWebRequest.Result.Success)
                try { text = JsonUtility.FromJson<Heard>(req.downloadHandler.text)?.text; }
                catch (ArgumentException) { }
            done(text);
        }
    }
}
