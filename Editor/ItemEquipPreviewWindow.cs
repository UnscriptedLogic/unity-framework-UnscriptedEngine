using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;

namespace UnscriptedEngine.Editor
{
    internal sealed class ItemEquipPreviewWindow : EditorWindow
    {
        private const string DefaultRigPath = "Assets/GameAssets/Prefabs/Default/DefaultPawn.prefab";
        private const long FirstEquipFragment = -1;
        private const float PreviewAspect = 16f / 9f;
        private static readonly string[] FramingOptions = { "Game View", "16:9" };
        [SerializeField] private ItemDataSO item;
        [SerializeField] private long fragmentId = FirstEquipFragment;
        [SerializeField] private GameObject rig;
        [SerializeField] private Component viewCamera;
        [SerializeField] private ItemEquipComponent hand;
        [SerializeField] private bool fixedAspect;
        private Component[] cameras = Array.Empty<Component>();
        private ItemEquipComponent[] hands = Array.Empty<ItemEquipComponent>();
        private string[] cameraNames;
        private string[] handNames;
        private ItemEquipPreviewRenderer preview;
        private Vector2 scroll;

        [MenuItem("Tools/UnscriptedEngine/Gameplay/Items/Preview Equip Pose")]
        private static void OpenFromMenu() => Open(Selection.activeObject as ItemDataSO, FirstEquipFragment);

        internal static void Open(SerializedProperty fragment)
        {
            if (fragment.serializedObject.targetObject is ItemDataSO data)
                Open(data, fragment.managedReferenceId);
        }

        private static void Open(ItemDataSO data, long referenceId)
        {
            ItemEquipPreviewWindow window = GetWindow<ItemEquipPreviewWindow>("Equip Pose");
            if (data != null)
            {
                window.item = data;
                window.fragmentId = referenceId;
            }
            window.Repaint();
        }

        private void OnEnable()
        {
            minSize = new Vector2(350f, 345f);
            if (rig == null) rig = AssetDatabase.LoadAssetAtPath<GameObject>(DefaultRigPath);
            RefreshRig();
            Undo.undoRedoPerformed += Repaint;
            Undo.postprocessModifications += RepaintOnUndoModifications;
            ObjectChangeEvents.changesPublished += RepaintOnChanges;
            EditorApplication.projectChanged += RefreshRig;
            EditorApplication.hierarchyChanged += RefreshSceneRig;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= Repaint;
            Undo.postprocessModifications -= RepaintOnUndoModifications;
            ObjectChangeEvents.changesPublished -= RepaintOnChanges;
            EditorApplication.projectChanged -= RefreshRig;
            EditorApplication.hierarchyChanged -= RefreshSceneRig;
            ReleasePreview();
        }

        private void RepaintOnChanges(ref ObjectChangeEventStream changes)
        {
            for (int i = 0; i < changes.length; i++)
            {
                if (changes.GetEventType(i) != ObjectChangeKind.ChangeAssetObjectProperties) continue;
                Repaint();
                return;
            }
        }

        private UndoPropertyModification[] RepaintOnUndoModifications(UndoPropertyModification[] modifications)
        {
            foreach (UndoPropertyModification modification in modifications)
            {
                UnityEngine.Object target = modification.currentValue?.target;
                bool rigChanged = target is Component component && rig != null && component.transform.IsChildOf(rig.transform);
                if (target == null || (target != item && !rigChanged)) continue;
                Repaint();
                break;
            }
            return modifications;
        }

        private void RefreshSceneRig()
        {
            if (rig != null && !EditorUtility.IsPersistent(rig)) RefreshRigOptions();
        }

        private void RefreshRig()
        {
            ReleasePreview();
            RefreshRigOptions();
        }

