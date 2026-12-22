using System;
using System.Collections.Generic;
using UnityEngine;

namespace CargoDistrict.Game.Audio
{
    /// <summary>
    /// Web'deki AudioEngine efektlerinin (tap/open/confirm/cash/error/level/build/drop) aynı tarifle
    /// AudioClip.Create ile üretilmiş karşılığı. Dosya gerekmez. Müzik ve ortam sesi bu aşamada taşınmadı.
    /// Ayar PlayerPrefs "cd.sfxMuted" (kayıt dosyasında değil).
    /// </summary>
    public static class Sfx
    {
        const int RATE = 44100;
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static AudioSource src;
        public static bool Muted { get; private set; }
        public static readonly List<string> Played = new List<string>(); // test/teşhis: son çalınanlar

        public static void Init(GameObject host)
        {
            Muted = PlayerPrefs.GetInt("cd.sfxMuted", 0) == 1;
            src = host.AddComponent<AudioSource>(); src.playOnAwake = false; src.spatialBlend = 0;
            foreach (var id in new[] { "tap", "open", "confirm", "cash", "error", "level", "build", "drop" }) clips[id] = Make(id);
        }

        public static void SetMuted(bool m) { Muted = m; PlayerPrefs.SetInt("cd.sfxMuted", m ? 1 : 0); PlayerPrefs.Save(); }

        public static void Play(string id)
        {
            Played.Add(id); if (Played.Count > 20) Played.RemoveAt(0);
            if (Muted || src == null || !clips.TryGetValue(id, out var c)) return;
            src.pitch = id == "tap" || id == "drop" || id == "build" ? 0.96f + UnityEngine.Random.value * 0.08f : 1f;
            src.PlayOneShot(c);
        }

        // ------------------------------------------------------------------ sentez
        static AudioClip Make(string id)
        {
            var buf = new float[(int)(RATE * 0.6f)];
            switch (id)
            {
                case "tap": Tone(buf, 880, 0, 0.04f, "sine", 0.18f); break;
                case "open": Tone(buf, 520, 0, 0.06f, "triangle", 0.15f); break;
                case "confirm": Tone(buf, 660, 0, 0.08f, "triangle", 0.22f); Tone(buf, 990, 0.07f, 0.12f, "triangle", 0.2f); break;
                case "cash":
                    var fs = new[] { 784f, 988f, 1319f };
                    for (var i = 0; i < 3; i++) Tone(buf, fs[i], i * 0.06f, 0.18f, "triangle", 0.22f);
                    Noise(buf, 0, 0.05f, 6000, 0.08f); break;
                case "error": Tone(buf, 196, 0, 0.16f, "square", 0.12f); Tone(buf, 165, 0.12f, 0.2f, "square", 0.1f); break;
                case "level":
                    var ls = new[] { 523f, 659f, 784f, 1047f };
                    for (var i = 0; i < 4; i++) Tone(buf, ls[i], i * 0.09f, 0.3f, "triangle", 0.22f); break;
                case "build": Tone(buf, 110, 0, 0.18f, "sine", 0.35f); Noise(buf, 0, 0.12f, 900, 0.18f); break;
                case "drop": Tone(buf, 220, 0, 0.07f, "sine", 0.12f); Noise(buf, 0, 0.04f, 1400, 0.05f); break;
            }
            var clip = AudioClip.Create("sfx_" + id, buf.Length, 1, RATE, false);
            clip.SetData(buf, 0);
            return clip;
        }

        /// <summary>Üstel zarf: 0.0001 → vol (10 ms) → 0.0001 (dur), web'deki gain rampası gibi.</summary>
        static float Env(float t, float dur, float vol)
        {
            if (t < 0 || t > dur) return 0;
            if (t < 0.01f) return 0.0001f * Mathf.Pow(vol / 0.0001f, t / 0.01f);
            return vol * Mathf.Pow(0.0001f / vol, (t - 0.01f) / Math.Max(0.001f, dur - 0.01f));
        }

        static void Tone(float[] buf, float f, float at, float dur, string type, float vol)
        {
            int a = (int)(at * RATE), n = (int)((dur + 0.05f) * RATE);
            for (var i = 0; i < n && a + i < buf.Length; i++)
            {
                var t = i / (float)RATE; var ph = (f * t) % 1f;
                float w = type switch
                {
                    "square" => ph < 0.5f ? 1 : -1,
                    "triangle" => 1 - 4 * Mathf.Abs(ph - 0.5f),
                    _ => Mathf.Sin(2 * Mathf.PI * ph),
                };
                buf[a + i] += w * Env(t, dur, vol);
            }
        }

        static void Noise(float[] buf, float at, float dur, float cutoff, float vol)
        {
            var rng = new System.Random(7); float last = 0, lp = 0;
            var k = 1 - Mathf.Exp(-2 * Mathf.PI * cutoff / RATE); // tek kutuplu alçak geçiren
            int a = (int)(at * RATE), n = (int)(dur * RATE);
            for (var i = 0; i < n && a + i < buf.Length; i++)
            {
                var white = (float)rng.NextDouble() * 2 - 1;
                last = (last + 0.02f * white) / 1.02f; // kahverengi gürültü
                lp += k * (last * 3.5f - lp);
                buf[a + i] += lp * Env(i / (float)RATE, dur, vol);
            }
        }
    }
}
