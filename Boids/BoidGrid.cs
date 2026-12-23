using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Boids.Boids
{
    // Neighbour sums for one boid: velocities and positions of the boids within the flock radius, plus the
    // separation push from the ones inside the close range.
    internal readonly record struct FlockSums(Vector2 Align, Vector2 Center, Vector2 Sep, int Count);

    // Start-of-frame snapshot of the flock, bucketed into square cells so a boid looks for neighbours only in its own
    // cell and the eight around it. Cells are as wide as the flock radius, so that 3x3 block holds every boid within it.
    // Build copies positions and velocities into flat arrays sorted by cell (a counting sort), so the neighbour scan
    // reads contiguous memory instead of chasing BoidEntity objects. Gather reads only the snapshot: it is safe to call
    // from several threads at once, and every boid sees the same frame-start flock whatever order boids are processed in.
    // Arrays grow with the boid and cell counts and are reused, so a frame allocates nothing.
    internal class BoidGrid
    {
        // Slot k (0..count) is one boid; cell c holds slots _cellStart[c] .. _cellStart[c + 1], boids in list order
        private int[] _cellStart = [];
        private int[] _slotOf = [];
        private int[] _cellOfBoid = [];
        private Vector2[] _positions = [];
        private Vector2[] _velocities = [];
        private bool[] _excluded = [];
        private float _cellSize = 1f;
        private float _radiusSq = 1f;
        private int _columns = 1;
        private int _rows = 1;

        internal void Build(IReadOnlyList<BoidEntity> boids, float flockRadius, int width, int height)
        {
            if (!(flockRadius > 0f))
                throw new ArgumentOutOfRangeException(nameof(flockRadius), flockRadius, "Flock radius must be positive");

            _cellSize = flockRadius;
            _radiusSq = flockRadius * flockRadius;
            _columns = Math.Max(1, (int)MathF.Ceiling(width / _cellSize));
            _rows = Math.Max(1, (int)MathF.Ceiling(height / _cellSize));
            int cellCount = _columns * _rows;
            int count = boids.Count;

            if (_cellStart.Length < cellCount + 1) _cellStart = new int[cellCount + 1];
            if (_slotOf.Length < count)
            {
                int capacity = Math.Max(count, _slotOf.Length * 2);
                _slotOf = new int[capacity];
                _cellOfBoid = new int[capacity];
                _positions = new Vector2[capacity];
                _velocities = new Vector2[capacity];
                _excluded = new bool[capacity];
            }
            Array.Clear(_cellStart, 0, cellCount + 1);
            Array.Clear(_excluded, 0, count);

            for (int i = 0; i < count; i++)
            {
                int cell = CellOf(boids[i].Position);
                _cellOfBoid[i] = cell;
                _cellStart[cell]++;
            }

            // Running sum: _cellStart[c] becomes the end of cell c
            for (int c = 1; c < cellCount; c++) _cellStart[c] += _cellStart[c - 1];
            _cellStart[cellCount] = count;

            // Walking back and filling each cell from its end leaves _cellStart[c] at the start, boids in list order
            for (int i = count - 1; i >= 0; i--)
            {
                int slot = --_cellStart[_cellOfBoid[i]];
                _slotOf[i] = slot;
                _positions[slot] = boids[i].Position;
                _velocities[slot] = boids[i].Velocity;
            }
        }

        // Leaves boid boidIndex out of every neighbourhood until the next Build
        internal void Exclude(int boidIndex) => _excluded[_slotOf[boidIndex]] = true;

        internal FlockSums Gather(int boidIndex, float closeLenSq)
        {
            int self = _slotOf[boidIndex];
            Vector2 position = _positions[self];
            int cell = CellOf(position);
            int col = cell % _columns;
            int row = cell / _columns;

            Vector2 align = Vector2.Zero;
            Vector2 center = Vector2.Zero;
            Vector2 sep = Vector2.Zero;
            int count = 0;

            int lastRow = Math.Min(row + 1, _rows - 1);
            int firstCol = Math.Max(col - 1, 0);
            int lastCol = Math.Min(col + 1, _columns - 1);
            for (int r = Math.Max(row - 1, 0); r <= lastRow; r++)
            {
                // The cells of one row of the 3x3 block are adjacent, so their slots form one run
                int end = _cellStart[r * _columns + lastCol + 1];
                for (int k = _cellStart[r * _columns + firstCol]; k < end; k++)
                {
                    if (k == self || _excluded[k]) continue;
                    Vector2 distance = _positions[k] - position;
                    float distanceSq = distance.LengthSquared();
                    if (distanceSq > _radiusSq) continue;
                    BoidFlocking.GatherNeighbour(ref align, ref center, ref sep, distance, distanceSq, closeLenSq, _positions[k], _velocities[k]);
                    count++;
                }
            }
            return new FlockSums(align, center, sep, count);
        }

        // Positions outside the arena land in the nearest edge cell
        private int CellOf(Vector2 position)
        {
            int col = Math.Clamp((int)(position.X / _cellSize), 0, _columns - 1);
            int row = Math.Clamp((int)(position.Y / _cellSize), 0, _rows - 1);
            return row * _columns + col;
        }
    }
}
