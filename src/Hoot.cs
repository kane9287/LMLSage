using System;
using System.IO;
using System.Text;

namespace LmlSage
{
    /// The owl's call, synthesised on the spot (no sound files): a great horned owl's deep "hoo — h'hoo-hoo — hooo — hooo",
    /// a round tone with a soft swell and a short woodland echo. Frontier hoots into a canyon; Underground hoots in 8-bit.
    public static class Hoot
    {
        const int Rate = 22050;
        static System.Media.SoundPlayer player;
        static readonly Random rnd = new Random();

        public static void Play(string flavor)
        {
            try
            {
                var wav = Wav(flavor, rnd.Next());
                if (player != null) { try { player.Stop(); } catch { } player.Dispose(); }
                player = new System.Media.SoundPlayer(new MemoryStream(wav));
                player.Play();
            }
            catch { }   // no sound device: stay quiet
        }

        struct Note { public double Start, Len, F0, F1, Amp; }

        public static byte[] Wav(string flavor, int seed)
        {
            var r = new Random(seed);
            bool hack = flavor == "hack", west = flavor == "western";
            // A great horned owl: a deep, round, almost pure tone in a stuttered rhythm,
            //   hoo — h'hoo-hoo — hooo — hooo
            double f = (west ? 0.9 : 1.0) * (hack ? 1.6 : 1.0) * (300 + r.NextDouble() * 24);
            var notes = new System.Collections.Generic.List<Note>();
            double t = 0.04;
            Action<double, double, double, double> add = (len, f0, f1, amp) => { notes.Add(new Note { Start = t, Len = len, F0 = f0, F1 = f1, Amp = amp }); };
            add(0.34, f * 0.98, f * 0.95, 0.85); t += 0.34 + 0.30;
            add(0.13, f * 1.00, f * 1.03, 0.75); t += 0.13 + 0.05;
            add(0.17, f * 1.04, f * 1.00, 0.90); t += 0.17 + 0.30;
            add(0.42, f * 1.00, f * 0.94, 1.00); t += 0.42 + 0.28;
            if (r.Next(3) > 0) { add(0.40, f * 0.98, f * 0.92, 0.85); t += 0.40; }
            double total = t + (west ? 1.2 : hack ? 0.35 : 0.8);
            int n = (int)(total * Rate);
            var y = new double[n];

            if (hack) Chip(y, notes, r); else Voice(y, notes, r);

            // place: woods at night (short diffuse tail); Frontier: a canyon
            if (west) { Echo(y, 0.21, 0.32); Echo(y, 0.43, 0.17); Echo(y, 0.05, 0.2); }
            else if (hack) Echo(y, 0.125, 0.3);
            else { Echo(y, 0.031, 0.22); Echo(y, 0.047, 0.18); Echo(y, 0.071, 0.14); Echo(y, 0.113, 0.1); Echo(y, 0.173, 0.07); }

            double hpIn = 0, hpOut = 0;                                                   // gentle high-pass: no DC, no rumble
            for (int i = 0; i < n; i++) { double v = y[i]; hpOut = 0.995 * (hpOut + v - hpIn); hpIn = v; y[i] = hpOut; }
            double peak = 1e-9; foreach (var v in y) peak = Math.Max(peak, Math.Abs(v));
            double g = 0.72 / peak;
            int fade = Rate / 20;
            var pcm = new short[n];
            for (int i = 0; i < n; i++)
            {
                double v = y[i] * g; if (i > n - fade) v *= (n - i) / (double)fade;
                pcm[i] = (short)Math.Max(-32767, Math.Min(32767, v * 32767));
            }
            return ToWav(pcm);
        }

