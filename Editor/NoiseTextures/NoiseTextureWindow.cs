using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Framework.Generators;
using UnityEditor;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using UnityEngine.Serialization;
using Random = System.Random;

namespace Framework.Editor
{
    [MovedFrom(true, sourceNamespace: "", sourceAssembly: "Assembly-CSharp-Editor")]
    public sealed class NoiseTextureWindow : EditorWindow
    {
        private const string MenuPath = "Tools/UnscriptedEngine/Procedural/Generate Noise Texture";
        private const int PreviewResolution = 128;
        private static readonly Random NoiseRandom = new Random();
        private static readonly int[] Resolutions = { 64, 128, 256, 512, 1024, 2048 };
        private static readonly string[] ResolutionLabels = { "64", "128", "256", "512", "1024", "2048" };

        [SerializeField] private NoiseTextureSettings _settings = NoiseTextureSettings.Defaults;
        [FormerlySerializedAs("_settingsBeforeRandomize")]
        [SerializeField] private NoiseTextureSettings _previousSettings;
        [FormerlySerializedAs("_canUndoRandomize")]
        [SerializeField] private bool _canUndoSettings;
        [SerializeField] private bool _undoPreset;
        [SerializeField] private int _resolution = 512;
        [SerializeField] private bool _showTiling;
        [SerializeField] private bool _pointFilter;
        [SerializeField] private bool _mipmaps = true;
        [SerializeField] private bool _readable;

        private Texture2D _preview;
        private Vector2 _scrollPosition;
        private bool _previewDirty;
        private int _previewWorkResolution;
        private bool _previewWorkTileable;
        private Task<float[]> _previewWork;

        [MenuItem(MenuPath)]
        private static void Open()
        {
            GetWindow<NoiseTextureWindow>("Noise Texture Generator");
        }

        private void OnEnable()
        {
            minSize = new Vector2(720f, 380f);
            SchedulePreview();
        }

        private void OnDisable()
        {
            EditorApplication.update -= RefreshWhenReady;
            if (_preview != null)
                DestroyImmediate(_preview);
            _preview = null;
            _previewWork = null;
            _previewDirty = false;
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                float settingsWidth = Mathf.Min(360f, position.width * 0.5f);
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(settingsWidth)))
                    DrawSettingsPane(settingsWidth);

