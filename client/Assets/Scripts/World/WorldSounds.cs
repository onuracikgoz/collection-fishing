using System.Collections.Generic;
using CollectionGame.UI;
using UnityEngine;

namespace CollectionGame.World
{
    /// <summary>
    /// The world's sounds, made in code until there are recordings: a door (a creak and a thud)
    /// and one short looping tune per venue (<see cref="Venues"/>). Volumes follow Settings.
    /// </summary>
    public sealed class WorldSounds
    {
        const int Rate = 22050;
        /// <summary>The tunes are a quiet background (Öneri).</summary>
        const float MusicGain = 0.35f;
        const float MusicFadeSeconds = 0.6f;

        readonly AudioSource effects, music;
        readonly Dictionary<string, AudioClip> tunes = new Dictionary<string, AudioClip>();
        AudioClip door;
        string playing = Areas.Outdoors;
        string wanted = Areas.Outdoors;
        float level;

        public WorldSounds(GameObject owner)
        {
            effects = Source(owner, false);
            music = Source(owner, true);
        }

        static AudioSource Source(GameObject owner, bool loop)
        {
            var s = owner.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = 0f;
            return s;
        }

        /// <summary><paramref name="closeness"/> 0..1: a door farther off sounds softer.</summary>
        public void Door(float closeness = 1f)
        {
            door ??= MakeDoor();
            effects.PlayOneShot(door, ClientSettings.Effects * Mathf.Clamp01(closeness));
        }

        /// <summary>Call every frame with the area the player is in: fades the old tune out, the new one in.</summary>
        public void Tick(string areaId, float dt)
        {
            wanted = areaId;
            if (playing != wanted)
            {
                level = Mathf.MoveTowards(level, 0f, dt / MusicFadeSeconds);
                if (level <= 0f)
                {
                    playing = wanted;
                    music.Stop();
                    if (playing != Areas.Outdoors) // no outdoor music yet
                    {
                        if (!tunes.TryGetValue(playing, out var clip)) tunes[playing] = clip = MakeTune(playing);
                        music.clip = clip;
                        music.Play();
                    }
                }
            }
            else level = Mathf.MoveTowards(level, playing == Areas.Outdoors ? 0f : 1f, dt / MusicFadeSeconds);
            music.volume = level * ClientSettings.Music * MusicGain;
        }

        static AudioClip Clip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        static AudioClip MakeDoor()
        {
            var samples = new float[(int)(Rate * 0.45f)];
            var noise = new System.Random(7);
            var phase = 0f;
            for (var i = 0; i < samples.Length; i++)
            {
                var t = i / (float)Rate;
                if (t < 0.28f) // creak: a rising, rough tone
                {
                    phase += (170f + 520f * t) / Rate;
                    var rough = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 37f * t);
                    samples[i] = (2f * Mathf.Repeat(phase, 1f) - 1f) * rough * 0.18f * Mathf.Sin(Mathf.PI * t / 0.28f);
                }
                else // thud: a low knock that dies fast
                {
                    var u = t - 0.28f;
                    samples[i] = (Mathf.Sin(2f * Mathf.PI * 95f * u) * 0.7f + (float)(noise.NextDouble() - 0.5) * 0.25f) * Mathf.Exp(-u * 30f) * 0.6f;
                }
            }
            return Clip("door", samples);
        }

        static AudioClip MakeTune(string interiorId)
        {
            var look = Venues.Of(interiorId);
            var perNote = (int)(Rate * look.NoteSeconds);
            var samples = new float[perNote * look.Notes.Length];
            for (var n = 0; n < look.Notes.Length; n++)
            {
                var hz = 220f * Mathf.Pow(2f, look.Notes[n] / 12f);
                for (var i = 0; i < perNote; i++)
                {
                    var t = i / (float)Rate;
                    // Each note swells and fades to silence, so the loop has no click.
                    var envelope = Mathf.Min(1f, t / 0.04f) * Mathf.Pow(1f - i / (float)perNote, 1.6f);
                    samples[n * perNote + i] = (Mathf.Sin(2f * Mathf.PI * hz * t) + 0.25f * Mathf.Sin(4f * Mathf.PI * hz * t)) * 0.4f * envelope;
                }
            }
            return Clip("tune-" + interiorId, samples);
        }
    }
}
