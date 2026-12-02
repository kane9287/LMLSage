using System;
using System.IO;
using System.Text;

namespace LmlSage
{
    /// The owl's "hoo hoo-HOOO", synthesised on the spot (no sound files): a soft, breathy tone with a little
    /// vibrato and room echo. Each skin flavour has its own voice — a canyon echo for Frontier and an 8-bit
    /// chiptune hoot for Underground.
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
            double pitch = (west ? 0.86 : 1.0) * (0.96 + r.NextDouble() * 0.08);
            double f = 405 * pitch;
            // "hoo  hoo-HOOOO", or now and then "hoo  hoo  hoo-HOOOO"
            var notes = new System.Collections.Generic.List<Note>();
            double t = 0.03;
            int lead = r.Next(5) == 0 ? 2 : 1;
            for (int i = 0; i < lead; i++) { notes.Add(new Note { Start = t, Len = 0.15, F0 = f * 0.97, F1 = f * 0.95, Amp = 0.62 }); t += 0.15 + 0.11; }
            notes.Add(new Note { Start = t, Len = 0.12, F0 = f * 1.0, F1 = f * 1.02, Amp = 0.7 }); t += 0.12 + 0.04;
            notes.Add(new Note { Start = t, Len = 0.62, F0 = f * 1.06, F1 = f * 0.94, Amp = 1.0 }); t += 0.62;
            double total = t + (west ? 1.1 : hack ? 0.35 : 0.55);
            int n = (int)(total * Rate);
            var y = new double[n];

            if (hack) Chip(y, notes, r); else Voice(y, notes, r);

            // room: a soft echo (Frontier: a canyon)
            if (west) { Echo(y, 0.19, 0.34); Echo(y, 0.37, 0.18); Echo(y, 0.045, 0.22); }
            else if (hack) Echo(y, 0.125, 0.3);
            else { Echo(y, 0.055, 0.26); Echo(y, 0.093, 0.16); Echo(y, 0.141, 0.1); }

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

        /// A breathy owl voice: fundamental with a little of the 2nd and 3rd harmonic, pitch glide, vibrato,
        /// a puff of air on each onset, and a gentle low-pass.
        static void Voice(double[] y, System.Collections.Generic.List<Note> notes, Random r)
        {
            double lp = 0, nlp1 = 0, nlp2 = 0;
            foreach (var nt in notes)
            {
                int s0 = (int)(nt.Start * Rate), len = (int)(nt.Len * Rate), rel = (int)(0.16 * Rate);
                double ph = 0, vibPh = r.NextDouble() * 6.28;
                for (int i = -(int)(0.02 * Rate); i < len + rel; i++)
                {
                    int k = s0 + i; if (k < 0 || k >= y.Length) continue;
                    double u = Math.Max(0, Math.Min(1, i / (double)len));
                    double fr = nt.F0 + (nt.F1 - nt.F0) * (u * u * (3 - 2 * u));
                    vibPh += 2 * Math.PI * 4.8 / Rate;
                    fr *= 1 + 0.006 * Math.Sin(vibPh) * Math.Min(1, i / (0.12 * Rate));
                    ph += 2 * Math.PI * fr / Rate;
                    double env;
                    if (i < 0) env = 0;
                    else if (i < 0.05 * Rate) { double a = i / (0.05 * Rate); env = Math.Sin(a * Math.PI / 2); env *= env; }
                    else if (i < len) env = 1 - 0.12 * (i - 0.05 * Rate) / len;
                    else env = 0.88 * Math.Exp(-(i - len) / (0.045 * Rate));
                    double tone = Math.Sin(ph) + 0.22 * Math.Sin(2 * ph + 0.4) + 0.05 * Math.Sin(3 * ph + 1.1);
                    // breath: band-limited noise, strongest on the "h"
                    double wn = r.NextDouble() * 2 - 1;
                    nlp1 += (wn - nlp1) * 0.30; nlp2 += (nlp1 - nlp2) * 0.06;
                    double breath = (nlp1 - nlp2) * (i < 0.05 * Rate ? 0.40 * (1 - Math.Max(0, i) / (0.05 * Rate)) + 0.04 : 0.04);
                    double hEnv = i < 0 ? (i + 0.02 * Rate) / (0.02 * Rate) : 1;
                    double v = (tone * env + breath * hEnv * Math.Max(env, i < 0 ? 1 : 0)) * nt.Amp;
                    lp += (v - lp) * 0.38;
                    y[k] += lp;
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
