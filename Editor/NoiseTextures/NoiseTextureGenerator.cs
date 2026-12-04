using System;
using System.IO;
using System.Threading.Tasks;
using Framework.Generators;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Framework.Editor
{
    internal enum NoiseFamily { Perlin, Voronoi, Value }
    internal enum NoiseFractal { Standard, Billow, Ridged }
    internal enum NoiseTexturePreset { BlockGrid, VoronoiDiagram, RoundedCells, CrackedStone, SoftClouds, RidgedTerrain }

    [Serializable]
    internal struct NoiseTextureSettings
    {
        public NoiseFamily Family;
        public VoronoiMetric CellMetric;
        public VoronoiOutput CellOutput;
        public NoiseFractal Fractal;
        public int Seed;
        public Vector2Int Frequency;
        public Vector2 Offset;
        public bool Tileable;
        public int Octaves;
        public float Lacunarity;
        public float Persistence;
        public float Jitter;
        public bool Normalize;
        public bool Invert;
        public float Contrast;
        public float Brightness;

        public static NoiseTextureSettings Defaults => new NoiseTextureSettings
        {
            Seed = 1,
            Frequency = new Vector2Int(8, 8),
            Tileable = true,
            Octaves = 1,
            Lacunarity = 2f,
            Persistence = 0.5f,
            Jitter = 1f,
            Normalize = true,
            Contrast = 1f
        };

        internal static NoiseTextureSettings FromPreset(NoiseTexturePreset preset)
        {
            NoiseTextureSettings settings = Defaults;
            switch (preset)
            {
                case NoiseTexturePreset.BlockGrid:
                    settings.Family = NoiseFamily.Voronoi;
                    settings.CellOutput = VoronoiOutput.CellId;
                    settings.Jitter = 0f;
                    break;
                case NoiseTexturePreset.VoronoiDiagram:
                    settings.Family = NoiseFamily.Voronoi;
                    settings.CellOutput = VoronoiOutput.DistanceToEdge;
                    settings.Jitter = 0.85f;
                    settings.Contrast = 4f;
                    settings.Brightness = 1f;
                    break;
                case NoiseTexturePreset.RoundedCells:
                    settings.Family = NoiseFamily.Voronoi;
                    settings.Jitter = 0.7f;
                    settings.Invert = true;
                    settings.Contrast = 1.3f;
                    break;
                case NoiseTexturePreset.CrackedStone:
                    settings.Family = NoiseFamily.Voronoi;
                    settings.CellOutput = VoronoiOutput.F2MinusF1;
                    settings.Frequency = new Vector2Int(5, 5);
                    settings.Octaves = 3;
                    settings.Persistence = 0.22f;
                    settings.Contrast = 2.5f;
                    settings.Brightness = 0.35f;
                    break;
                case NoiseTexturePreset.SoftClouds:
                    settings.Frequency = new Vector2Int(4, 4);
                    settings.Octaves = 4;
                    settings.Contrast = 0.8f;
                    break;
                case NoiseTexturePreset.RidgedTerrain:
                    settings.Frequency = new Vector2Int(5, 5);
                    settings.Fractal = NoiseFractal.Ridged;
                    settings.Octaves = 5;
                    settings.Persistence = 0.55f;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unknown noise preset.");
            }

            return settings;
        }

        internal static NoiseTextureSettings Randomized(System.Random random)
        {
            float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

            int frequencyX = random.Next(2, 21);
            int frequencyY = random.NextDouble() < 0.5 ? frequencyX : random.Next(2, 21);
            return new NoiseTextureSettings
            {
                Family = Pick<NoiseFamily>(random),
                CellMetric = Pick<VoronoiMetric>(random),
                CellOutput = Pick<VoronoiOutput>(random),
                Fractal = Pick<NoiseFractal>(random),
                Seed = random.Next(int.MinValue, int.MaxValue),
                Frequency = new Vector2Int(frequencyX, frequencyY),
                Offset = new Vector2(Range(-0.5f, 0.5f), Range(-0.5f, 0.5f)),
                Tileable = random.NextDouble() < 0.75,
                Octaves = random.Next(1, 7),
                Lacunarity = Range(1.4f, 2.6f),
                Persistence = Range(0.28f, 0.68f),
                Jitter = Range(0.15f, 1f),
                Normalize = random.NextDouble() < 0.85,
                Invert = random.Next(2) == 0,
                Contrast = Range(0.8f, 1.65f),
                Brightness = Range(-0.12f, 0.12f)
            };
        }

        private static T Pick<T>(System.Random random) where T : Enum
        {
            T[] choices = (T[])Enum.GetValues(typeof(T));
            return choices[random.Next(choices.Length)];
        }
    }

    /// <summary>Builds grayscale textures and imports PNGs as single-channel linear data.</summary>
    internal static class NoiseTextureGenerator
    {
        internal static float[] GenerateValues(NoiseTextureSettings settings, int resolution, Func<float, bool> cancel = null)
        {
            Vector2[] frequencies = new Vector2[settings.Octaves];
            Vector2Int[] periods = new Vector2Int[settings.Octaves];
            float[] amplitudes = new float[settings.Octaves];
            float totalAmplitude = 0f;
            float frequencyScale = 1f;
            float amplitude = 1f;
            int octaveCount = 0;
            while (octaveCount < settings.Octaves && amplitude > 0f)
            {
                Vector2 frequency = (Vector2)settings.Frequency * frequencyScale;
                if (settings.Tileable)
                {
                    periods[octaveCount] = Vector2Int.RoundToInt(frequency);
                    frequency = periods[octaveCount];
                }

                frequencies[octaveCount] = frequency;
                amplitudes[octaveCount] = amplitude;
                totalAmplitude += amplitude;
                frequencyScale *= settings.Lacunarity;
                amplitude *= settings.Persistence;
                octaveCount++;
            }

            float[] values = new float[resolution * resolution];
            void GenerateRow(int y)
            {
                for (int x = 0; x < resolution; x++)
                {
                    Vector2 uv = new Vector2((x + 0.5f) / resolution, (y + 0.5f) / resolution) + settings.Offset;
                    float sum = 0f;
                    for (int octave = 0; octave < octaveCount; octave++)
                    {
                        int seed = unchecked(settings.Seed + octave * 1013);
                        float sample = NoiseTextureSampler.Sample(settings, Vector2.Scale(uv, frequencies[octave]),
                            periods[octave], seed);
                        sum += ShapeOctave(sample, settings.Fractal) * amplitudes[octave];
                    }

                    values[y * resolution + x] = sum / totalAmplitude;
                }
            }

            const int rowsPerBatch = 32;
            for (int row = 0; row < resolution; row += rowsPerBatch)
            {
                if (cancel?.Invoke((float)row / resolution) == true)
                    return null;

                int end = Mathf.Min(row + rowsPerBatch, resolution);
                if (resolution >= 128)
                    Parallel.For(row, end, GenerateRow);
                else
                    for (int y = row; y < end; y++)
                        GenerateRow(y);
            }

            float min = float.PositiveInfinity;
            float max = float.NegativeInfinity;
            if (settings.Normalize)
            {
                foreach (float value in values)
                {
                    min = Mathf.Min(min, value);
                    max = Mathf.Max(max, value);
                }
            }

            float range = Mathf.Max(max - min, 1e-6f);
            for (int i = 0; i < values.Length; i++)
            {
                float value = settings.Normalize ? (values[i] - min) / range : values[i];
                value = Mathf.Clamp01((value - 0.5f) * settings.Contrast + 0.5f + settings.Brightness);
                values[i] = settings.Invert ? 1f - value : value;
            }

            return values;
        }

        private static float ShapeOctave(float value, NoiseFractal fractal)
        {
            if (fractal == NoiseFractal.Standard)
                return value;

            float folded = Mathf.Abs(Mathf.Clamp01(value) * 2f - 1f);
            return fractal == NoiseFractal.Billow ? folded : 1f - folded;
        }

        internal static Texture2D CreateTexture(float[] values, int resolution, bool tileable, bool pointFilter,
            bool keepReadable)
        {
            Debug.Assert(values.Length == resolution * resolution, "Expected one noise value per pixel.");
            Texture2D texture = new Texture2D(resolution, resolution, TextureFormat.RGB24, false, true)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = tileable ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
                filterMode = pointFilter ? FilterMode.Point : FilterMode.Bilinear
            };
            var pixels = texture.GetRawTextureData<byte>();
            for (int i = 0, pixel = 0; i < values.Length; i++)
            {
                byte grey = (byte)Mathf.RoundToInt(values[i] * 255f);
                pixels[pixel++] = grey;
                pixels[pixel++] = grey;
                pixels[pixel++] = grey;
            }

            texture.Apply(false, !keepReadable);
            return texture;
        }

        internal static Texture2D SaveAsset(NoiseTextureSettings settings, int resolution, string assetPath,
            bool pointFilter, bool mipmaps, bool readable, Func<float, bool> cancel = null)
        {
            float[] values = GenerateValues(settings, resolution, cancel);
            if (values == null)
                return null;

            Texture2D texture = CreateTexture(values, resolution, settings.Tileable, pointFilter, true);
            try
            {
                File.WriteAllBytes(assetPath, texture.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(assetPath) is not TextureImporter importer)
                throw new IOException($"Unity could not import the noise texture at {assetPath}.");

            importer.textureType = TextureImporterType.SingleChannel;
            TextureImporterSettings importSettings = new TextureImporterSettings();
            importer.ReadTextureSettings(importSettings);
            importSettings.singleChannelComponent = TextureImporterSingleChannelComponent.Red;
            importer.SetTextureSettings(importSettings);
            importer.sRGBTexture = false;
            importer.wrapMode = settings.Tileable ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.filterMode = pointFilter ? FilterMode.Point : FilterMode.Bilinear;
            importer.mipmapEnabled = mipmaps;
            importer.isReadable = readable;
            importer.maxTextureSize = Mathf.Max(importer.maxTextureSize, resolution);
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }
    }
}
