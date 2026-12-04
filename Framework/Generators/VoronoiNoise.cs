using UnityEngine;

namespace Framework.Generators
{
    public enum VoronoiMetric { Euclidean, Manhattan, Chebyshev }
    internal enum VoronoiOutput
    {
        [InspectorName("F1 (Nearest)")] F1,
        [InspectorName("F2 (Second Nearest)")] F2,
        [InspectorName("F2 − F1 (Gap)")] F2MinusF1,
        [InspectorName("(F1 + F2) / 2 (Average)")] F1F2Average,
        [InspectorName("F1 / F2 (Ratio)")] F1OverF2,
        [InspectorName("Cell ID")] CellId,
        DistanceToEdge
    }

    public static class VoronoiNoise
    {
        internal static float Sample(VoronoiOutput output, VoronoiMetric metric, float jitter, Vector2Int cell, Vector2 fraction,
            Vector2Int period, int seed)
        {
            if (output == VoronoiOutput.DistanceToEdge) metric = VoronoiMetric.Euclidean;
            bool needsSecond = output != VoronoiOutput.F1 && output != VoronoiOutput.CellId;
            var (nearestCell, nearest, runnerUp, first, second) = FindNearest(cell, fraction, metric, period, seed, jitter, needsSecond);

            if (output == VoronoiOutput.CellId)
                return CellValue(nearestCell, seed, period);
            if (output == VoronoiOutput.DistanceToEdge)
                return SampleEdge(cell, fraction, period, seed, jitter, nearest, runnerUp, first, second);

            // Euclidean candidates were compared as squared distances.
            if (metric == VoronoiMetric.Euclidean)
            {
                first = Mathf.Sqrt(first);
                second = Mathf.Sqrt(second);
            }

            return output switch
            {
                VoronoiOutput.F2 => second,
                VoronoiOutput.F2MinusF1 => second - first,
                VoronoiOutput.F1F2Average => (first + second) * 0.5f,
                VoronoiOutput.F1OverF2 => second > 0f ? first / second : 0f,
                _ => first
            };
        }

        /// <summary>Finds the nearest site's integer lattice ID in a non-repeating field.</summary>
        public static Vector2Int FindCell(Vector2 point, VoronoiMetric metric, float jitter, int seed)
        {
            Vector2Int cell = Vector2Int.FloorToInt(point);
            return FindNearest(cell, point - (Vector2)cell, metric, default, seed, jitter, false).Cell;
        }

        /// <summary>Returns the jittered position of an identified site in lattice units.</summary>
        public static Vector2 SitePosition(Vector2Int cell, float jitter, int seed) =>
            (Vector2)cell + SiteDelta(cell, 0, 0, Vector2.zero, default, seed, jitter);

        public static float CellValue(Vector2Int cell, int seed) => CellValue(cell, seed, default);

        private static float CellValue(Vector2Int cell, int seed, Vector2Int period) =>
            Hash(cell.x, cell.y, period, unchecked(seed + 16381));

        private static (Vector2Int Cell, Vector2 Nearest, Vector2 RunnerUp, float First, float Second) FindNearest(
            Vector2Int cell, Vector2 fraction, VoronoiMetric metric, Vector2Int period, int seed, float jitter, bool needsSecond)
        {
            float first = float.PositiveInfinity;
            float second = float.PositiveInfinity;
            Vector2 nearest = default;
            Vector2 runnerUp = default;
            Vector2Int nearestCell = default;

            // One site per cell guarantees a second site within Manhattan distance 2.5.
            // Once the current distance fits inside the searched rings, further cells cannot improve it.
            for (int ring = 0; ring <= 3; ring++)
            {
                for (int y = -ring; y <= ring; y++)
                {
                    for (int x = -ring; x <= ring; x++)
                    {
                        if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) != ring)
                            continue;

                        Vector2Int candidate = new Vector2Int(cell.x + x, cell.y + y);
                        float limit = needsSecond ? second : first;
                        if (Measure(CellLowerBound(x, y, fraction), metric) >= limit)
                            continue;

                        Vector2 delta = SiteDelta(candidate, x, y, fraction, period, seed, jitter);
                        float distance = Measure(delta, metric);
                        if (distance < first)
                        {
                            second = first;
                            runnerUp = nearest;
                            first = distance;
                            nearest = delta;
                            nearestCell = candidate;
                        }
                        else if (distance < second)
                        {
                            second = distance;
                            runnerUp = delta;
                        }
                    }
                }

