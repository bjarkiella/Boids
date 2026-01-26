using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework;
using MonoGame.Extended.Content;
namespace Boids.Sound
{
    internal class SoundManager 
    {
        private readonly SoundCategory _playerSounds;
        private readonly SoundCategory _boidSounds;
        private readonly SoundCategory _ambientSound;

        private float _masterVolume;

        private SoundEffectInstance _ambientLoop;

        public SoundManager()
        {
            _playerSounds = new SoundCategory(SoundConstants.DefaultSfxVolume);
            _boidSounds = new SoundCategory(SoundConstants.DefaultSfxVolume);
            _ambientSound = new SoundCategory(SoundConstants.DefaultSfxVolume);
            _masterVolume = SoundConstants.DefaultMasterVolume;
        }
        
        public void LoadContent(ContentManager content)
        {
            SoundEffect parkBirds = content.Load<SoundEffect>("Sound/Ambient/park_ambience_birds");
            _ambientLoop = parkBirds.CreateInstance();
            _ambientLoop.IsLooped = true;
            _ambientLoop.Volume = SoundConstants.DefaultAmbientVolume * _masterVolume;
        }

        public void PlayPlayerSound(PlayerSoundType type)
        {
            _playerSounds.Play(type.ToString(), _masterVolume);
        }

        public void PlayBoidSound(BoidSoundType type, Vector2 soundPosition, Vector2 listenerPosition)
        {
            float distance = Vector2.Distance(soundPosition,listenerPosition);
            float volumeMultiplier = CalculateDistance(distance);
            _boidSounds.Play(type.ToString(),_masterVolume * volumeMultiplier);
        }

        private float CalculateDistance(float distance)
        {
            return 0f; 
        }

        public void StartAmbient()
        {
            if (_ambientLoop != null && _ambientLoop.State != SoundState.Playing)
            {
                _ambientLoop.Play();
            }
        }

        public void StopAmbient()
        {
            if (_ambientLoop != null && _ambientLoop.State == SoundState.Playing)
            {
                _ambientLoop.Stop();
            }
        }

        public void SetMasterVolume(float volume)
        {
            _masterVolume = MathHelper.Clamp(volume,0f,1f);

            if (_ambientLoop != null )
            {
                _ambientLoop.Volume = SoundConstants.DefaultAmbientVolume * _masterVolume;
            }

        }

    }
}