        private void RefreshRigOptions()
        {
            var views = new List<Component>();
            if (rig != null)
            {
                views.AddRange(rig.GetComponentsInChildren<CinemachineCamera>(true));
                views.AddRange(rig.GetComponentsInChildren<Camera>(true));
            }
            cameras = views.ToArray();
            hands = rig != null ? rig.GetComponentsInChildren<ItemEquipComponent>(true) : Array.Empty<ItemEquipComponent>();

            if (Array.IndexOf(cameras, viewCamera) < 0)
            {
                viewCamera = views.Find(view => view.name.IndexOf("FirstPerson", StringComparison.OrdinalIgnoreCase) >= 0);
                if (viewCamera == null && cameras.Length > 0) viewCamera = cameras[0];
            }
            if (Array.IndexOf(hands, hand) < 0)
            {
                hand = Array.Find(hands, component => !component.MirrorsHeldPose);
                if (hand == null && hands.Length > 0) hand = hands[0];
            }
            cameraNames = Array.ConvertAll(cameras, camera => camera.name);
            handNames = Array.ConvertAll(hands, component =>
                (component.MirrorsHeldPose ? "Left" : "Right") + " — " + component.LocalEquipAnchor.name);
            Repaint();
        }

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            try
            {
                DrawInputs();
                if (item == null)
                {
                    EditorGUILayout.HelpBox("Choose an item with an Equip fragment.", MessageType.Info);
                    return;
                }

                using var serializedItem = new SerializedObject(item);
                SerializedProperty property = FindEquipFragment(serializedItem);
                if (property == null)
                {
                    EditorGUILayout.HelpBox("Open the Equip fragment to choose a pose to preview.", MessageType.Info);
                    return;
                }

                if (DrawPreview((UItemFragEquip)property.managedReferenceValue, property.FindPropertyRelative("leftHandMirrorChildPath").stringValue))
                    EditorGUILayout.LabelField("Resting pose", EditorStyles.miniLabel);
                DrawPoseFields(property, hand != null && hand.MirrorsHeldPose);
                if (serializedItem.ApplyModifiedProperties()) Repaint();
            }
            finally { EditorGUILayout.EndScrollView(); }
        }

        private void DrawInputs()
        {
            ItemDataSO selected = (ItemDataSO)EditorGUILayout.ObjectField("Item", item, typeof(ItemDataSO), false);
            if (item != selected)
            {
                item = selected;
                fragmentId = FirstEquipFragment;
            }

            GameObject selectedRig = (GameObject)EditorGUILayout.ObjectField("Pawn rig", rig, typeof(GameObject), true);
            if (rig != selectedRig)
            {
                rig = selectedRig;
                RefreshRig();
            }

            if (cameras.Length > 0)
                viewCamera = cameras[EditorGUILayout.Popup("First-person camera", Mathf.Max(0, Array.IndexOf(cameras, viewCamera)), cameraNames)];
            if (hands.Length > 0)
                hand = hands[EditorGUILayout.Popup("Equip hand", Mathf.Max(0, Array.IndexOf(hands, hand)), handNames)];
            fixedAspect = EditorGUILayout.Popup("Framing", fixedAspect ? 1 : 0, FramingOptions) == 1;
        }

        private bool DrawPreview(UItemFragEquip fragment, string mirrorPath)
        {
            if (viewCamera == null || hand == null || fragment.GetVisualPrefab(hand.MirrorsHeldPose) == null)
            {
                ReleasePreview();
                string message = viewCamera == null || hand == null
                    ? "Choose a pawn rig with a camera and an ItemEquipComponent."
                    : "Assign a held visual prefab in the Equip fragment.";
                EditorGUILayout.HelpBox(message, MessageType.Info);
                return false;
            }

            Rect area = GUILayoutUtility.GetRect(0f, Mathf.Clamp(position.height - 230f, 155f, 410f), GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return true;
            EditorGUI.DrawRect(area, new Color(0.10f, 0.11f, 0.12f));
            Vector2 gameView = fixedAspect ? Vector2.zero : Handles.GetMainGameViewSize();
            float aspect = gameView.x > 0f && gameView.y > 0f ? gameView.x / gameView.y : PreviewAspect;
            float width = Mathf.Min(area.width, area.height * aspect);
            float height = width / aspect;
            if (width < 2f || height < 2f) return true;
            Rect viewport = new Rect(area.center.x - width * 0.5f, area.center.y - height * 0.5f, width, height);
            preview ??= new ItemEquipPreviewRenderer();
            preview.Draw(viewport, viewCamera, hand, fragment, mirrorPath);
            return true;
        }

        private SerializedProperty FindEquipFragment(SerializedObject serializedItem)
        {
            SerializedProperty fragments = serializedItem.FindProperty("fragments");
            for (int i = 0; i < fragments.arraySize; i++)
            {
                SerializedProperty fragment = fragments.GetArrayElementAtIndex(i);
                if (fragment.managedReferenceValue is UItemFragEquip &&
                    (fragmentId == FirstEquipFragment || fragment.managedReferenceId == fragmentId)) return fragment;
            }
            return null;
        }

        private static void DrawPoseFields(SerializedProperty fragment, bool mirrored)
        {
            SerializedProperty overridePose = fragment.FindPropertyRelative("overrideLeftHandPose");
            if (mirrored) EditorGUILayout.PropertyField(overridePose);
            bool useOverride = mirrored && overridePose.boolValue;
            EditorGUILayout.PropertyField(fragment.FindPropertyRelative(useOverride ? "leftHandPosition" : "anchorPosition"));
            EditorGUILayout.PropertyField(fragment.FindPropertyRelative(useOverride ? "leftHandRotation" : "anchorRotation"));
        }

        private void ReleasePreview()
        {
            preview?.Dispose();
            preview = null;
        }
    }
}
