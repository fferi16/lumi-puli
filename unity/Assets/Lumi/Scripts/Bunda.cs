using UnityEngine;

namespace Lumi
{
    /// A zsinóros bunda lengése: egy rugóra kötött pont követi a testet, a lemaradását kapja meg a shader.
    public class Bunda : MonoBehaviour
    {
        public Renderer skin;
        public Transform body;                  // ezt követi (a járás ringását, az ugrást is érzi)
        public float stiffness = 42, damping = 5.5f, limit = 0.1f;
        public Vector3 Sway { get; private set; }
        static readonly int SwayId = Shader.PropertyToID("_Sway"), CenterId = Shader.PropertyToID("_SwayCenter");
        Vector3 pos, vel;
        float yaw, yawVel;
        bool started;
        static readonly int RestId = Shader.PropertyToID("_FurRest"), TiltId = Shader.PropertyToID("_FurTilt");
        Quaternion meshRest, bodyRest, lag = Quaternion.identity;
        public float follow = 14, maxLag = 24;  // ilyen gyorsan érik utol a zsinórok a testet, és legfeljebb ennyi fokkal maradnak le
        static readonly int FlareId = Shader.PropertyToID("_FurFlare");
        Quaternion lastTilt = Quaternion.identity;
        float flare;
        public float Flare => flare;
        float scale = 1;
        public Quaternion Tilt { get; private set; } = Quaternion.identity;

        void Awake()
        {
            // a csontok itt még alaphelyzetben állnak
            meshRest = Quaternion.Inverse(transform.rotation) * skin.transform.rotation;
            bodyRest = body != null ? Quaternion.Inverse(transform.rotation) * body.rotation : Quaternion.identity;
            scale = skin.transform.lossyScale.x;
        }

        void LateUpdate()
        {
            var target = body != null ? body.position : transform.position;
            float dt = Mathf.Min(Time.deltaTime, 0.04f), want = transform.eulerAngles.y;
            if (!started || (target - pos).magnitude > 0.5f) { pos = target; vel = Vector3.zero; yaw = want; yawVel = 0; started = true; }
            vel += ((target - pos) * stiffness - vel * damping) * dt;
            pos += vel * dt;
            float off = Mathf.DeltaAngle(yaw, want);
            yawVel += (off * stiffness - yawVel * damping) * dt;
            yaw += yawVel * dt;
            Sway = Vector3.ClampMagnitude(pos - target, limit);
            float twist = Mathf.Clamp(Mathf.DeltaAngle(want, yaw) * Mathf.Deg2Rad, -0.45f, 0.45f);
            Shader.SetGlobalVector(SwayId, new Vector4(Sway.x, Sway.y * 0.6f, Sway.z, twist));
            Shader.SetGlobalVector(CenterId, transform.position);
            Tilt = body != null ? body.rotation * Quaternion.Inverse(transform.rotation * bodyRest) : Quaternion.identity;
            // a zsinórok késve követik a test fordulását, és kicsit a föld felé húznak: szaltónál utánarepülnek
            lag = Quaternion.Slerp(lag, Tilt, 1 - Mathf.Exp(-follow * dt));
            float behind = Quaternion.Angle(lag, Tilt);
            if (behind > maxLag) lag = Quaternion.Slerp(Tilt, lag, maxLag / behind);       // csak kicsit maradhat le, különben kilátszana a teste
            // gyors forgásnál a zsinórok kifelé is repülnek
            float spin = dt > 0 ? Quaternion.Angle(lastTilt, Tilt) * Mathf.Deg2Rad / dt : 0;
            lastTilt = Tilt;
            flare = Mathf.Lerp(flare, Mathf.Clamp(spin * 0.011f, 0, 0.06f), 1 - Mathf.Exp(-10 * dt));
            var mid = body != null ? body.position : transform.position + Vector3.up * 0.2f;
            Shader.SetGlobalVector(FlareId, new Vector4(mid.x, mid.y, mid.z, flare));
            Shader.SetGlobalMatrix(RestId, Matrix4x4.TRS(Vector3.zero, lag * transform.rotation * meshRest, Vector3.one * scale));
            Shader.SetGlobalMatrix(TiltId, Matrix4x4.Rotate(Tilt * Quaternion.Inverse(lag)));
        }
    }
}
