using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;

namespace Boids.Sound
{
    internal class SoundCategory
    {
        private readonly Dictionary<string, SoundEffect> _sounds;
        private float _volume;
        public SoundCategory(float initVolume = 1.0f)
        {
            _sounds = new Dictionary<string, SoundEffect>();
            _volume = MathHelper.Clamp(initVolume, 0f, 1f);

        }
        public void RegisterSound(string key, SoundEffect sound)
        {
            if (sound == null)
                throw new ArgumentNullException(nameof(sound));
            if (_sounds.ContainsKey(key))
                _sounds[key] = sound;
            else
                _sounds.Add(key,sound);

        }
        public void Play(string key, float volumeMultiplier = 1.0f)
        {
            if (!_sounds.ContainsKey(key))
                return;
            float finalVolume = MathHelper.Clamp(_volume*volumeMultiplier, 0f,1f);
            _sounds[key].Play(finalVolume,0f,1f);


        }
        public void SetVolume(float volume)
        {
            _volume = MathHelper.Clamp(volume,0f,1f);

        }
        public float Volume => _volume;
    }
}