                GUILayout.Space(8f);
                using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
                    DrawPreview();
            }
        }

        private void DrawSettingsPane(float width)
        {
            DrawPresetActions();
            float previousLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = Mathf.Min(168f, width * 0.46f);
            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);
            EditorGUI.BeginChangeCheck();
            DrawNoiseSettings();
            if (EditorGUI.EndChangeCheck())
                SchedulePreview();

            EditorGUILayout.Space();
            DrawExportSettings();
            EditorGUILayout.EndScrollView();
            EditorGUIUtility.labelWidth = previousLabelWidth;
        }

        private void DrawPresetActions()
        {
            Rect row = EditorGUILayout.GetControlRect(false);
            const float gap = 4f;
            float halfWidth = (row.width - gap) * 0.5f;
            Rect applyButton = new Rect(row.x, row.y, halfWidth, row.height);
            Rect saveButton = new Rect(applyButton.xMax + gap, row.y, halfWidth, row.height);
            if (EditorGUI.DropdownButton(applyButton, new GUIContent("Apply Preset…"), FocusType.Keyboard))
                ShowPresetMenu(applyButton);
            if (GUI.Button(saveButton, "Save Preset…"))
                SavePreset();
        }

        private void ShowPresetMenu(Rect button)
        {
            GenericMenu menu = new GenericMenu();
            foreach (NoiseTexturePreset preset in Enum.GetValues(typeof(NoiseTexturePreset)))
            {
                GUIContent name = new GUIContent(ObjectNames.NicifyVariableName(preset.ToString()));
                menu.AddItem(name, false, () => ApplySettings(NoiseTextureSettings.FromPreset(preset), isPreset: true));
            }

            var savedPresets = AssetDatabase.FindAssets($"t:{nameof(NoiseTexturePresetAsset)}", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .GroupBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase);
            foreach (var group in savedPresets)
            {
                bool duplicateName = group.Count() > 1;
                foreach (string path in group)
                {
                    string name = Path.GetFileNameWithoutExtension(path);
                    if (duplicateName)
                        name += $" ({Path.GetDirectoryName(path).Replace('\\', '/').Replace("/", " › ")})";

                    menu.AddItem(new GUIContent($"Saved Presets/{name}"), false, () => ApplySavedPreset(path));
                }
            }

            menu.DropDown(button);
        }

        private void ApplySavedPreset(string path)
        {
            NoiseTexturePresetAsset preset = AssetDatabase.LoadAssetAtPath<NoiseTexturePresetAsset>(path);
            if (preset != null)
                ApplySettings(preset.Settings, isPreset: true);
        }

        private void SavePreset()
        {
            string defaultFolder = AssetDatabase.IsValidFolder("Assets/Editor") ? "Assets/Editor" : "Assets";
            string path = EditorUtility.SaveFilePanelInProject("Save Noise Preset", "Noise Preset", "asset",
                "Choose a name and location for your noise settings.", defaultFolder);
            if (string.IsNullOrEmpty(path))
                return;

            try
            {
                NoiseTexturePresetAsset preset = NoiseTexturePresetAsset.Save(path, _settings);
                EditorGUIUtility.PingObject(preset);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Could Not Save Noise Preset", exception.Message, "Close");
            }
        }

        private void DrawNoiseSettings()
        {
            _settings.Family = (NoiseFamily)EditorGUILayout.EnumPopup("Noise Type", _settings.Family);
            if (_settings.Family == NoiseFamily.Voronoi)
            {
                _settings.CellOutput = (VoronoiOutput)EditorGUILayout.EnumPopup("Voronoi Output", _settings.CellOutput);
                if (_settings.CellOutput == VoronoiOutput.DistanceToEdge)
                    EditorGUILayout.LabelField("Distance Metric", "Euclidean (bisectors)");
                else
                    _settings.CellMetric = (VoronoiMetric)EditorGUILayout.EnumPopup("Distance Metric", _settings.CellMetric);
                _settings.Jitter = EditorGUILayout.Slider(
                    new GUIContent("Cell Jitter", "Zero centres sites on the grid. One allows sites anywhere in each cell."),
                    _settings.Jitter, 0f, 1f);
            }

            EditorGUILayout.BeginHorizontal();
            _settings.Seed = EditorGUILayout.IntField("Seed", _settings.Seed);
            if (GUILayout.Button("Randomize", GUILayout.Width(84f)))
            {
                _settings.Seed = NoiseRandom.Next();
                GUI.changed = true;
            }
            EditorGUILayout.EndHorizontal();

            Vector2Int frequency = EditorGUILayout.Vector2IntField("Frequency (Cells per Tile)", _settings.Frequency);
            _settings.Frequency = new Vector2Int(Mathf.Clamp(frequency.x, 1, 64), Mathf.Clamp(frequency.y, 1, 64));
            Vector2 offset = EditorGUILayout.Vector2Field("Offset (Tiles)", _settings.Offset);
            _settings.Offset = new Vector2(ClampOffset(offset.x), ClampOffset(offset.y));
            _settings.Tileable = EditorGUILayout.Toggle("Seamless", _settings.Tileable);
            _settings.Octaves = EditorGUILayout.IntSlider("Octaves", _settings.Octaves, 1, 6);
            _settings.Fractal = (NoiseFractal)EditorGUILayout.EnumPopup(
                new GUIContent("Fractal Shape", "Billow folds values around the midpoint. Ridged inverts that fold."), _settings.Fractal);
            using (new EditorGUI.DisabledScope(_settings.Octaves == 1))
            {
                _settings.Lacunarity = EditorGUILayout.Slider(new GUIContent("Lacunarity",
                    "Frequency multiplier per octave. Seamless mode rounds each octave to whole cells."),
                    _settings.Lacunarity, 1f, 3f);
                _settings.Persistence = EditorGUILayout.Slider(new GUIContent("Persistence",
                    "Strength multiplier per octave."), _settings.Persistence, 0f, 1f);
            }

            EditorGUILayout.Space();
            _settings.Normalize = EditorGUILayout.Toggle(
                new GUIContent("Normalize Range", "Stretch sampled values to use the full range before contrast and brightness."),
                _settings.Normalize);
            _settings.Contrast = EditorGUILayout.Slider("Contrast", _settings.Contrast, 0f, 4f);
            _settings.Brightness = EditorGUILayout.Slider("Brightness", _settings.Brightness, -1f, 1f);
            _settings.Invert = EditorGUILayout.Toggle("Invert", _settings.Invert);
        }

        private static float ClampOffset(float value) => float.IsFinite(value) ? Mathf.Clamp(value, -4f, 4f) : 0f;

        private void DrawPreview()
        {
            _showTiling = GUILayout.Toggle(_showTiling, new GUIContent("Preview 2 × 2 Tiles",
                "Preview detail is limited to 128 pixels per tile. Turn this on to inspect the seams."));
            Rect bounds = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            float randomizeHeight = EditorGUIUtility.singleLineHeight;
            float spacing = EditorGUIUtility.standardVerticalSpacing;
            const float saveHeight = 34f;
            const float saveGap = 8f;
            float footerHeight = spacing + randomizeHeight + saveGap + saveHeight;
            float previewSize = Mathf.Max(0f, Mathf.Min(bounds.width, bounds.height - footerHeight));
            float left = bounds.xMax - previewSize;
            Rect randomizeRow = new Rect(left, bounds.y + previewSize + spacing, previewSize, randomizeHeight);
            DrawRandomizeActions(randomizeRow);

            Rect saveButton = new Rect(left, randomizeRow.yMax + saveGap, previewSize, saveHeight);
            if (GUI.Button(saveButton, "Save PNG…"))
                SaveTexture();

            if (_preview == null || Event.current.type != EventType.Repaint)
                return;

            FilterMode filter = _pointFilter ? FilterMode.Point : FilterMode.Bilinear;
            if (_preview.filterMode != filter)
                _preview.filterMode = filter;
            int tiles = _showTiling ? 2 : 1;
            float size = previewSize / tiles;
            for (int y = 0; y < tiles; y++)
            {
                for (int x = 0; x < tiles; x++)
                    EditorGUI.DrawPreviewTexture(new Rect(left + x * size, bounds.y + y * size, size, size), _preview);
            }
        }

        private void DrawRandomizeActions(Rect row)
        {
            const float gap = 4f;
            float buttonWidth = Mathf.Max(0f, (row.width - gap) * 0.5f);
            Rect randomizeButton = new Rect(row.x, row.y, buttonWidth, row.height);
            Rect undoButton = new Rect(randomizeButton.xMax + gap, row.y, buttonWidth, row.height);
            if (GUI.Button(randomizeButton, "Randomize Noise"))
                ApplySettings(NoiseTextureSettings.Randomized(NoiseRandom), isPreset: false);

            using (new EditorGUI.DisabledScope(!_canUndoSettings))
            {
                if (GUI.Button(undoButton, _undoPreset ? "Undo Preset" : "Undo Randomize"))
                    UndoSettings();
            }
        }

        private void ApplySettings(NoiseTextureSettings settings, bool isPreset)
        {
            _previousSettings = _settings;
            _canUndoSettings = true;
            _undoPreset = isPreset;
            _settings = settings;
            SchedulePreview();
            Repaint();
        }

        private void UndoSettings()
        {
            _settings = _previousSettings;
            _canUndoSettings = false;
            SchedulePreview();
        }

        private void DrawExportSettings()
        {
            int previousPreviewSize = Mathf.Min(_resolution, PreviewResolution);
            _resolution = EditorGUILayout.IntPopup("Resolution", _resolution, ResolutionLabels, Resolutions);
            if (Mathf.Min(_resolution, PreviewResolution) != previousPreviewSize)
                SchedulePreview();
            _pointFilter = EditorGUILayout.Toggle("Point Filtering", _pointFilter);
            _mipmaps = EditorGUILayout.Toggle("Generate Mipmaps", _mipmaps);
            _readable = EditorGUILayout.Toggle(new GUIContent("Read/Write Enabled",
                "Enable for CPU sampling, such as terrain or road generation. Keeps a CPU copy in memory."), _readable);
        }

        private void SchedulePreview()
        {
            _previewDirty = true;
            if (_previewWork != null)
                return;

            EditorApplication.update += RefreshWhenReady;
            StartPreview();
        }

        private void RefreshWhenReady()
        {
            if (!_previewWork.IsCompleted)
                return;

            if (_previewWork.IsFaulted)
                Debug.LogException(_previewWork.Exception.GetBaseException());
            else
                PublishPreview(_previewWork.Result, _previewWorkResolution, _previewWorkTileable);

            if (_previewDirty)
                StartPreview();
            else
            {
                EditorApplication.update -= RefreshWhenReady;
                _previewWork = null;
            }
        }

        private void StartPreview()
        {
            int resolution = Mathf.Min(_resolution, PreviewResolution);
            NoiseTextureSettings settings = _settings;
            _previewDirty = false;
            _previewWorkResolution = resolution;
            _previewWorkTileable = settings.Tileable;
            // Keep showing completed frames during a drag and sample the latest settings next.
            _previewWork = Task.Run(() => NoiseTextureGenerator.GenerateValues(settings, resolution));
        }

        private void PublishPreview(float[] values, int resolution, bool tileable)
        {
            Texture2D next = NoiseTextureGenerator.CreateTexture(values, resolution, tileable, _pointFilter, false);
            if (_preview != null)
                DestroyImmediate(_preview);
            _preview = next;
            Repaint();
        }

        private void SaveTexture()
        {
            string variant = _settings.Family == NoiseFamily.Voronoi ? $"_{_settings.CellOutput}" : "";
            string defaultName = $"T_Noise_{_settings.Family}{variant}_{_settings.Seed}";
            string path = EditorUtility.SaveFilePanelInProject("Save Noise Texture", defaultName, "png",
                "Choose where to save the grayscale noise texture.");
            if (string.IsNullOrEmpty(path))
                return;

            try
            {
                Texture2D saved = NoiseTextureGenerator.SaveAsset(_settings, _resolution, path, _pointFilter,
                    _mipmaps, _readable, progress =>
                        EditorUtility.DisplayCancelableProgressBar("Generating Noise Texture", defaultName, progress));
                if (saved != null)
                    EditorGUIUtility.PingObject(saved);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Could Not Save Noise Texture", exception.Message, "Close");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }
    }
}
