using System;
using System.Linq;
using Meta.XR.MRUtilityKit;
using UnityEngine;

namespace Lumi
{
    /// Indítás: engedélyt kér a szobaadatokhoz, betölti őket, és mindig azt a szobát adja Luminak,
    /// amelyikben a felhasználó éppen áll. A bal kontroller X gombjával kézzel is lehet váltani.
    public class LumiApp : MonoBehaviour
    {
        const string ScenePermission = "com.oculus.permission.USE_SCENE";
        public LumiRoom room;
        public TextMesh status;
        public Transform head;

        MRUKRoom current;
        Pose builtAt;
        bool loaded, manual;
        float nextCheck, outsideSince, textUntil, movedSince;

        async void Start()
        {
            try
            {
                status.text = "A szoba betöltése…";
                if (OVRManager.instance != null) OVRManager.instance.sharpenType = OVRPlugin.LayerSharpenType.Normal;
#if UNITY_ANDROID && !UNITY_EDITOR
                if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(ScenePermission))
                {
                    UnityEngine.Android.Permission.RequestUserPermission(ScenePermission);
                    float end = Time.realtimeSinceStartup + 60;
                    while (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(ScenePermission)
                           && Time.realtimeSinceStartup < end)
                        await Awaitable.WaitForSecondsAsync(0.5f, destroyCancellationToken);
                }
#endif
                while (MRUK.Instance == null) await Awaitable.NextFrameAsync(destroyCancellationToken);
                // szobaadat hiányában maga a szemüveg ajánlja fel a beolvasást
                var result = await MRUK.Instance.LoadSceneFromDevice();
                if (this == null) return;
                if (MRUK.Instance.Rooms.Count == 0)
                {
                    status.text = "Nem látom a szobát (" + result + ").\nEngedélyezd a térbeli adatokat,\n" +
                                  "és futtasd le a szobabeolvasást.";
                    return;
                }
                // a helymeghatározás beállásáig a szobák és a fej helye is bizonytalan
                await Awaitable.WaitForSecondsAsync(1.5f, destroyCancellationToken);
                outsideSince = Time.time;
                loaded = true;
            }
            catch (OperationCanceledException) { }
        }

        static MRUKRoom[] Rooms() => MRUK.Instance.Rooms.Where(r => r != null && r.FloorAnchor != null).ToArray();

        bool Inside(MRUKRoom r)
        {
            float up = head.position.y - r.FloorAnchor.transform.position.y;      // másik emelet nem számít
            return up > -0.3f && up < 2.8f &&
                   RoomShape.Contains(LumiRoom.Outline(r), new Vector2(head.position.x, head.position.z));
        }

        void Update()
        {
            // átlátszó módban nem kell a határoló rács: szabadon lehet járni a lakásban
            if (OVRManager.instance != null) OVRManager.instance.shouldBoundaryVisibilityBeSuppressed = true;
            if (!loaded) return;
            if (textUntil > 0 && Time.time > textUntil) { status.text = ""; textUntil = 0; }
            if (OVRInput.GetDown(OVRInput.RawButton.X))
            {
                var all = Rooms();
                if (all.Length == 0) return;
                manual = true;
                Use(all[(Array.IndexOf(all, current) + 1) % all.Length], "kézi váltás");
                return;
            }
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + 0.5f;
            if (current != null && current.FloorAnchor != null)
            {
                // a szemüveg pontosította a szoba helyét: Lumi világa is vele mozdul
                var t = current.FloorAnchor.transform;
                bool moved = Vector3.Distance(t.position, builtAt.position) > 0.08f ||
                             Quaternion.Angle(t.rotation, builtAt.rotation) > 2;
                if (!moved) movedSince = Time.time;
                else if (Time.time - movedSince > 1) { Build("elmozdult"); movedSince = Time.time; }
                if (manual || Inside(current)) { outsideSince = Time.time; return; }
            }
            // több, egymást fedő beolvasásnál a részletesebb szoba nyer
            var best = Rooms().Where(Inside).OrderByDescending(r => r.Anchors.Count).FirstOrDefault();
            if (best != null)
            {
                if (current == null || Time.time - outsideSince > 1.5f) Use(best, "ebben állsz");
            }
            else if (current == null && Time.time - outsideSince > 3)
                status.text = "Ezt a helyet nem ismerem.\nÁllj a beolvasott szobába, vagy válassz\nszobát a bal kontroller X gombjával.";
        }

        void Use(MRUKRoom r, string why)
        {
            foreach (var x in Rooms())
            {
                var b = LumiRoom.Outline(x);
                Debug.Log($"LUMI_VALASZT {(x == r ? "* " : "")}{x.Anchor.Uuid} benne={Inside(x)} horgony={x.Anchors.Count} " +
                          $"padló={x.FloorAnchor.transform.position} méret={b.Max(p => p.x) - b.Min(p => p.x):F1}x" +
                          $"{b.Max(p => p.y) - b.Min(p => p.y):F1} fej={head.position} ok={why}");
            }
            bool other = current != r;
            current = r;
            outsideSince = Time.time;
            Build(why, other);
            var all = Rooms();
            status.text = $"{Array.IndexOf(all, r) + 1}. szoba a {all.Length} közül\n" +
                          (room.ThingNames.Any() ? string.Join(", ", room.ThingNames) : "bútor nélkül");
            textUntil = Time.time + 6;
        }

        void Build(string why, bool other = false)
        {
            var t = current.FloorAnchor.transform;
            builtAt = new Pose(t.position, t.rotation);
            movedSince = Time.time;
            room.BuildFromMruk(current, other);
        }
    }
}
