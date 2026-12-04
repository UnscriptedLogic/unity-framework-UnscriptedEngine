using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace Framework.Editor
{
    [MovedFrom(true, sourceNamespace: "", sourceAssembly: "Assembly-CSharp-Editor")]
    public sealed class NoiseTexturePresetAsset : ScriptableObject
    {
        [SerializeField, HideInInspector] private NoiseTextureSettings _settings = NoiseTextureSettings.Defaults;

        internal NoiseTextureSettings Settings => _settings;

        internal static NoiseTexturePresetAsset Save(string path, NoiseTextureSettings settings)
        {
            Object existing = AssetDatabase.LoadMainAssetAtPath(path);
            if (existing is NoiseTexturePresetAsset preset)
            {
                Undo.RecordObject(preset, "Update Noise Preset");
                preset._settings = settings;
                EditorUtility.SetDirty(preset);
                AssetDatabase.SaveAssetIfDirty(preset);
                return preset;
            }

            if (existing != null || File.Exists(path))
                throw new IOException($"An asset other than a noise preset already exists at {path}.");

            preset = CreateInstance<NoiseTexturePresetAsset>();
            preset._settings = settings;
            try
            {
                AssetDatabase.CreateAsset(preset, path);
                if (!AssetDatabase.Contains(preset))
                    throw new IOException($"Unity could not create the noise preset at {path}.");

                return preset;
            }
            finally
            {
                if (!AssetDatabase.Contains(preset))
                    DestroyImmediate(preset);
            }
        }
    }
}
