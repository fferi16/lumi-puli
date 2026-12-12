using UnityEngine;

namespace Lumi
{
    /// Rámutatás a padlóra kontrollerrel (ravasz) vagy csupasz kézzel (csippentés).
    /// A jobb kontroller A gombja hologram és plüss között vált.
    public class LumiPointer : MonoBehaviour
    {
        public LumiBrain brain;
        public LumiRoom room;
        public OVRCameraRig rig;
        public OVRHand leftHand, rightHand;
        public LineRenderer line;
        public Transform marker;
        public Material hologram;
        public LumiProps props;
        public Transform[] grab;               // csippentési pontok: bal, jobb
        public LumiMenu menu;
        public TextMesh label;                 // a megmutatott bútor neve

        static readonly int Holo = Shader.PropertyToID("_Hologram");
        bool wasPinching;
        float holo, holoWanted;

        void Start()
        {
            hologram.SetFloat(Holo, 0);         // alapból valódi színeiben látszik; az A gomb hologramra vált
            line.enabled = false;
            if (label != null) label.gameObject.SetActive(false);
            marker.gameObject.SetActive(false);
        }

        /// A sugár hol éri el a padlót (legfeljebb 8 méterre).
        public static bool HitFloor(Ray ray, float floorY, out Vector3 point)
        {
            point = default;
            if (ray.direction.y > -0.05f) return false;
            float d = (floorY - ray.origin.y) / ray.direction.y;
            if (d <= 0 || d > 8) return false;
            point = ray.GetPoint(d);
            return true;
        }

        bool GetRay(out Ray ray, out bool pressed)
        {
            foreach (var h in new[] { rightHand, leftHand })
                if (h != null && h.IsTracked && h.IsPointerPoseValid)
                {
                    ray = new Ray(h.PointerPose.position, h.PointerPose.forward);
                    bool pinch = h.GetFingerIsPinching(OVRHand.HandFinger.Index);
                    pressed = pinch && !wasPinching;
                    wasPinching = pinch;
                    return true;
                }
            wasPinching = false;
            foreach (var (c, anchor) in new[] { (OVRInput.Controller.RTouch, rig.rightControllerAnchor),
                                                (OVRInput.Controller.LTouch, rig.leftControllerAnchor) })
                if (OVRInput.IsControllerConnected(c))
                {
                    ray = new Ray(anchor.position, anchor.forward);
                    pressed = OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, c);
                    return true;
                }
            ray = default;
            pressed = false;
            return false;
        }

        /// Hol van és mit markol a két kéz: csupasz kézzel csippentés, kontrollerrel a markoló gomb vagy a ravasz.
        void Grab()
        {
            for (int i = 0; i < 2; i++)
            {
                var h = i == 0 ? leftHand : rightHand;
                var c = i == 0 ? OVRInput.Controller.LTouch : OVRInput.Controller.RTouch;
                bool hand = h != null && h.IsTracked, pad = !hand && OVRInput.IsControllerConnected(c);
                grab[i].gameObject.SetActive(hand || pad);
                if (hand)
                {
                    if (h.IsPointerPoseValid) grab[i].position = h.PointerPose.position;
                    grab[i].rotation = h.transform.rotation;
                    // elengedni kicsit nehezebb, mint megfogni, így nem esik ki a kezéből
                    float pinch = h.GetFingerPinchStrength(OVRHand.HandFinger.Index);
                    props.gripping[i] = h.GetFingerIsPinching(OVRHand.HandFinger.Index) || props.gripping[i] && pinch > 0.35f;
                }
                else if (pad)
                {
                    var a = i == 0 ? rig.leftControllerAnchor : rig.rightControllerAnchor;
                    grab[i].SetPositionAndRotation(a.position + a.forward * 0.03f, a.rotation);
                    props.gripping[i] = OVRInput.Get(OVRInput.Axis1D.PrimaryHandTrigger, c) > 0.5f
                                        || OVRInput.Get(OVRInput.Axis1D.PrimaryIndexTrigger, c) > 0.5f;
                }
                else props.gripping[i] = false;
            }
        }

        void Update()
        {
            if (props != null) Grab();
            if (OVRInput.GetDown(OVRInput.RawButton.A)) holoWanted = 1 - holoWanted;
            holo = Mathf.MoveTowards(holo, holoWanted, 2 * Time.deltaTime);
            hologram.SetFloat(Holo, holo);

            bool pressed = false, show = false, onMenu = false;
            Vector3 hit = default;
            string thing = "";
            bool aimed = GetRay(out var ray, out pressed);
            if (aimed && menu != null && menu.Aim(ray, pressed, out hit))
            {
                onMenu = true;
                line.SetPosition(0, ray.origin);
                line.SetPosition(1, hit);
            }
            else if (aimed && room.Ready)
            {
                bool floor = HitFloor(ray, room.FloorY, out hit);
                // bútorra mutat, ha az közelebb van, mint a padló
                if (room.Pointed(ray, out var name, out var at) && (!floor || (at - ray.origin).sqrMagnitude < (hit - ray.origin).sqrMagnitude))
                {
                    thing = name;
                    hit = at;
                }
                show = floor || thing.Length > 0;
                line.SetPosition(0, ray.origin);
                line.SetPosition(1, hit);
                marker.position = hit + Vector3.up * 0.01f;
            }
            // tárgyat fog vagy épp megfogna: ilyenkor nem küldi sehová Lumit
            if (props != null && (props.HeldByUser || props.InReach(0) || props.InReach(1))) show = false;
            if (!show) thing = "";
            line.enabled = show || onMenu;
            marker.gameObject.SetActive(show && thing.Length == 0);
            brain.Pointing = thing;
            if (label != null)
            {
                label.gameObject.SetActive(thing.Length > 0);
                if (thing.Length > 0)
                {
                    label.text = thing;
                    label.transform.position = hit + Vector3.up * 0.07f;
                    label.transform.rotation = Quaternion.LookRotation(label.transform.position - rig.centerEyeAnchor.position);
                }
            }
            if (show && pressed)
            {
                if (thing.Length > 0) brain.PointedAt(thing);
                else brain.SendTo(hit);
            }
        }
    }
}
