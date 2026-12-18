using System.Collections.Generic;
using UnityEngine;

namespace CatMatch
{
    // Procedural sounds: no audio assets needed.
    public static class CatSfx
    {
        const int Rate = 44100;
        static AudioSource src;
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        public static bool On = true;

        public static void Init(GameObject go)
        {
            src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            On = PlayerPrefs.GetInt("cm_sound", 1) == 1;
            clips["swap"] = Make(new[] { 520f, 640f }, 0.07f, 0.35f, false);
            clips["bad"] = Make(new[] { 200f, 140f }, 0.16f, 0.35f, true);
            clips["pop"] = Make(new[] { 700f, 1050f }, 0.11f, 0.4f, false);
            clips["special"] = Make(new[] { 660f, 880f, 1320f }, 0.09f, 0.4f, false);
            clips["boom"] = Make(new[] { 180f, 90f, 60f }, 0.14f, 0.6f, true);
            clips["win"] = Make(new[] { 523f, 659f, 784f, 1046f }, 0.14f, 0.45f, false);
            clips["lose"] = Make(new[] { 392f, 330f, 262f }, 0.2f, 0.4f, false);
        }

        static AudioClip Make(float[] notes, float noteDur, float vol, bool rough)
        {
            int per = (int)(Rate * noteDur);
            var data = new float[per * notes.Length];
            float phase = 0f;
            for (int n = 0; n < notes.Length; n++)
                for (int i = 0; i < per; i++)
                {
                    float t = (float)i / per;
                    float f = notes[n];
                    phase += 2f * Mathf.PI * f / Rate;
                    float wave = Mathf.Sin(phase);
                    if (rough) wave = 0.6f * wave + 0.4f * Mathf.Sign(wave) * 0.5f;
                    float env = Mathf.Pow(1f - t, 1.5f) * Mathf.Min(1f, i / 120f);
                    data[n * per + i] = wave * env * vol;
                }
            var clip = AudioClip.Create("sfx", data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static void Play(string name, float pitch = 1f)
        {
            if (!On || src == null) return;
            AudioClip c;
            if (!clips.TryGetValue(name, out c)) return;
            src.pitch = pitch;
            src.PlayOneShot(c);
        }

        public static void Toggle()
        {
            On = !On;
            PlayerPrefs.SetInt("cm_sound", On ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}
