using System;
using Microsoft.Xna.Framework;
using Boids.Boids;
using Boids.Shared;

namespace Boids.Tests.Fuzz
{
    // Saves the process-wide settings a fuzz run changes and puts them back on Dispose.
    // The Utils random stream can't be read back; every test that needs it seeds it first.
    internal sealed class GameStatics : IDisposable
    {
        private readonly int _sWidth = Constants.SWidth;
        private readonly int _sHeight = Constants.SHeight;
        private readonly int _pWidth = Constants.PWidth;
        private readonly int _pHeight = Constants.PHeight;
        private readonly bool _strict = Invariants.Strict;
        private readonly float _timeTotal = Time.Total;
        private readonly float _timeDelta = Time.Delta;
        private readonly float _maxSpeed = BoidConstants.MaxSpeed;
        private readonly float _minSpeed = BoidConstants.MinSpeed;
        private readonly float _sep = BoidConstants.SepFactor;
        private readonly float _align = BoidConstants.AlignFactor;
        private readonly float _cohe = BoidConstants.CoheFactor;

        public void Dispose()
        {
            Constants.SWidth = _sWidth;
            Constants.SHeight = _sHeight;
            Constants.PWidth = _pWidth;
            Constants.PHeight = _pHeight;
            Invariants.Strict = _strict;
            Time.Update(new GameTime(TimeSpan.FromSeconds(_timeTotal), TimeSpan.FromSeconds(_timeDelta)));
            BoidConstants.MaxSpeed = _maxSpeed;
            BoidConstants.MinSpeed = _minSpeed;
            BoidConstants.SepFactor = _sep;
            BoidConstants.AlignFactor = _align;
            BoidConstants.CoheFactor = _cohe;
        }
    }
}
