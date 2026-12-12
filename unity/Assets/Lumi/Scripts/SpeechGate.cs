using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Lumi
{
    /// Beszéd kivágása a folyamatos mikrofonhangból: hangerő alapján nyit, csendre zár.
    public class SpeechGate
    {
        public const int Rate = 16000, Frame = 480;             // 30 ms
        const int PreRoll = 14, OpenAfter = 4, CloseAfter = 30; // keretben: 0,4 mp / 0,12 mp / 0,9 mp
        const int MinVoiced = 9, MaxFrames = 333;               // 0,27 mp / 10 mp

        readonly List<float> audio = new();
        readonly List<float> frame = new(Frame);
        int loud, quiet, voiced, frames;
        float noise = 0.004f;

        public float Noise => noise;
        public float Peak;                   // a legutóbbi leghangosabb keret, méréshez

        public bool Speaking { get; private set; }

        public void Reset()
        {
            audio.Clear();
            frame.Clear();
            loud = quiet = voiced = frames = 0;
            Speaking = false;
        }

        /// Befejezett mondat esetén visszaadja a hangját, egyébként null.
        public float[] Feed(float[] samples, int count)
        {
            float[] done = null;
            for (int i = 0; i < count; i++)
            {
                frame.Add(samples[i]);
                if (frame.Count < Frame) continue;
                done = OnFrame() ?? done;
                frame.Clear();
            }
            return done;
        }

        float[] OnFrame()
        {
            float sum = 0;
            foreach (var s in frame) sum += s * s;
            float rms = (float)Math.Sqrt(sum / Frame);
            Peak = Math.Max(Peak, rms);
            bool on = rms > Math.Max(noise * 3, 0.008f);
            // a háttérzajt csendben gyorsan, hangosban nagyon lassan követi, így állandó zajhoz is alkalmazkodik
            noise += (rms - noise) * (on ? 0.003f : 0.05f);
            audio.AddRange(frame);
            if (!Speaking)
            {
                loud = on ? loud + 1 : 0;
                int keep = PreRoll * Frame;
                if (audio.Count > keep) audio.RemoveRange(0, audio.Count - keep);
                if (loud < OpenAfter) return null;
                Speaking = true;
                voiced = loud;
                quiet = frames = 0;
                return null;
            }
            frames++;
            if (on) { voiced++; quiet = 0; } else quiet++;
            if (quiet < CloseAfter && frames < MaxFrames) return null;
            var result = voiced >= MinVoiced ? audio.ToArray() : null;
            float keepNoise = noise;
            audio.Clear();
            loud = quiet = voiced = frames = 0;
            Speaking = false;
            noise = keepNoise;
            return result;
        }

        public static byte[] ToWav(float[] samples)
        {
            var m = new MemoryStream(44 + samples.Length * 2);
            var w = new BinaryWriter(m);
            w.Write(Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + samples.Length * 2);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(Rate);
            w.Write(Rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data"));
            w.Write(samples.Length * 2);
            foreach (var s in samples) w.Write((short)(Math.Clamp(s, -1f, 1f) * 32767));
            return m.ToArray();
        }
    }
}