        /// The owl's voice: nearly a pure tone (a touch of 2nd harmonic), swelling in softly and dying away,
        /// a small upward scoop at the start of each note, a slow pitch sag, faint breath, and a strong low-pass.
        static void Voice(double[] y, System.Collections.Generic.List<Note> notes, Random r)
        {
            double lp1 = 0, lp2 = 0, n1 = 0, n2 = 0;
            foreach (var nt in notes)
            {
                int s0 = (int)(nt.Start * Rate), len = (int)(nt.Len * Rate), rel = (int)(0.12 * Rate), att = (int)(Math.Min(0.07, nt.Len * 0.35) * Rate);
                double ph = 0, vib = r.NextDouble() * 6.28;
                for (int i = 0; i < len + rel; i++)
                {
                    int k = s0 + i; if (k >= y.Length) break;
                    double u = Math.Min(1, i / (double)len);
                    double fr = nt.F0 + (nt.F1 - nt.F0) * u;
                    fr *= 1 - 0.05 * Math.Exp(-i / (0.025 * Rate));                       // scoop up into the note
                    vib += 2 * Math.PI * 5.5 / Rate; fr *= 1 + 0.004 * Math.Sin(vib);
                    ph += 2 * Math.PI * fr / Rate;
                    double env;
                    if (i < att) { double a = i / (double)att; env = a * a * (3 - 2 * a); }
                    else if (i < len) env = 1 - 0.25 * (i - att) / (double)Math.Max(1, len - att);
                    else env = 0.75 * Math.Exp(-(i - len) / (0.035 * Rate));
                    double tone = Math.Sin(ph) + 0.12 * Math.Sin(2 * ph + 0.3) + 0.02 * Math.Sin(3 * ph);
                    double wn = r.NextDouble() * 2 - 1; n1 += (wn - n1) * 0.12; n2 += (n1 - n2) * 0.05;
                    double breath = (n1 - n2) * (i < att ? 0.25 : 0.05);
                    double v = (tone + breath) * env * nt.Amp;
                    lp1 += (v - lp1) * 0.22; lp2 += (lp1 - lp2) * 0.35;                    // muffled, "through feathers"
                    y[k] += lp2;
                }
            }
        }

        /// The Underground voice: a pulse wave with a fast arpeggio slide, 4-bit steps and a low sample rate.
        static void Chip(double[] y, System.Collections.Generic.List<Note> notes, Random r)
        {
            foreach (var nt in notes)
            {
                int s0 = (int)(nt.Start * Rate), len = (int)(nt.Len * Rate), rel = (int)(0.06 * Rate);
                double ph = 0, hold = 0;
                for (int i = 0; i < len + rel; i++)
                {
                    int k = s0 + i; if (k >= y.Length) break;
                    double u = i / (double)len;
                    double fr = (nt.F0 * 2) + (nt.F1 * 2 - nt.F0 * 2) * Math.Min(1, u);
                    if (i < 0.04 * Rate) fr *= new[] { 1.0, 1.26, 1.5 }[(i / 300) % 3];      // arpeggio blip on the attack
                    fr *= 1 + 0.012 * Math.Sign(Math.Sin(2 * Math.PI * 7 * i / Rate));   // 8-bit vibrato
                    ph += fr / Rate; ph -= Math.Floor(ph);
                    double env = i < len ? 1 - 0.3 * u : Math.Max(0, 1 - (i - len) / (double)rel) * 0.7;
                    env = Math.Round(env * 15) / 15;                                      // 4-bit volume
                    double sq = ph < 0.25 ? 0.75 : -0.25;                                // 25% pulse, centred on zero
                    if (i % 3 == 0) hold = sq * env * nt.Amp * 0.6;                       // ~7 kHz sample-and-hold
                    y[k] += hold;
                }
            }
        }

        static void Echo(double[] y, double delay, double gain)
        {
            int d = (int)(delay * Rate);
            for (int i = d; i < y.Length; i++) y[i] += y[i - d] * gain;
        }

        static byte[] ToWav(short[] pcm)
        {
            var ms = new MemoryStream(); var w = new BinaryWriter(ms);
            int data = pcm.Length * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + data); w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(data);
            foreach (var s in pcm) w.Write(s);
            w.Flush(); return ms.ToArray();
        }
    }
}
