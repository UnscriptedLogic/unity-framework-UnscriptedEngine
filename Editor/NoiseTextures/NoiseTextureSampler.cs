using Framework.Generators;
using UnityEngine;

namespace Framework.Editor
{
    /// <summary>Seeded gradient, value, and cellular noise on a shared, optionally periodic lattice.</summary>
    internal static class NoiseTextureSampler
    {
        internal static float Sample(NoiseTextureSettings settings, Vector2 point, Vector2Int period, int seed)
        {
            Vector2Int cell = new Vector2Int(Mathf.FloorToInt(point.x), Mathf.FloorToInt(point.y));
            Vector2 fraction = point - (Vector2)cell;
            if (settings.Family == NoiseFamily.Voronoi)
                return VoronoiNoise.Sample(settings.CellOutput, settings.CellMetric, settings.Jitter, cell, fraction, period, seed);

            bool perlin = settings.Family == NoiseFamily.Perlin;
            float bottom = Mathf.Lerp(
                Corner(cell.x, cell.y, fraction, period, seed, perlin),
                Corner(cell.x + 1, cell.y, fraction - Vector2.right, period, seed, perlin),
                Smooth(fraction.x));
            float top = Mathf.Lerp(
                Corner(cell.x, cell.y + 1, fraction - Vector2.up, period, seed, perlin),
                Corner(cell.x + 1, cell.y + 1, fraction - Vector2.one, period, seed, perlin),
                Smooth(fraction.x));
            float value = Mathf.Lerp(bottom, top, Smooth(fraction.y));
            return perlin ? 0.5f + value * 0.70710678f : value;
        }

        private static float Corner(int x, int y, Vector2 delta, Vector2Int period, int seed, bool perlin)
        {
            float hash = VoronoiNoise.Hash(x, y, period, seed);
            if (!perlin)
                return hash;

            return ((int)(hash * 8f) & 7) switch
            {
                0 => delta.x,
                1 => -delta.x,
                2 => delta.y,
                3 => -delta.y,
                4 => (delta.x + delta.y) * 0.70710678f,
                5 => (delta.x - delta.y) * 0.70710678f,
                6 => (-delta.x + delta.y) * 0.70710678f,
                _ => (-delta.x - delta.y) * 0.70710678f
            };
        }

        private static float Smooth(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);
    }
}
