using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace Lumi
{
    /// Megkeresi Lumi agyát. Elsőként a szemüvegen, a Termuxban futót használja, és ha kell, el is indítja;
    /// ha az nem tud felelni, a gépen futó veszi át.
    public class LumiHome : MonoBehaviour
    {
        [Serializable]
        class Health { public bool ok = false, ready = false; }

        public const string Local = "http://127.0.0.1:8791", Pc = "http://127.0.0.1:8790";
        const string TermuxPermission = "com.termux.permission.RUN_COMMAND";
        public LumiBrain brain;
        public LumiRoom room;
        float launched;

        /// 0: nem fut, 1: fut, de a Claude nem elérhető, 2: kész
        /// waiting: a szemüveg agya épp indul; addig nem vált a gépre, mert annak más a hangja.
        public static string Choose(int local, int pc, bool waiting = false) => waiting || local == 2 || local >= pc && local > 0 ? Local : Pc;

        IEnumerator Start()
        {
            float nextLaunch = 0;
            string last = "";
#if UNITY_ANDROID && !UNITY_EDITOR
            launched = Time.realtimeSinceStartup;      // rögtön indítani fogja
#endif
            while (true)
            {
                int local = 0, pc = 0;
                yield return Probe(Local, s => local = s);
                if (local < 2) yield return Probe(Pc, s => pc = s);
                bool waiting = local < 2 && launched > 0 && Time.realtimeSinceStartup - launched < 60;
                brain.server = Choose(local, pc, waiting);
                brain.Awakened = local == 2 || !waiting && (pc > 0 || Time.realtimeSinceStartup > 60);
                string now = $"{brain.server} szemüveg={local} gép={pc}";
                if (now != last) Debug.Log("LUMI_AGY " + (last = now));
                if (local == 0 && Time.realtimeSinceStartup > nextLaunch)
                {
                    nextLaunch = Time.realtimeSinceStartup + 45;
                    yield return Launch();
                }
                yield return new WaitForSecondsRealtime(local == 2 ? 10 : 4);
            }
        }

        static IEnumerator Probe(string server, Action<int> done)
        {
            using var req = UnityWebRequest.Get(server + "/health");
            req.timeout = 3;
            yield return req.SendWebRequest();
            int state = 0;
            if (req.result == UnityWebRequest.Result.Success)
                try { var h = JsonUtility.FromJson<Health>(req.downloadHandler.text); state = h.ready ? 2 : h.ok ? 1 : 0; }
                catch (ArgumentException) { }
            done(state);
        }

        IEnumerator Launch()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // egyszerre csak egy engedélyablak lehet: előbb a szoba és a mikrofon
            while (!room.Ready || !UnityEngine.Android.Permission.HasUserAuthorizedPermission(
                       UnityEngine.Android.Permission.Microphone)) yield return new WaitForSeconds(1);
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(TermuxPermission))
            {
                UnityEngine.Android.Permission.RequestUserPermission(TermuxPermission);
                for (int i = 0; i < 30 && !UnityEngine.Android.Permission.HasUserAuthorizedPermission(TermuxPermission); i++)
                    yield return new WaitForSeconds(1);
                if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(TermuxPermission)) yield break;
            }
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var intent = new AndroidJavaObject("android.content.Intent", "com.termux.RUN_COMMAND");
                using var a = intent.Call<AndroidJavaObject>("setClassName", "com.termux", "com.termux.app.RunCommandService");
                using var b = intent.Call<AndroidJavaObject>("putExtra", "com.termux.RUN_COMMAND_PATH",
                    "/data/data/com.termux/files/home/.lumi/start.sh");
                using var c = intent.Call<AndroidJavaObject>("putExtra", "com.termux.RUN_COMMAND_BACKGROUND", true);
                using var d = activity.Call<AndroidJavaObject>("startForegroundService", intent);
                Debug.Log("LUMI_AGY indítás a szemüvegen: " + (d != null));
            }
            catch (Exception e) { launched = 0; Debug.Log("LUMI_AGY nem indítható: " + e.Message); }
#endif
            yield break;
        }
    }
}