                float outerBound = metric == VoronoiMetric.Euclidean ? ring * ring : ring;
                if ((needsSecond ? second : first) <= outerBound)
                    break;
            }

            return (nearestCell, nearest, runnerUp, first, second);
        }

        private static float SampleEdge(Vector2Int cell, Vector2 fraction, Vector2Int period, int seed,
            float jitter, Vector2 nearest, Vector2 runnerUp, float first, float second)
        {
            float separation = (runnerUp - nearest).magnitude;
            // A coincident site gives no bisector. A site two cells away always gives a finite bound.
            if (separation == 0f)
            {
                runnerUp = SiteDelta(cell + new Vector2Int(2, 0), 2, 0, fraction, period, seed, jitter);
                if (runnerUp == nearest)
                    runnerUp = SiteDelta(cell + new Vector2Int(-2, 0), -2, 0, fraction, period, seed, jitter);
                separation = (runnerUp - nearest).magnitude;
                second = runnerUp.sqrMagnitude;
            }

            float edge = (second - first) / (2f * separation);
            float nearestDistance = Mathf.Sqrt(first);
            int radius = Mathf.CeilToInt(nearestDistance + 2f * edge);
            for (int y = -radius; y <= radius; y++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    // A bisector is at least half the difference between the two distances.
                    float limit = nearestDistance + 2f * edge;
                    if (CellLowerBound(x, y, fraction).sqrMagnitude >= limit * limit)
                        continue;

                    Vector2Int candidate = new Vector2Int(cell.x + x, cell.y + y);
                    Vector2 delta = SiteDelta(candidate, x, y, fraction, period, seed, jitter);
                    float lengthSquared = (delta - nearest).sqrMagnitude;
                    if (lengthSquared > 0f)
                        edge = Mathf.Min(edge, (delta.sqrMagnitude - first) / (2f * Mathf.Sqrt(lengthSquared)));
                }
            }

            return edge;
        }

        private static Vector2 CellLowerBound(int x, int y, Vector2 fraction)
        {
            return new Vector2(
                Mathf.Max(0f, Mathf.Abs(x + 0.5f - fraction.x) - 0.5f),
                Mathf.Max(0f, Mathf.Abs(y + 0.5f - fraction.y) - 0.5f));
        }

        private static Vector2 SiteDelta(Vector2Int cell, int x, int y, Vector2 fraction, Vector2Int period,
            int seed, float jitter)
        {
            return new Vector2(
                x - fraction.x + 0.5f + (Hash(cell.x, cell.y, period, seed) - 0.5f) * jitter,
                y - fraction.y + 0.5f + (Hash(cell.x, cell.y, period, unchecked(seed + 7919)) - 0.5f) * jitter);
        }

        private static float Measure(Vector2 delta, VoronoiMetric metric)
        {
            float x = Mathf.Abs(delta.x);
            float y = Mathf.Abs(delta.y);
            return metric switch
            {
                VoronoiMetric.Manhattan => x + y,
                VoronoiMetric.Chebyshev => Mathf.Max(x, y),
                _ => x * x + y * y
            };
        }

        private static int Wrap(int value, int period)
        {
            int wrapped = value % period;
            return wrapped < 0 ? wrapped + period : wrapped;
        }

        internal static float Hash(int x, int y, Vector2Int period, int seed)
        {
            if (period.x > 0)
            {
                x = Wrap(x, period.x);
                y = Wrap(y, period.y);
            }

            unchecked
            {
                uint hash = (uint)x * 374761393u + (uint)y * 668265263u + (uint)seed * 2246822519u;
                hash = (hash ^ (hash >> 13)) * 1274126177u;
                hash ^= hash >> 16;
                return (hash & 0xFFFFFFu) / 16777215f;
            }
        }
    }
}
