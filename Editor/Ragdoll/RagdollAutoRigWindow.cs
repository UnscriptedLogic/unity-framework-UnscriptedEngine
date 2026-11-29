using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UnscriptedEngine.Editor
{
    /// <summary>
    /// Detects a character's bones and builds a ragdoll with RagdollBuilder. Every change supports Undo.
    /// </summary>
    public sealed class RagdollAutoRigWindow : EditorWindow
    {
        private sealed class UndoBuildContext : IRagdollBuildContext
        {
            private readonly string actionName;

            public UndoBuildContext(string actionName)
            {
                this.actionName = actionName;
            }

            public T AddComponent<T>(GameObject target) where T : Component => Undo.AddComponent<T>(target);
            public void RemoveComponent(Component component) => Undo.DestroyObjectImmediate(component);
            public void RecordChange(Object target) => Undo.RecordObject(target, actionName);
        }

        [SerializeField]
        [Tooltip("Root of the rigged character, usually the object with the Animator.")]
        private GameObject characterRoot;

        [SerializeField]
        [Tooltip("Skeleton transforms used for each ragdoll body part.")]
        private RagdollBoneMap bones = new RagdollBoneMap();

        [SerializeField]
        [Tooltip("Mass, collider and joint tuning applied when building.")]
        private RagdollBuildSettings settings = new RagdollBuildSettings();

        [SerializeField]
        [Tooltip("Draws the detected skeleton in the Scene view.")]
        private bool previewInScene = true;

        private SerializedObject serializedWindow;
        private Vector2 scroll;
        private string statusMessage;
        private MessageType statusType;

        [MenuItem("Tools/UnscriptedEngine/Physics/Ragdoll Auto Rig")]
        private static void Open()
        {
            RagdollAutoRigWindow window = GetWindow<RagdollAutoRigWindow>("Ragdoll Auto Rig");
            if (Selection.activeGameObject != null)
                window.SetCharacterRoot(Selection.activeGameObject);
        }

        private void OnEnable()
        {
            serializedWindow = new SerializedObject(this);
            SceneView.duringSceneGui += DrawScenePreview;
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= DrawScenePreview;
            serializedWindow?.Dispose();
            serializedWindow = null;
        }

        private void OnGUI()
        {
            serializedWindow.Update();
            scroll = EditorGUILayout.BeginScrollView(scroll);

            DrawRootField();
            if (characterRoot != null)
            {
                EditorGUILayout.Space();
                DrawBoneFields();
                EditorGUILayout.Space();
                DrawSettings();
                EditorGUILayout.Space();
                DrawActions();
            }

            EditorGUILayout.EndScrollView();
            serializedWindow.ApplyModifiedProperties();
        }

        private void DrawRootField()
        {
            EditorGUI.BeginChangeCheck();
            GameObject root = (GameObject)EditorGUILayout.ObjectField(
                new GUIContent("Character Root", "Root of the rigged character, usually the object with the Animator."),
                characterRoot, typeof(GameObject), true);
            if (EditorGUI.EndChangeCheck())
                SetCharacterRoot(root);

            if (characterRoot == null)
                EditorGUILayout.HelpBox("Select a rigged character in the scene or in Prefab Mode.", MessageType.Info);
            else if (EditorUtility.IsPersistent(characterRoot))
                EditorGUILayout.HelpBox("Open the prefab in Prefab Mode or use a scene instance. Project assets cannot be edited directly.", MessageType.Warning);
        }

        private void DrawBoneFields()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Bones", EditorStyles.boldLabel);
            if (GUILayout.Button(new GUIContent("Detect Bones", "Fill every field from the Humanoid avatar or common bone names."), GUILayout.Width(110)))
                DetectBones();
            EditorGUILayout.EndHorizontal();

            for (int i = 0; i < RagdollBoneMap.BoneCount; i++)
            {
                RagdollBone bone = (RagdollBone)i;
                bool isBody = RagdollBoneMap.IsBody(bone);
                string label = ObjectNames.NicifyVariableName(bone.ToString()) + (isBody ? string.Empty : " (optional)");
                string tooltip = isBody ? "Receives a Rigidbody, collider and joint." : "Only used to size the limb above it.";

                Color previousColor = GUI.color;
                if (isBody && bones[bone] == null)
                    GUI.color = new Color(1f, 0.6f, 0.6f);

                EditorGUI.BeginChangeCheck();
                Transform assigned = (Transform)EditorGUILayout.ObjectField(new GUIContent(label, tooltip), bones[bone], typeof(Transform), true);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(this, "Assign Ragdoll Bone");
                    bones[bone] = assigned;
                    SceneView.RepaintAll();
                }

                GUI.color = previousColor;
            }
        }

        private void DrawSettings()
        {
            EditorGUILayout.LabelField("Settings", EditorStyles.boldLabel);
            SerializedProperty property = serializedWindow.FindProperty(nameof(settings));
            SerializedProperty end = property.GetEndProperty();
            property.NextVisible(true);
            while (!SerializedProperty.EqualContents(property, end))
            {
                if (property.name == "layer")
                {
                    using (new EditorGUI.DisabledScope(!settings.OverrideLayer))
                        property.intValue = EditorGUILayout.LayerField(new GUIContent(property.displayName, property.tooltip), property.intValue);
                }
                else
                {
                    EditorGUILayout.PropertyField(property, true);
                }

                if (!property.NextVisible(false))
                    break;
            }

            EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(previewInScene)));
        }

        private void DrawActions()
        {
            bool canEdit = !EditorUtility.IsPersistent(characterRoot);
            bool isValid = RagdollBuilder.Validate(characterRoot.transform, bones, out string error, settings.ResolveDetachedBones);
            if (!isValid)
                EditorGUILayout.HelpBox(error, MessageType.Warning);
            else if (settings.ResolveDetachedBones)
                DrawDetachedBodiesNotice();

            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(!canEdit || !isValid))
            {
                if (GUILayout.Button(new GUIContent("Build Ragdoll", "Replace any existing ragdoll on the mapped bones with a new one."), GUILayout.Height(28)))
                    BuildRagdoll();
            }

            using (new EditorGUI.DisabledScope(!canEdit))
            {
                if (GUILayout.Button(new GUIContent("Remove Ragdoll", "Remove joints, Rigidbodies and colliders from the mapped bones, and the RagdollComponent."), GUILayout.Height(28)))
                    RemoveRagdoll();
            }
            EditorGUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(statusMessage))
                EditorGUILayout.HelpBox(statusMessage, statusType);
        }

        private void DrawDetachedBodiesNotice()
        {
            List<RagdollBone> detached = new List<RagdollBone>();
            RagdollBuilder.CollectDetachedBodies(bones, detached);
            if (detached.Count == 0)
                return;

            EditorGUILayout.HelpBox(
                $"Not parented under their parent part: {string.Join(", ", detached)}. The joints still connect them, " +
                "and skinned bones outside the ragdoll will follow the nearest body while ragdolling. Check the result in Play Mode.",
                MessageType.Info);
        }

        private void SetCharacterRoot(GameObject root)
        {
            Undo.RecordObject(this, "Select Ragdoll Root");
            characterRoot = root;
            statusMessage = null;
            DetectBones();
        }

        private void DetectBones()
        {
            bones = characterRoot != null ? RagdollBoneFinder.FindBones(characterRoot.transform) : new RagdollBoneMap();
            serializedWindow?.Update();

            List<RagdollBone> missing = new List<RagdollBone>();
            bones.CollectMissingBodies(missing);
            if (characterRoot != null && missing.Count > 0)
                SetStatus($"Could not detect: {string.Join(", ", missing)}. Assign them manually.", MessageType.Warning);
            else if (characterRoot != null)
                SetStatus("All body bones detected. Review them in the Scene view, then build.", MessageType.Info);
            SceneView.RepaintAll();
        }

        private void BuildRagdoll()
        {
            const string actionName = "Build Ragdoll";
            int undoGroup = BeginUndoGroup(actionName);
            bool built = RagdollBuilder.TryBuild(characterRoot.transform, bones, settings, out RagdollComponent ragdoll,
                out string error, new UndoBuildContext(actionName));
            Undo.CollapseUndoOperations(undoGroup);

            if (!built)
            {
                SetStatus(error, MessageType.Error);
                return;
            }

            if (ragdoll != null)
                EditorGUIUtility.PingObject(ragdoll);
            SetStatus($"Built {RagdollBoneMap.BodyCount} bodies on {characterRoot.name}.", MessageType.Info);
        }

        private void RemoveRagdoll()
        {
            const string actionName = "Remove Ragdoll";
            int undoGroup = BeginUndoGroup(actionName);
            RagdollBuilder.Remove(characterRoot.transform, bones, new UndoBuildContext(actionName));
            Undo.CollapseUndoOperations(undoGroup);
            SetStatus($"Removed ragdoll from {characterRoot.name}.", MessageType.Info);
        }

        private static int BeginUndoGroup(string actionName)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(actionName);
            return Undo.GetCurrentGroup();
        }

        private void SetStatus(string message, MessageType type)
        {
            statusMessage = message;
            statusType = type;
            Repaint();
        }

        private void DrawScenePreview(SceneView sceneView)
        {
            if (!previewInScene || characterRoot == null || bones == null)
                return;

            Handles.color = new Color(0.3f, 0.85f, 1f);
            for (int i = 0; i < RagdollBoneMap.BoneCount; i++)
            {
                RagdollBone bone = (RagdollBone)i;
                Transform transform = bones[bone];
                if (transform == null)
                    continue;

                float size = HandleUtility.GetHandleSize(transform.position) * 0.06f;
                Handles.SphereHandleCap(0, transform.position, Quaternion.identity, size, EventType.Repaint);
                Handles.Label(transform.position, ObjectNames.NicifyVariableName(bone.ToString()), EditorStyles.miniLabel);

                if (TryGetPreviewParent(bone, out RagdollBone parent) && bones[parent] != null)
                    Handles.DrawLine(bones[parent].position, transform.position, 2f);
            }
        }

        private static bool TryGetPreviewParent(RagdollBone bone, out RagdollBone parent)
        {
            if (RagdollBoneMap.TryGetParentBody(bone, out parent))
                return true;

            switch (bone)
            {
                case RagdollBone.LeftHand: parent = RagdollBone.LeftLowerArm; return true;
                case RagdollBone.RightHand: parent = RagdollBone.RightLowerArm; return true;
                case RagdollBone.LeftFoot: parent = RagdollBone.LeftLowerLeg; return true;
                case RagdollBone.RightFoot: parent = RagdollBone.RightLowerLeg; return true;
                default: return false;
            }
        }
    }
}
