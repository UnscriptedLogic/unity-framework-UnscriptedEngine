using Framework.Generators;
using NUnit.Framework;
using UnityEngine;

public sealed class VoronoiNoiseTests
{
    [TestCase(VoronoiMetric.Euclidean)]
    [TestCase(VoronoiMetric.Manhattan)]
    [TestCase(VoronoiMetric.Chebyshev)]
    public void TextureCellIdsMatchRuntimeQueries(VoronoiMetric metric)
    {
        const int seed = -9124;
        const float jitter = 0.85f;
        for (int z = -4; z <= 4; z++)
        for (int x = -4; x <= 4; x++)
        {
            Vector2 point = new Vector2(x * 0.67f, z * 0.81f);
            Vector2Int lattice = Vector2Int.FloorToInt(point);
            Vector2Int cell = VoronoiNoise.FindCell(point, metric, jitter, seed);
            float textureValue = VoronoiNoise.Sample(VoronoiOutput.CellId, metric, jitter, lattice,
                point - (Vector2)lattice, default, seed);
            Assert.That(textureValue, Is.EqualTo(VoronoiNoise.CellValue(cell, seed)));
        }
    }

    [Test]
    public void ZeroJitterUsesStableCellsOnBothSidesOfOrigin()
    {
        var point = new Vector2(-0.25f, 2.75f);
        var cell = VoronoiNoise.FindCell(point, VoronoiMetric.Euclidean, 0f, 42);
        Assert.That(cell, Is.EqualTo(new Vector2Int(-1, 2)));
        Assert.That(VoronoiNoise.SitePosition(cell, 0f, 42), Is.EqualTo(new Vector2(-0.5f, 2.5f)));
    }
}
