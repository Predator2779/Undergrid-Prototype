using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Проигрывает короткие синтезированные сигналы взаимодействия и учитывает громкость эффектов.</summary>
    internal sealed class FlightSounds
    {
        internal enum Cue { Tool, Pickup, Scan, Lock, ToolOre, Drill, Laser, Break }
        private const int SampleRate = 24000;
        private readonly AudioSource _source;
        private readonly AudioClip[] _clips = new AudioClip[(int)Cue.Break + 1];

        internal FlightSounds(GameObject root)
        {
            _source = root.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0;
            _clips[(int)Cue.Tool] = Create("Удар", 0.095f, 260, 100, 0.61f);
            _clips[(int)Cue.Pickup] = Create("Приёмка", 0.16f, 480, 880, 0.06f);
            _clips[(int)Cue.Scan] = Create("Скан", 0.24f, 300, 765, 0.03f);
            _clips[(int)Cue.ToolOre] = Create("Удар по жиле", 0.11f, 460, 180, 0.41f);
            _clips[(int)Cue.Drill] = Create("Бур", 0.12f, 115, 82, 0.17f);
            _clips[(int)Cue.Laser] = Create("Лазер", 0.15f, 255, 452, 0.04f);
            _clips[(int)Cue.Break] = Create("Рассыпание породы", 0.15f, 100, 54, 0.23f);
            _clips[(int)Cue.Lock] = Create("Фиксация", 0.135f, 128, 62, 0.42f);
        }

        internal void Play(Cue cue)
        {
            if (_source) _source.PlayOneShot(_clips[(int)cue], (cue is Cue.Tool or Cue.ToolOre or Cue.Drill or Cue.Laser or Cue.Break ? 0.36f : 0.70f) * RunMenu.Effects);
        }

        private static AudioClip Create(string name, float duration, float start, float end, float grit)
        {
            int length = Mathf.RoundToInt(SampleRate * duration);
            var samples = new float[length];
            var random = new System.Random(length);
            float phase = 0;
            float noise = 0;
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / (length - 1);
                phase += Mathf.Lerp(start, end, t) * (2 * Mathf.PI / SampleRate);
                noise = noise * 0.35f + ((float)random.NextDouble() * 2 - 1) * 0.65f;
                float envelope = Mathf.Min(1, t * 70) * (1 - t) * Mathf.Exp(-3.1f * t);
                float tone = Mathf.Sin(phase) * 0.78f + Mathf.Sin(phase * 2.03f) * 0.22f;
                samples[i] = Mathf.Lerp(tone, noise, grit) * envelope * 0.48f;
            }
            var clip = AudioClip.Create(name, length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        internal void Release()
        {
            foreach (AudioClip clip in _clips) Object.Destroy(clip);
        }
    }
}
