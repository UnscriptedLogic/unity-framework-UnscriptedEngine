using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace UnscriptedEngine.Editor
{
    internal sealed class HumanoidAutoRigWindow : EditorWindow
    {
        [SerializeField] private GameObject source;
        [SerializeField] private int yaw;
        [SerializeField] private bool mirror = true;
        [SerializeField] private Vector3[] markers = new Vector3[HumanoidSkeleton.MarkerNames.Length];
        [SerializeField] private int placed;
        [SerializeField] private int activeMarker;
        [SerializeField] private int view;
        [SerializeField] private float zoom = 1f;
        [SerializeField] private AnimationClip clip;

        private HumanoidRigModel model;
        private HumanoidSkeleton.Bone[] skeleton;
        private HumanoidRig rig;
        private PreviewRenderUtility preview;
        private PlayableGraph graph;
        private AnimationClipPlayable clipPlayable;
        private Material fallbackMaterial;
        private float clipTime;
        private bool inspectJoints;
        private bool showWeights;
        private int selectedJoint;
        private Vector3 jointPosition;
        private string[] jointNames;
        private float[] jointInfluence;
        private string error;

        [MenuItem("Tools/UnscriptedEngine/Humanoid Auto Rig")]
        private static void Open()
        {
            HumanoidAutoRigWindow window = GetWindow<HumanoidAutoRigWindow>("Humanoid Auto Rig");
            if (Selection.activeGameObject != null && Selection.activeGameObject != window.source)
                window.SetSource(Selection.activeGameObject);
        }

        private void OnEnable()
        {
            minSize = new Vector2(430f, 475f);
            ReloadModel();
        }

        private void OnDisable()
        {
            ClearRig();
            preview?.Cleanup();
            preview = null;
            DestroyImmediate(fallbackMaterial);
        }

        private void OnGUI()
        {
            GameObject selected = (GameObject)EditorGUILayout.ObjectField("Unrigged Model", source, typeof(GameObject), true);
            if (selected != source || (source == null && model != null))
                SetSource(selected);
            if (!string.IsNullOrEmpty(error))
                EditorGUILayout.HelpBox(error, MessageType.Warning);
            if (model == null)
            {
                if (source == null)
                    EditorGUILayout.HelpBox("Select an upright T-pose model with one body mesh.", MessageType.Info);
                else if (GUILayout.Button("Reload Model"))
                    ReloadModel();
                return;
            }

            DrawLandmarkControls();
            Rect area = GUILayoutUtility.GetRect(1f, 10000f, 190f, 10000f, GUILayout.ExpandHeight(true));
            DrawPreview(area);
            DrawRigControls();
        }

        private void DrawLandmarkControls()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Rotate Model 90°", GUILayout.Width(120f)))
                    RotateModel();
                view = GUILayout.Toolbar(view, new[] { "Front", "Side" });
                zoom = GUILayout.HorizontalSlider(zoom, 0.5f, 2f, GUILayout.Width(60f));
            }
            if (rig != null)
            {
                if (GUILayout.Button("Edit Landmarks"))
                    ClearRig();
                return;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                activeMarker = EditorGUILayout.Popup("Landmark", activeMarker, HumanoidSkeleton.MarkerNames);
                mirror = GUILayout.Toggle(mirror, "Mirror", GUILayout.Width(58f));
                if (GUILayout.Button("Reset", GUILayout.Width(48f)))
                    ResetMarkers();
            }
            if (IsPlaced(activeMarker))
            {
                EditorGUI.BeginChangeCheck();
                Vector3 position = EditorGUILayout.Vector3Field("Position", markers[activeMarker]);
                if (EditorGUI.EndChangeCheck())
                    SetMarker(activeMarker, position);
            }
            EditorGUILayout.LabelField("Click to place. Shift-click to place off-surface or adjust without changing depth.", EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawRigControls()
        {
            int total = HumanoidSkeleton.MarkerNames.Length;
            int count = 0;
            for (int i = 0; i < total; i++)
                if (IsPlaced(i))
                    count++;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"{count}/{total} landmarks");
                using (new EditorGUI.DisabledScope(count != total || rig != null))
                    if (GUILayout.Button("Generate Rig"))
                        GenerateRig();
                using (new EditorGUI.DisabledScope(rig == null))
                    if (GUILayout.Button("Save Rigged Prefab"))
                        SaveRig();
            }

            if (rig == null)
                return;
            inspectJoints = EditorGUILayout.Foldout(inspectJoints, "Joint Positions and Weights", true);
            if (inspectJoints)
                DrawJointControls();

            AnimationClip nextClip = (AnimationClip)EditorGUILayout.ObjectField("Humanoid Preview Clip", clip, typeof(AnimationClip), false);
            if (nextClip != clip)
            {
                clip = nextClip;
                SetupClip();
            }
            if (clip != null && !clip.humanMotion)
                EditorGUILayout.HelpBox("Choose a clip imported as Humanoid.", MessageType.Info);
            if (graph.IsValid())
            {
                EditorGUI.BeginChangeCheck();
                clipTime = EditorGUILayout.Slider("Preview Time", clipTime, 0f, clip.length);
                if (EditorGUI.EndChangeCheck())
                    SampleClip();
            }
        }

        private void DrawJointControls()
        {
            int next = EditorGUILayout.Popup("Joint", selectedJoint, jointNames);
            if (next != selectedJoint)
            {
                selectedJoint = next;
                RefreshJointControls();
            }
            jointPosition = EditorGUILayout.Vector3Field("Rest Position", jointPosition);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                showWeights = EditorGUILayout.ToggleLeft("Show Rest-Pose Weights", showWeights);
                if (EditorGUI.EndChangeCheck())
                {
                    jointInfluence = showWeights ? HumanoidSkinWeights.ReadInfluence(rig.Mesh, selectedJoint) : null;
                    SetupClip();
                }
                using (new EditorGUI.DisabledScope(jointPosition.Equals(skeleton[selectedJoint].Position)))
                {
                    if (GUILayout.Button("Apply and Rebind"))
                    {
                        try
                        {
                            BuildRig(HumanoidSkeleton.MoveJoint(skeleton, selectedJoint, jointPosition, model.Bounds));
                            error = null;
                        }
                        catch (Exception exception) { error = exception.Message; }
                    }
                }
            }
        }

        private void DrawPreview(Rect area)
        {
            if (area.width < 2f || area.height < 2f)
                return;
            preview ??= new PreviewRenderUtility();
            Camera camera = preview.camera;
            Quaternion rotation = Quaternion.Euler(0f, view == 0 ? 180f : 270f, 0f);
            float distance = model.Bounds.size.magnitude * 2f;
            Vector3 center = model.Bounds.center;
            float aspect = area.width / area.height;
            float width = view == 0 ? model.Bounds.size.x : model.Bounds.size.z;
            camera.orthographic = true;
            camera.orthographicSize = Mathf.Max(model.Bounds.extents.y, width * 0.5f / aspect) * 1.17f / zoom;
            camera.aspect = aspect;
            camera.transform.SetPositionAndRotation(center + rotation * Vector3.back * distance, rotation);
            camera.nearClipPlane = distance * 0.01f;
            camera.farClipPlane = distance * 3f;

            Event current = Event.current;
            if (rig == null && current.type == EventType.MouseDown && current.button == 0 && area.Contains(current.mousePosition))
            {
                var coordinates = new Vector3((current.mousePosition.x - area.x) / area.width,
                    1f - (current.mousePosition.y - area.y) / area.height, 0f);
                Ray ray = camera.ViewportPointToRay(coordinates);
                Vector3 depth = IsPlaced(activeMarker) ? markers[activeMarker] : center;
                Vector3 point;
                if (current.shift)
                    point = ray.GetPoint(Vector3.Dot(depth - ray.origin, ray.direction));
                else if (!model.TryPick(ray, out point))
                    return;

                bool advance = !IsPlaced(activeMarker);
                SetMarker(activeMarker, point);
                if (advance)
                {
                    GUI.FocusControl(null);
                    SelectNextUnsetMarker();
                }
                current.Use();
                Repaint();
            }
            if (current.type != EventType.Repaint)
                return;

            camera.clearFlags = CameraClearFlags.Color;
            camera.backgroundColor = new Color(0.18f, 0.18f, 0.18f);
            preview.ambientColor = Color.gray;
            preview.lights[0].intensity = 1.15f;
            preview.lights[0].transform.rotation = rotation * Quaternion.Euler(35f, 30f, 0f);
            preview.lights[1].intensity = 0.65f;
            preview.lights[1].transform.rotation = rotation * Quaternion.Euler(340f, 220f, 0f);

            preview.BeginPreview(area, GUIStyle.none);
            try
            {
                camera.aspect = aspect;
                if (rig == null)
                    DrawSourceMesh();
                preview.Render(true);
            }
            finally
            {
                GUI.DrawTexture(area, preview.EndPreview(), ScaleMode.StretchToFill, false);
            }
            camera.aspect = aspect;
            DrawOverlay(area, camera);
        }

        private void DrawSourceMesh()
        {
            for (int i = 0; i < model.Mesh.subMeshCount; i++)
            {
                Material material = i < model.Materials.Length ? model.Materials[i] : null;
                if (material == null)
                {
                    fallbackMaterial ??= new Material(Shader.Find("Unlit/Color")) { hideFlags = HideFlags.HideAndDontSave, color = Color.gray };
                    material = fallbackMaterial;
                }
                preview.DrawMesh(model.Mesh, model.MeshToCharacter, material, i);
            }
        }

        private void DrawOverlay(Rect area, Camera camera)
        {
            GUI.BeginGroup(area);
            Handles.BeginGUI();
            Color previous = Handles.color;
            if (rig != null)
            {
                DrawWeights(area, camera);
                Handles.color = new Color(0.3f, 0.9f, 1f);
                for (int i = 0; i < skeleton.Length; i++)
                {
                    int parent = skeleton[i].Parent;
                    if (parent >= 0)
                        Handles.DrawLine(Project(camera, area, rig.Bones[parent].position), Project(camera, area, rig.Bones[i].position), 2f);
                }
                if (inspectJoints)
                {
                    Handles.color = Color.yellow;
                    Handles.DrawSolidDisc(Project(camera, area, rig.Bones[selectedJoint].position), Vector3.forward, 5f);
                }
            }
            else
            {
                for (int i = 0; i < markers.Length; i++)
                {
                    if (!IsPlaced(i))
                        continue;
                    Vector3 point = Project(camera, area, markers[i]);
                    Handles.color = activeMarker == i ? Color.yellow : new Color(0.3f, 0.9f, 1f);
                    Handles.DrawSolidDisc(point, Vector3.forward, activeMarker == i ? 5f : 3f);
                    if (activeMarker == i)
                        GUI.Label(new Rect(point.x + 8f, point.y - 10f, 135f, 20f), HumanoidSkeleton.MarkerNames[i], EditorStyles.whiteMiniLabel);
                }
            }
            Handles.color = previous;
            Handles.EndGUI();
            GUI.EndGroup();
        }

        private void DrawWeights(Rect area, Camera camera)
        {
            if (jointInfluence == null)
                return;

            // Limit editor draws on large meshes while retaining the distribution across the body.
            int stride = Mathf.Max(1, Mathf.CeilToInt(jointInfluence.Length / 3000f));
            for (int i = 0; i < jointInfluence.Length; i += stride)
            {
                float weight = jointInfluence[i];
                if (weight <= 0f)
                    continue;
                Vector3 point = Project(camera, area, model.Vertices[i]);
                Color color = Color.Lerp(new Color(0.2f, 0.4f, 1f), new Color(1f, 0.35f, 0.1f), weight);
                EditorGUI.DrawRect(new Rect(point.x - 1.5f, point.y - 1.5f, 3f, 3f), color);
            }
        }

        private static Vector3 Project(Camera camera, Rect area, Vector3 position)
        {
            Vector3 viewport = camera.WorldToViewportPoint(position);
            return new Vector3(viewport.x * area.width, (1f - viewport.y) * area.height);
        }

        private void SetSource(GameObject next)
        {
            source = next;
            yaw = 0;
            zoom = 1f;
            ResetMarkers();
            ReloadModel();
        }

        private void RotateModel()
        {
            // Keep existing landmarks attached to the model when adjusting forward.
            Quaternion turn = Quaternion.Euler(0f, 90f, 0f);
            for (int i = 0; i < markers.Length; i++)
                if (IsPlaced(i))
                    markers[i] = turn * markers[i];
            yaw = (yaw + 90) % 360;
            ReloadModel();
        }

        private void ReloadModel()
        {
            ClearRig();
            model = null;
            error = null;
            if (source == null)
                return;
            try { model = new HumanoidRigModel(source, yaw); }
            catch (Exception exception) { error = exception.Message; }
        }

        private void ResetMarkers()
        {
            placed = 0;
            activeMarker = 0;
            ClearRig();
            error = null;
        }

        private bool IsPlaced(int index) => (placed & (1 << index)) != 0;

        private void SetMarker(int index, Vector3 point)
        {
            ClearRig();
            error = null;
            markers[index] = point;
            placed |= 1 << index;
            if (!mirror || index < HumanoidSkeleton.FirstLeftMarker)
                return;
            int opposite = index < HumanoidSkeleton.FirstRightMarker
                ? index + HumanoidSkeleton.PairedMarkerCount : index - HumanoidSkeleton.PairedMarkerCount;
            float center = IsPlaced(1) ? markers[1].x : model.Bounds.center.x;
            point.x = center * 2f - point.x;
            markers[opposite] = point;
            placed |= 1 << opposite;
        }

        private void SelectNextUnsetMarker()
        {
            for (int i = 1; i < markers.Length; i++)
            {
                int candidate = (activeMarker + i) % markers.Length;
                if (IsPlaced(candidate))
                    continue;
                activeMarker = candidate;
                return;
            }
        }

        private void GenerateRig()
        {
            error = null;
            try
            {
                BuildRig(HumanoidSkeleton.Fit(markers, model.Bounds));
            }
            catch (Exception exception)
            {
                ClearRig();
                error = exception.Message;
            }
            Repaint();
        }

        private void BuildRig(HumanoidSkeleton.Bone[] fitted)
        {
            preview ??= new PreviewRenderUtility();
            var next = new HumanoidRig(source.name, model, fitted);
            try { preview.AddSingleGO(next.Root); }
            catch
            {
                next.Dispose();
                throw;
            }

            ClearRig();
            skeleton = fitted;
            rig = next;
            jointNames = Array.ConvertAll(skeleton, bone => ObjectNames.NicifyVariableName(bone.HumanBone.ToString()));
            RefreshJointControls();
            SetupClip();
        }

        private void RefreshJointControls()
        {
            jointPosition = skeleton[selectedJoint].Position;
            jointInfluence = showWeights ? HumanoidSkinWeights.ReadInfluence(rig.Mesh, selectedJoint) : null;
        }

        private void SaveRig()
        {
            string path = EditorUtility.SaveFilePanelInProject("Save Rigged Prefab", source.name + " Rigged", "prefab", "Choose a destination in Assets.");
            if (string.IsNullOrEmpty(path))
                return;
            error = null;
            try
            {
                StopClip();
                GameObject prefab = rig.SavePrefab(path);
                EditorGUIUtility.PingObject(prefab);
                Selection.activeObject = prefab;
            }
            catch (Exception exception) { error = exception.Message; }
            finally { SetupClip(); }
        }

        private void SetupClip()
        {
            StopClip();
            if (showWeights || clip == null || !clip.humanMotion)
                return;
            graph = PlayableGraph.Create("Humanoid Auto Rig Preview");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            clipPlayable = AnimationClipPlayable.Create(graph, clip);
            AnimationPlayableOutput output = AnimationPlayableOutput.Create(graph, "Humanoid", rig.Animator);
            output.SetSourcePlayable(clipPlayable);
            graph.Play();
            clipTime = Mathf.Clamp(clipTime, 0f, clip.length);
            SampleClip();
        }

        private void SampleClip()
        {
            clipPlayable.SetTime(clipTime);
            graph.Evaluate(0f);
            rig.Root.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            Repaint();
        }

        private void StopClip()
        {
            if (!graph.IsValid())
                return;
            graph.Destroy();
            rig.Root.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            for (int i = 0; i < rig.Bones.Length; i++)
            {
                rig.Bones[i].rotation = Quaternion.identity;
                rig.Bones[i].position = skeleton[i].Position;
            }
        }

        private void ClearRig()
        {
            StopClip();
            rig?.Dispose();
            rig = null;
            skeleton = null;
            jointInfluence = null;
        }
    }
}
