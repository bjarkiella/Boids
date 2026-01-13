using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework;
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

        }
        
        public void LoadContent(ContentManager content)
        {
            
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

        }

        public void StopAmbient()
        {

        }

        public void SetMasterVolume(float volume)
        {
            _masterVolume = MathHelper.Clamp(volume,0f,1f);

        }

    }
}
