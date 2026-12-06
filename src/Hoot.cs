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

        /// 0..1, applied to the samples (SoundPlayer has no volume of its own). Default 10 %.
        public static double Volume = 0.10;
        /// "everything" (default: any call), "classic" (the great horned owl), "natural" (a random real owl), "funny", "surprise" (mostly real, now and then silly).
        public static string Style = "everything";

        public static readonly string[] Natural = { "great-horned", "barred", "tawny", "screech", "saw-whet", "long-eared" };
        public static readonly string[] Funny = { "hiccup", "yawn", "kazoo", "boing", "doorbell", "cuckoo", "slide-whistle", "chipmunk", "opera", "sneeze" };
        public static readonly string[] Styles = { "everything", "classic", "natural", "funny", "surprise" };
        public static readonly string[] StyleNames = { "Random — every call, real and funny alike (default)", "Classic great horned owl", "Random real owls", "Random funny owls", "Surprise me (mostly real, sometimes silly)" };

        public static string PickCall()
        {
            switch (Style)
            {
                case "natural": return Natural[rnd.Next(Natural.Length)];
                case "funny": return Funny[rnd.Next(Funny.Length)];
                case "surprise": return rnd.Next(10) < 3 ? Funny[rnd.Next(Funny.Length)] : Natural[rnd.Next(Natural.Length)];
                case "everything": { int i = rnd.Next(Natural.Length + Funny.Length); return i < Natural.Length ? Natural[i] : Funny[i - Natural.Length]; }
                default: return "great-horned";
            }
        }

        /// Plays a call in the skin's flavor ("", "western", "hack") at the set volume.
        public static void Play(string flavor, string call = null)
        {
            if (Volume <= 0.001) return;
            try
            {
                var wav = Wav(flavor, rnd.Next(), call ?? PickCall(), Volume);
                if (player != null) { try { player.Stop(); } catch { } player.Dispose(); }
                player = new System.Media.SoundPlayer(new MemoryStream(wav));
                player.Play();
            }
            catch { }   // no sound device: stay quiet
        }

        struct Note { public double Start, Len, F0, F1, Amp; public int Kind; }   // Kind: 0 voice, 1 buzz, 2 bell, 3 noise, 4 trill

        public static byte[] Wav(string flavor, int seed) { return Wav(flavor, seed, "great-horned", 1.0); }

        public static byte[] Wav(string flavor, int seed, string call, double volume)
        {
            var r = new Random(seed);
            bool hack = flavor == "hack", west = flavor == "western";
            double f = (west ? 0.9 : 1.0) * (hack ? 1.25 : 1.0) * (300 + r.NextDouble() * 24);
            var notes = new System.Collections.Generic.List<Note>();
            double t = 0.04;
            Action<double, double, double, double, int> add = (len, f0, f1, amp, kind) => { notes.Add(new Note { Start = t, Len = len, F0 = f0, F1 = f1, Amp = amp, Kind = kind }); };
            Action<double> gap = d => t += d;
            switch (call)
            {
                case "barred":      // "who cooks for you, who cooks for you-all"
                    for (int rep = 0; rep < 2; rep++)
                    {
                        add(0.14, f * 1.05, f * 1.1, 0.8, 0); gap(0.2); add(0.12, f * 1.1, f * 1.12, 0.8, 0); gap(0.16); add(0.12, f * 1.12, f * 1.1, 0.8, 0); gap(0.16);
                        add(0.16, f * 1.15, f * 1.08, 0.9, 0); gap(0.3);
                    }
                    add(0.7, f * 1.12, f * 0.82, 1.0, 0); gap(0.75); break;
                case "tawny":       // "hooo … hu, hu-hu-hu-hoooo" with a quaver
                    add(0.6, f * 1.25, f * 1.18, 0.9, 0); gap(0.95);
                    add(0.1, f * 1.2, f * 1.2, 0.5, 0); gap(0.16);
                    for (int i = 0; i < 3; i++) { add(0.07, f * 1.22, f * 1.24, 0.55, 0); gap(0.11); }
                    add(0.9, f * 1.24, f * 1.15, 0.9, 4); gap(0.9); break;
                case "screech":     // eastern screech owl: a descending whinny
                    add(1.1, f * 2.6, f * 1.7, 0.8, 4); gap(1.15); break;
                case "saw-whet":    // a run of even toots, high
                    for (int i = 0; i < 9; i++) { add(0.09, f * 3.4, f * 3.4, 0.6, 0); gap(0.2); }
                    break;
                case "long-eared":  // single long low hoots, spaced
                    for (int i = 0; i < 3; i++) { add(0.32, f * 1.05, f * 1.0, 0.85, 0); gap(0.75); }
                    break;
                case "hiccup":
                    add(0.34, f, f * 0.96, 0.9, 0); gap(0.36); add(0.07, f * 2.2, f * 2.6, 0.9, 0); gap(0.32);
                    add(0.3, f, f * 0.95, 0.8, 0); gap(0.3); add(0.06, f * 2.3, f * 2.8, 0.9, 0); gap(0.2); break;
                case "yawn":
                    add(1.2, f * 1.5, f * 0.6, 0.9, 0); gap(1.25); add(0.4, f * 0.62, f * 0.58, 0.5, 0); gap(0.4); break;
                case "kazoo":
                    add(0.3, f * 1.3, f * 1.3, 0.8, 1); gap(0.33); add(0.15, f * 1.3, f * 1.46, 0.8, 1); gap(0.17); add(0.5, f * 1.64, f * 1.6, 0.9, 1); gap(0.5); break;
                case "boing":
                    add(0.9, f * 0.7, f * 2.2, 0.9, 4); gap(0.9); break;
                case "doorbell":
                    add(0.9, f * 2.52, f * 2.52, 0.9, 2); gap(0.5); add(1.2, f * 2.0, f * 2.0, 0.9, 2); gap(1.2); break;
                case "cuckoo":
                    for (int i = 0; i < 2; i++) { add(0.18, f * 2.24, f * 2.24, 0.8, 0); gap(0.22); add(0.3, f * 1.78, f * 1.78, 0.8, 0); gap(0.5); }
                    break;
                case "slide-whistle":
                    add(0.45, f * 1.0, f * 3.0, 0.8, 0); gap(0.48); add(0.55, f * 3.0, f * 0.9, 0.8, 0); gap(0.55); break;
                case "chipmunk":
                    for (int i = 0; i < 6; i++) { add(0.06, f * 2.8, f * 2.9, 0.7, 0); gap(0.08); }
                    add(0.18, f * 3.0, f * 3.3, 0.8, 0); gap(0.2); break;
                case "opera":
                    add(0.3, f * 1.0, f * 1.0, 0.8, 4); gap(0.32); add(0.3, f * 1.26, f * 1.26, 0.85, 4); gap(0.32); add(1.1, f * 1.5, f * 1.5, 1.0, 4); gap(1.1); break;
                case "sneeze":
                    add(0.35, f * 1.0, f * 1.6, 0.6, 0); gap(0.4); add(0.22, f * 4, f * 2, 1.0, 3); gap(0.3); add(0.3, f * 0.95, f * 0.9, 0.6, 0); gap(0.3); break;
                default:            // great horned owl: hoo — h'hoo-hoo — hooo — hooo
                    add(0.34, f * 0.98, f * 0.95, 0.85, 0); gap(0.34 + 0.30);
                    add(0.13, f * 1.00, f * 1.03, 0.75, 0); gap(0.13 + 0.05);
                    add(0.17, f * 1.04, f * 1.00, 0.90, 0); gap(0.17 + 0.30);
                    add(0.42, f * 1.00, f * 0.94, 1.00, 0); gap(0.42 + 0.28);
                    if (r.Next(3) > 0) { add(0.40, f * 0.98, f * 0.92, 0.85, 0); gap(0.40); }
                    break;
            }
            double total = t + (west ? 1.2 : hack ? 0.35 : 0.8);
            int n = (int)(total * Rate);
            var y = new double[n];

            if (hack) Chip(y, notes, r);
            else
            {
                Voice(y, notes.FindAll(x => x.Kind == 0 || x.Kind == 4), r);
                Buzz(y, notes.FindAll(x => x.Kind == 1));
                Bell(y, notes.FindAll(x => x.Kind == 2));
                Noise(y, notes.FindAll(x => x.Kind == 3), r);
            }

            // place: woods at night (short diffuse tail); Frontier: a canyon
            if (west) { Echo(y, 0.21, 0.32); Echo(y, 0.43, 0.17); Echo(y, 0.05, 0.2); }
            else if (hack) { Echo(y, 0.125, 0.22); Echo(y, 0.25, 0.1); }
            else { Echo(y, 0.031, 0.22); Echo(y, 0.047, 0.18); Echo(y, 0.071, 0.14); Echo(y, 0.113, 0.1); Echo(y, 0.173, 0.07); }

            double hpIn = 0, hpOut = 0;                                                   // gentle high-pass: no DC, no rumble
            for (int i = 0; i < n; i++) { double v = y[i]; hpOut = 0.995 * (hpOut + v - hpIn); hpIn = v; y[i] = hpOut; }
            double peak = 1e-9; foreach (var v in y) peak = Math.Max(peak, Math.Abs(v));
            double g = (hack ? 0.55 : 0.72) / peak * Math.Max(0, Math.Min(1, volume));   // the 8-bit voice sounds louder than it measures
            int fade = Rate / 20;
            var pcm = new short[n];
            for (int i = 0; i < n; i++)
            {
                double v = y[i] * g; if (i > n - fade) v *= (n - i) / (double)fade;
                pcm[i] = (short)Math.Max(-32767, Math.Min(32767, v * 32767));
            }
            return ToWav(pcm);
        }

        /// Kazoo: a sawtooth through a resonant low-pass, buzzing.
        static void Buzz(double[] y, System.Collections.Generic.List<Note> notes)
        {
            foreach (var nt in notes)
            {
                int s0 = (int)(nt.Start * Rate), len = (int)(nt.Len * Rate); double ph = 0, lp = 0, bp = 0;
                for (int i = 0; i < len; i++)
                {
                    int k = s0 + i; if (k >= y.Length) break;
                    double u = i / (double)len, fr = nt.F0 + (nt.F1 - nt.F0) * u; fr *= 1 + 0.01 * Math.Sin(2 * Math.PI * 6 * i / Rate);
                    ph += fr / Rate; ph -= Math.Floor(ph);
                    double saw = 2 * ph - 1, env = Math.Min(1, i / (0.02 * Rate)) * Math.Min(1, (len - i) / (0.03 * Rate));
                    lp += 0.25 * (saw - lp - 0.6 * bp); bp += 0.25 * lp;
                    y[k] += (saw * 0.35 + lp * 0.5) * env * nt.Amp * 0.7;
                }
            }
        }

        /// Doorbell: a struck bar, inharmonic partials with a long decay.
        static void Bell(double[] y, System.Collections.Generic.List<Note> notes)
        {
            double[] part = { 1, 2.76, 5.4, 8.93 }; double[] amp = { 1, 0.45, 0.22, 0.1 };
            foreach (var nt in notes)
            {
                int s0 = (int)(nt.Start * Rate), len = (int)(nt.Len * Rate);
                for (int i = 0; i < len; i++)
                {
                    int k = s0 + i; if (k >= y.Length) break;
                    double tt = i / (double)Rate, v = 0;
                    for (int p = 0; p < part.Length; p++) v += amp[p] * Math.Sin(2 * Math.PI * nt.F0 * part[p] * tt) * Math.Exp(-tt * (2.2 + p * 2.5));
                    y[k] += v * nt.Amp * 0.6 * Math.Min(1, i / 40.0);
                }
            }
        }

        /// A sneeze: a short burst of filtered noise sweeping down.
        static void Noise(double[] y, System.Collections.Generic.List<Note> notes, Random r)
        {
            foreach (var nt in notes)
            {
                int s0 = (int)(nt.Start * Rate), len = (int)(nt.Len * Rate); double lp = 0, lp2 = 0;
                for (int i = 0; i < len; i++)
                {
                    int k = s0 + i; if (k >= y.Length) break;
                    double u = i / (double)len, cut = 0.5 - 0.42 * u, wn = r.NextDouble() * 2 - 1;
                    lp += (wn - lp) * cut; lp2 += (lp - lp2) * cut;
                    double env = Math.Min(1, i / (0.01 * Rate)) * Math.Exp(-u * 3);
                    y[k] += lp2 * env * nt.Amp * 1.4;
                }
            }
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
                    if (nt.Kind == 4) env *= 0.55 + 0.45 * Math.Sin(2 * Math.PI * 14 * i / Rate);   // quaver / whinny / vibrato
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
        /// The Underground skin's owl: a soft 8-bit voice — the NES triangle channel (4-bit stepped, mellow) with a hint of
        /// 50 % pulse, rounded off by a low-pass so it stays easy on the ears.
        static void Chip(double[] y, System.Collections.Generic.List<Note> notes, Random r)
        {
            foreach (var nt in notes)
            {
                int s0 = (int)(nt.Start * Rate), len = (int)(nt.Len * Rate), rel = (int)(0.09 * Rate), att = (int)(0.012 * Rate);
                double ph = 0, lp = 0, lp2 = 0;
                for (int i = 0; i < len + rel; i++)
                {
                    int k = s0 + i; if (k >= y.Length) break;
                    double u = i / (double)len;
                    double fr = nt.F0 + (nt.F1 - nt.F0) * Math.Min(1, u);
                    if (i < 0.03 * Rate) fr *= new[] { 1.0, 1.19, 1.5 }[(i / 260) % 3];      // a quick arpeggio on the attack
                    fr *= 1 + 0.008 * Math.Sin(2 * Math.PI * 5.5 * i / Rate);            // gentle vibrato
                    ph += fr / Rate; ph -= Math.Floor(ph);
                    double tri = Math.Round((ph < 0.5 ? 4 * ph - 1 : 3 - 4 * ph) * 7.5) / 7.5;   // 16-step triangle
                    double pulse = (ph < 0.5 ? 1 : -1) * 0.18;
                    double env = i < att ? i / (double)att : i < len ? 1 - 0.25 * u : Math.Max(0, 1 - (i - len) / (double)rel) * 0.75;
                    env = Math.Round(env * 15) / 15;                                      // 4-bit volume steps
                    double v = (tri * 0.8 + pulse) * env * nt.Amp * 0.55;
                    lp += (v - lp) * 0.35; lp2 += (lp - lp2) * 0.35;                      // two-pole low-pass ≈ 2 kHz
                    y[k] += lp2;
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
