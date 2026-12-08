using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnscriptedEngine.UI
{
    internal abstract class UIAnimPreviewEditor : UnityEditor.Editor
    {
        private const float EndPoseHold = 0.35f;
        private static UIAnimPreviewEditor activePreview;
        private readonly List<UIAnimComponent> previewMembers = new();
        private double startedAt;
        private float previewDuration;
        private bool entering;
        protected bool IsPreviewing => previewMembers.Count > 0;
        protected static bool HasActivePreview => activePreview != null;

        public override void OnInspectorGUI()
        {
            using (new EditorGUI.DisabledScope(previewMembers.Count > 0))
                DrawSettings();

            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode ||
                       EditorUtility.IsPersistent(target) || !((Behaviour)target).isActiveAndEnabled))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Preview In")) StartPreview(true);
                if (GUILayout.Button("Preview Out")) StartPreview(false);
            }

            if (previewMembers.Count > 0 && GUILayout.Button("Stop Preview"))
                StopPreview();
        }

        private void StartPreview(bool visible)
        {
            if (activePreview != null) activePreview.StopPreview();
            entering = visible;
            previewDuration = 0f;
            CollectPreviewMembers();

            if (previewMembers.Count == 0) return;
            activePreview = this;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += StopPreview;
            EditorSceneManager.sceneSaving += OnSceneSaving;
            PrefabStage.prefabSaving += OnPrefabSaving;
            Tick();
        }

        protected virtual void DrawSettings() => DrawDefaultInspector();
        protected abstract void CollectPreviewMembers();

        protected void AddPreviewMember(UIAnimComponent member)
        {
            if (member == null || !member.isActiveAndEnabled || previewMembers.Contains(member))
                return;

            previewMembers.Add(member);
            member.BeginEditorPreview(entering);
            previewDuration = Mathf.Max(previewDuration, member.GetEditorPreviewDuration(entering));
        }

        private void Tick()
        {
            float elapsed = (float)(EditorApplication.timeSinceStartup - startedAt);
            if (elapsed >= previewDuration + EndPoseHold || target == null || !((Behaviour)target).isActiveAndEnabled)
            {
                StopPreview();
                return;
            }

            foreach (UIAnimComponent member in previewMembers)
                if (member != null && member.isActiveAndEnabled) member.SampleEditorPreview(entering, elapsed);
            RefreshViews();
        }

        private void StopPreview()
        {
            if (previewMembers.Count == 0) return;
            activePreview = null;
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= StopPreview;
            EditorSceneManager.sceneSaving -= OnSceneSaving;
            PrefabStage.prefabSaving -= OnPrefabSaving;
            foreach (UIAnimComponent member in previewMembers)
                if (member != null) member.EndEditorPreview();
            previewMembers.Clear();
            RefreshViews();
        }

        protected virtual void OnDisable() => StopPreview();
        private void OnPlayModeChanged(PlayModeStateChange state) => StopPreview();
        private void OnSceneSaving(Scene scene, string path) => StopPreview();
        private void OnPrefabSaving(GameObject root) => StopPreview();

        private void RefreshViews()
        {
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
            Repaint();
        }
    }

    [CustomEditor(typeof(UIAnimGroup))]
    internal sealed class UIAnimGroupEditor : UIAnimPreviewEditor
    {
        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();
            using (new EditorGUI.DisabledScope(IsPreviewing || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button(new GUIContent("Find UI Anims", "Replace Animations with enabled effects on this GameObject and all its children, including inactive children.")))
                    FindUIAnims();
            }
        }

        private void FindUIAnims()
        {
            UIAnimComponent[] members = ((UIAnimGroup)target).GetComponentsInChildren<UIAnimComponent>(true);
            members = System.Array.FindAll(members, member => member != null && member.enabled);
            serializedObject.Update();
            SerializedProperty animations = serializedObject.FindProperty("animations");
            animations.arraySize = members.Length;
            for (int i = 0; i < members.Length; i++)
                animations.GetArrayElementAtIndex(i).objectReferenceValue = members[i];
            serializedObject.ApplyModifiedProperties();
        }

        protected override void CollectPreviewMembers()
        {
            serializedObject.Update();
            SerializedProperty animations = serializedObject.FindProperty("animations");
            for (int i = 0; i < animations.arraySize; i++)
                AddPreviewMember(animations.GetArrayElementAtIndex(i).objectReferenceValue as UIAnimComponent);
        }
    }

    [CustomEditor(typeof(UIAnimComponent), true)]
    internal sealed class UIAnimComponentEditor : UIAnimPreviewEditor
    {
        private enum SettingsSection { Entry, Exit, Shared }

        private bool editingPivot;

        protected override void DrawSettings()
        {
            serializedObject.Update();
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));

            DrawSection(SettingsSection.Entry, "Entry");
            DrawSection(SettingsSection.Exit, "Exit");
            DrawSection(SettingsSection.Shared, "Shared Settings");

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("easing"));
                if (EditorGUILayout.DropdownButton(new GUIContent("Presets"), FocusType.Passive, GUILayout.Width(70f)))
                    UIAnimCurvePresets.ShowMenu((UIAnimComponent)target);
            }
            serializedObject.ApplyModifiedProperties();
        }

        private void DrawSection(SettingsSection section, string heading)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(heading, EditorStyles.boldLabel);
            using SerializedProperty property = serializedObject.GetIterator();
            if (!property.NextVisible(true)) return;

            do
            {
                string name = property.name;
                if (name is "m_Script" or "easing" || GetSection(name) != section)
                    continue;

                if (target is UIAnimImprovedShadows animation && name is "enterShadows" or "exitShadows")
                {
                    DrawShadowPoses(property, animation.GetComponent<ImprovedShadow>());
                    continue;
                }

                bool disableDirection = name == "exitDirection" && target is UIAnimReveal &&
                    !serializedObject.FindProperty("overrideExitDirection").boolValue;
                using (new EditorGUI.DisabledScope(disableDirection))
                    EditorGUILayout.PropertyField(property, true);
            }
            while (property.NextVisible(false));
        }

        private static void DrawShadowPoses(SerializedProperty poses, ImprovedShadow shadow)
        {
            if (shadow == null) return;

            for (int i = 0; i < poses.arraySize; i++)
            {
                bool unused = i >= shadow.ShadowCount;
                string label = i == 0 ? "Primary Shadow" : $"Additional Shadow {i}";
                using (new EditorGUI.DisabledScope(unused))
                    EditorGUILayout.PropertyField(poses.GetArrayElementAtIndex(i),
                        new GUIContent(unused ? label + " (Unused)" : label), true);
            }

            if (poses.arraySize >= shadow.ShadowCount ||
                !GUILayout.Button(new GUIContent("Add Missing Layers", "Copy the current settings of unconfigured shadows into this section.")))
                return;

            int firstMissing = poses.arraySize;
            poses.arraySize = shadow.ShadowCount;
            for (int i = firstMissing; i < poses.arraySize; i++)
            {
                shadow.GetShadowSettings(i, out Color color, out Vector2 offset, out float angle, out bool useGraphicAlpha);
                SerializedProperty pose = poses.GetArrayElementAtIndex(i);
                pose.FindPropertyRelative("color").colorValue = color;
                pose.FindPropertyRelative("offset").vector2Value = offset;
                pose.FindPropertyRelative("angle").floatValue = angle;
                pose.FindPropertyRelative("useGraphicAlpha").boolValue = useGraphicAlpha;
                pose.FindPropertyRelative("delay").floatValue = 0f;
            }
        }

        private SettingsSection GetSection(string name)
        {
            if (name.StartsWith("enter", System.StringComparison.Ordinal) ||
                (target is UIAnimReveal && name == "direction"))
                return SettingsSection.Entry;

            if (name.StartsWith("exit", System.StringComparison.Ordinal) ||
                (target is UIAnimReveal && name == "overrideExitDirection"))
                return SettingsSection.Exit;

            return SettingsSection.Shared;
        }

        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();
            if (target is UIAnimRotate or UIAnimScale)
            {
                using (new EditorGUI.DisabledScope(HasActivePreview || EditorApplication.isPlayingOrWillChangePlaymode ||
                           EditorUtility.IsPersistent(target)))
                {
                    EditorGUI.BeginChangeCheck();
                    editingPivot = GUILayout.Toggle(editingPivot, "Edit Pivot in Scene", EditorStyles.miniButton);
                    if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
                }
            }
            if (target is UIAnimReveal reveal && !reveal.SupportsImageMaterial)
                EditorGUILayout.HelpBox("This Image's shader does not support UIAnimReveal. The animation leaves its material unchanged.", MessageType.Info);
        }

        private void OnSceneGUI()
        {
            if (!editingPivot || target is not UIAnimComponent animation || HasActivePreview ||
                EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            RectTransform rect = (RectTransform)animation.transform;
            serializedObject.Update();
            SerializedProperty pivot = serializedObject.FindProperty("pivotOffset");
            Vector3 position = rect.TransformPoint(pivot.vector2Value);
            Vector3 horizontal = rect.TransformVector(Vector3.right).normalized;
            Vector3 normal = Vector3.Cross(horizontal, rect.TransformVector(Vector3.up)).normalized;
            if (normal == Vector3.zero) return;

            using (new Handles.DrawingScope(Color.cyan))
            {
                Handles.DrawDottedLine(rect.position, position, 4f);
                Handles.Label(position, animation is UIAnimScale ? "Scale Pivot" : "Rotation Pivot");
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.Slider2D(position, normal, horizontal, Vector3.Cross(normal, horizontal),
                    HandleUtility.GetHandleSize(position) * 0.09f, Handles.DotHandleCap, Vector2.zero);
                if (EditorGUI.EndChangeCheck())
                {
                    pivot.vector2Value = rect.InverseTransformPoint(moved);
                    serializedObject.ApplyModifiedProperties();
                    Repaint();
                }
            }
        }

        protected override void CollectPreviewMembers() => AddPreviewMember((UIAnimComponent)target);
    }
}
