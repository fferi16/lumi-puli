using UnityEngine;

namespace Lumi
{
    /// A tárgyak hangjai: mind helyben számolt, hangfájl nem kell.
    public static class PropSound
    {
        const int Rate = 24000;

        static AudioClip Clip(string name, float[] x)
        {
            float top = 0.01f;
            foreach (var s in x) top = Mathf.Max(top, Mathf.Abs(s));
            for (int i = 0; i < x.Length; i++) x[i] *= 0.7f / top;
            var c = AudioClip.Create(name, x.Length, 1, Rate, false);
            c.SetData(x, 0);
            return c;
        }

        /// Pengetett húr (Karplus–Strong).
        static void Pluck(float[] x, float at, float freq, float loud, System.Random rnd)
        {
            int n = Mathf.RoundToInt(Rate / freq), start = (int)(at * Rate);
            var ring = new float[n];
            for (int i = 0; i < n; i++) ring[i] = (float)rnd.NextDouble() * 2 - 1;
            for (int i = 0; i < Rate * 1.6f && start + i < x.Length; i++)
            {
                int k = i % n;
                float s = ring[k];
                ring[k] = 0.996f * 0.5f * (s + ring[(k + 1) % n]);
                x[start + i] += s * loud;
            }
        }

        static float Note(int semi) => 261.63f * Mathf.Pow(2, semi / 12f);

        public const float Beat = 0.3f;
        // Boci, boci tarka (népdal): félhangok c'-től, és hossz ütemben
        static readonly (int n, int d)[] Boci = {
            (0,1),(4,1),(0,1),(4,1),(7,2),(7,2), (0,1),(4,1),(0,1),(4,1),(7,2),(7,2),
            (12,1),(11,1),(9,1),(7,1),(5,2),(9,2), (7,1),(5,1),(4,1),(2,1),(0,2),(0,2) };

        public static AudioClip Guitar()
        {
            var x = new float[(int)(Rate * (32 * Beat + 1.4f))];
            var rnd = new System.Random(3);
            float t = 0;
            int beat = 0;
            foreach (var (n, d) in Boci)
            {
                Pluck(x, t, Note(n), 1, rnd);
                if (beat % 4 == 0)                     // kíséret: C-dúr, a harmadik sor végén F, a negyediknél G
                {
                    var chord = beat == 20 ? new[] { -7, -3, 0 } : beat == 24 ? new[] { -5, -1, 2 } : new[] { -12, -8, -5 };
                    for (int i = 0; i < 3; i++) Pluck(x, t + 0.02f * i, Note(chord[i]), 0.45f, rnd);
                }
                t += d * Beat;
                beat += d;
            }
            return Clip("Gitár", x);
        }

        public static AudioClip Drums()
        {
            var x = new float[(int)(Rate * (24 * Beat + 0.6f))];
            var rnd = new System.Random(5);
            for (int b = 0; b < 48; b++)
            {
                int at = (int)(b * Beat / 2 * Rate), k = b % 8;
                bool low = k is 0 or 3 or 4, snap = k is 2 or 6 || b >= 44;
                for (int i = 0; i < Rate * 0.25f && at + i < x.Length; i++)
                {
                    float s = i / (float)Rate, noise = (float)rnd.NextDouble() * 2 - 1;
                    if (low) x[at + i] += Mathf.Sin(2 * Mathf.PI * (60 * s + 2 * (1 - Mathf.Exp(-s * 30)))) * Mathf.Exp(-s * 14);
                    if (snap) x[at + i] += 0.6f * noise * Mathf.Exp(-s * 24);
                    x[at + i] += 0.12f * noise * Mathf.Exp(-s * 80);
                }
            }
            return Clip("Dob", x);
        }

        /// Csilingelés varázsláskor.
        public static AudioClip Chime()
        {
            var x = new float[(int)(Rate * 1.1f)];
            int[] notes = { 12, 16, 19, 24 };
            for (int k = 0; k < 4; k++)
                for (int i = (int)(k * 0.08f * Rate); i < x.Length; i++)
                {
                    float s = i / (float)Rate - k * 0.08f;
                    x[i] += Mathf.Sin(2 * Mathf.PI * Note(notes[k]) * s) * Mathf.Exp(-s * 6);
                }
            return Clip("Varázslat", x);
        }

        /// Rövid, tompa hang: pattanás vagy harapás.
        public static AudioClip Thud(float freq, float noise)
        {
            var x = new float[(int)(Rate * 0.18f)];
            var rnd = new System.Random(7);
            for (int i = 0; i < x.Length; i++)
            {
                float s = i / (float)Rate;
                x[i] = (Mathf.Sin(2 * Mathf.PI * freq * s * (1 - s)) + noise * ((float)rnd.NextDouble() * 2 - 1)) * Mathf.Exp(-s * 26);
            }
            return Clip("Puff", x);
        }
    }
}
