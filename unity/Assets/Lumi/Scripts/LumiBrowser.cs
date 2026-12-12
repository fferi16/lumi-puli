using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Lumi
{
    /// Weboldal Lumi tabletjén. A lapot a szemüveg saját böngészőmotorja tölti be, ez csak a képét veszi át.
    public class LumiBrowser : MonoBehaviour
    {
        const int W = 1024, H = 768;
        public const float IdleClose = 240;        // ennyi mp után magától elteszi
        public Texture2D Page { get; private set; }
        public bool Active { get; private set; }
        public bool HasPage { get; private set; }  // jött már kép
        public float LastUsed { get; private set; }

        AndroidJavaObject web;
        float nextPoll;

        public string Info => Active && web != null ? web.Call<string>("getInfo") ?? "" : "";
        public string Title => Info.Split('\n')[0];
        public string Error => web != null ? web.Call<string>("getError") ?? "" : "";
        public bool Loading => web != null && web.Call<bool>("isLoading");

        /// Csak nyilvános https-cím nyitható meg.
        public static bool Allowed(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && u.HostNameType == UriHostNameType.Dns
            && u.Host.Contains('.') && !new[] { ".local", ".localhost", ".lan", ".internal" }.Any(u.Host.EndsWith);

        void Prepare()
        {
            if (Page == null) Page = new Texture2D(W, H, TextureFormat.RGBA32, true) { filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            if (Active) return;
            Page.SetPixels32(Enumerable.Repeat(new Color32(245, 247, 250, 255), W * H).ToArray());
            Page.Apply(true);
            HasPage = false;
        }

        public bool Open(string url)
        {
            if (!Allowed(url)) return false;
            Prepare();
            Active = true;
            Touch();
#if UNITY_ANDROID && !UNITY_EDITOR
            if (web == null)
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                web = new AndroidJavaObject("com.lumi.puli.LumiWeb", activity);
            }
            web.Call("open", url);
#endif
            return true;
        }

        public void Touch() => LastUsed = Time.time;
        public void Scroll(float screens) { Touch(); web?.Call("scroll", screens); }
        public void Back() { Touch(); web?.Call("back"); }
        public void Link(string words) { Touch(); web?.Call("clearError"); web?.Call("link", words); }

        public void Close()
        {
            if (!Active) return;
            Active = HasPage = false;
            web?.Call("close");
        }

        public IEnumerator WaitLoaded(float timeout = 15)
        {
            yield return new WaitForSeconds(0.4f);
            for (float end = Time.time + timeout; Time.time < end && Error.Length == 0 && (Loading || web != null && !HasPage);)
                yield return new WaitForSeconds(0.2f);
            yield return new WaitForSeconds(0.7f);
        }

        public IEnumerator ReadText(Action<string> done)
        {
            Touch();
            string text = "";
            if (web != null)
            {
                web.Call("requestText");
                text = null;
                for (float end = Time.time + 4; text == null && Time.time < end;)
                {
                    yield return new WaitForSeconds(0.1f);
                    text = web.Call<string>("getText");
                }
            }
            done(text ?? "");
        }

        void Update()
        {
            if (!Active || web == null || Time.time < nextPoll) return;
            nextPoll = Time.time + 0.25f;
            var frame = web.Call<sbyte[]>("takeFrame");
            if (frame == null || frame.Length != W * H * 4) return;
            Page.SetPixelData(frame, 0);
            Page.Apply(true);
            HasPage = true;
        }

        void OnDestroy() { web?.Call("close"); web?.Dispose(); }
    }
}
