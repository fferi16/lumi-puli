using System;
using System.Collections;
using System.IO;
using System.Linq;
using Meta.XR;
using UnityEngine;

namespace Lumi
{
    /// Fénykép a szemüveg kamerájával. A kamera csak a kép idejére kapcsol be, a kép a szemüvegen marad.
    public class LumiCamera : MonoBehaviour
    {
        const string Permission = "horizonos.permission.HEADSET_CAMERA";
        const int Keep = 60;
        public PassthroughCameraAccess access;
        public Func<Texture2D> fake;           // próbához, kamera nélkül

        public Texture2D Last { get; private set; }
        public string Problem { get; private set; } = "";
        static string Folder => Path.Combine(Application.persistentDataPath, "kepek");

        public IEnumerator Shoot()
        {
            Problem = "";
            Texture2D shot = null;
            if (fake != null) shot = fake();
            else
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(Permission))
                {
                    UnityEngine.Android.Permission.RequestUserPermission(Permission);
                    for (int i = 0; i < 60 && !UnityEngine.Android.Permission.HasUserAuthorizedPermission(Permission); i++)
                        yield return new WaitForSeconds(0.5f);
                    if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(Permission))
                    {
                        Problem = "Engedély kell a kamerához, anélkül nem tudok fényképezni.";
                        yield break;
                    }
                }
#endif
                access.enabled = true;
                try
                {
                    float end = Time.time + 6, settled = 0;
                    while (Time.time < end && settled < 0.7f)        // a fényerő beállásáig vár
                    {
                        if (access.IsPlaying && access.IsUpdatedThisFrame) settled += Time.deltaTime * 2;
                        yield return null;
                    }
                    while (Time.time < end && !(access.IsPlaying && access.IsUpdatedThisFrame)) yield return null;
                    if (access.IsPlaying && access.IsUpdatedThisFrame) shot = Copy();
                }
                finally { access.enabled = false; }               // megszakításkor is kikapcsol
            }
            if (shot == null) { Problem = "Most nem sikerült a kép."; yield break; }
            if (Last != null) Destroy(Last);
            Last = shot;
            Save(shot);
        }

        Texture2D Copy()
        {
            var colors = access.GetColors();
            var size = access.CurrentResolution;
            if (!colors.IsCreated || colors.Length != size.x * size.y) return null;
            var t = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false);
            t.SetPixelData(colors, 0);
            t.Apply();
            return t;
        }

        static void Save(Texture2D t)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllBytes(Path.Combine(Folder, DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".jpg"), t.EncodeToJPG(85));
                foreach (var old in Directory.GetFiles(Folder, "*.jpg").OrderByDescending(f => f).Skip(Keep)) File.Delete(old);
            }
            catch (IOException e) { Debug.Log("LUMI_KEP nem menthető: " + e.Message); }
        }

        /// Az utolsó kép, újraindítás után is.
        public Texture2D Latest()
        {
            if (Last != null || !Directory.Exists(Folder)) return Last;
            var f = Directory.GetFiles(Folder, "*.jpg").OrderByDescending(x => x).FirstOrDefault();
            if (f == null) return null;
            var t = new Texture2D(2, 2);
            if (t.LoadImage(File.ReadAllBytes(f))) Last = t; else Destroy(t);
            return Last;
        }

        /// Félbeszakított fényképezésnél se maradjon bekapcsolva a kamera.
        public void Cancel() { if (access != null) access.enabled = false; }

        void OnDisable() { if (access != null) access.enabled = false; }
    }
}
