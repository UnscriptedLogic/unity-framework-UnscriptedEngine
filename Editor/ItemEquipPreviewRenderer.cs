using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnscriptedEngine.Editor
{
    internal sealed class ItemEquipPreviewRenderer : IDisposable
    {
        private readonly PreviewRenderUtility preview = new PreviewRenderUtility();
        private readonly List<(Transform Source, Transform Preview)> anchors = new();
        private GameObject anchorRoot;
        private GameObject sourcePrefab;
        private Transform visual;
        private string mirrorChildPath;

        public ItemEquipPreviewRenderer()
        {
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = new Color(0.16f, 0.17f, 0.19f);
            preview.ambientColor = Color.gray;
            preview.lights[0].intensity = 1.15f;
            preview.lights[1].intensity = 0.65f;
        }

        public void Draw(Rect area, Component cameraSource, ItemEquipComponent hand, UItemFragEquip fragment, string mirrorPath)
        {
            Transform anchor = hand.LocalEquipAnchor;
            if (anchorRoot == null || !MatchesAnchorHierarchy(anchor)) SetAnchor(anchor);
            foreach ((Transform source, Transform target) in anchors) CopyLocalTransform(source, target);

            GameObject prefab = fragment.GetVisualPrefab(hand.MirrorsHeldPose);
            if (visual == null || sourcePrefab != prefab || mirrorChildPath != mirrorPath)
            {
                if (visual != null) Object.DestroyImmediate(visual.gameObject);
                sourcePrefab = prefab;
                mirrorChildPath = mirrorPath;
                visual = CreateVisual(prefab.transform, anchors[^1].Preview);
            }
            fragment.ApplyVisualPose(visual, hand.MirrorsHeldPose);

            ConfigureCamera(cameraSource);
            preview.BeginPreview(area, GUIStyle.none);
            try
            {
                preview.camera.aspect = area.width / area.height;
                preview.Render(true);
            }
            finally
            {
                Texture texture = preview.EndPreview();
                if (texture != null) GUI.DrawTexture(area, texture, ScaleMode.StretchToFill, false);
            }
        }

        private bool MatchesAnchorHierarchy(Transform anchor)
        {
            for (int i = anchors.Count - 1; i >= 0; i--)
            {
                if (anchor == null || anchors[i].Source != anchor) return false;
                anchor = anchor.parent;
            }
            return anchor == null;
        }

        private void ConfigureCamera(Component source)
        {
            LensSettings lens = source is CinemachineCamera cinemachine ? cinemachine.Lens : LensSettings.FromCamera((Camera)source);
            Camera camera = preview.camera;
            camera.transform.SetPositionAndRotation(source.transform.position,
                source.transform.rotation * Quaternion.AngleAxis(lens.Dutch, Vector3.forward));
            camera.orthographic = lens.Orthographic;
            camera.orthographicSize = lens.OrthographicSize;
            camera.nearClipPlane = lens.NearClipPlane;
            camera.farClipPlane = lens.FarClipPlane;
            camera.usePhysicalProperties = lens.IsPhysicalCamera;
            if (lens.IsPhysicalCamera)
            {
                camera.sensorSize = lens.PhysicalProperties.SensorSize;
                camera.lensShift = lens.PhysicalProperties.LensShift;
                camera.gateFit = lens.PhysicalProperties.GateFit;
                camera.focalLength = Camera.FieldOfViewToFocalLength(lens.FieldOfView, camera.sensorSize.y);
            }
            else camera.fieldOfView = lens.FieldOfView;
            preview.lights[0].transform.rotation = camera.transform.rotation * Quaternion.Euler(38f, 25f, 0f);
            preview.lights[1].transform.rotation = camera.transform.rotation * Quaternion.Euler(335f, 215f, 0f);
        }

        private void SetAnchor(Transform source)
        {
            if (anchorRoot != null) Object.DestroyImmediate(anchorRoot);
            anchorRoot = new GameObject("Equip pose preview") { hideFlags = HideFlags.HideAndDontSave };
            preview.AddSingleGO(anchorRoot);
            anchors.Clear();
            AddAnchorParents(source);
        }

        private void AddAnchorParents(Transform source)
        {
            if (source.parent != null) AddAnchorParents(source.parent);
            Transform parent = anchors.Count == 0 ? anchorRoot.transform : anchors[^1].Preview;
            anchors.Add((source, CreateTransform(source, parent)));
        }

        private static Transform CreateVisual(Transform source, Transform anchor)
        {
            // Build only the render hierarchy so ExecuteAlways scripts, audio, and physics stay out of the preview.
            var transforms = new Dictionary<Transform, Transform>();
            var renderers = new Dictionary<Renderer, Renderer>();
            Transform root = CloneHierarchy(source, anchor, transforms);
            foreach ((Transform original, Transform clone) in transforms)
            {
                if (original.TryGetComponent(out MeshRenderer meshRenderer) && original.TryGetComponent(out MeshFilter filter))
                {
                    clone.gameObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                    MeshRenderer mesh = clone.gameObject.AddComponent<MeshRenderer>();
                    CopyRenderer(meshRenderer, mesh);
                    renderers.Add(meshRenderer, mesh);
                }
                if (original.TryGetComponent(out SkinnedMeshRenderer skinned))
                {
                    SkinnedMeshRenderer mesh = clone.gameObject.AddComponent<SkinnedMeshRenderer>();
                    CopySkinnedMesh(skinned, mesh, transforms);
                    renderers.Add(skinned, mesh);
                }
                if (original.TryGetComponent(out SpriteRenderer sprite))
                {
                    SpriteRenderer target = clone.gameObject.AddComponent<SpriteRenderer>();
                    EditorUtility.CopySerialized(sprite, target);
                    renderers.Add(sprite, target);
                }
            }
            foreach ((Transform original, Transform clone) in transforms)
                if (original.TryGetComponent(out LODGroup lods) && lods.enabled)
                    CopyLODs(lods, clone.gameObject.AddComponent<LODGroup>(), renderers);
            return root;
        }

        private static Transform CloneHierarchy(Transform source, Transform parent, Dictionary<Transform, Transform> transforms)
        {
            Transform clone = CreateTransform(source, parent);
            transforms.Add(source, clone);
            clone.gameObject.SetActive(source.gameObject.activeSelf);
            foreach (Transform child in source) CloneHierarchy(child, clone, transforms);
            return clone;
        }

        private static Transform CreateTransform(Transform source, Transform parent)
        {
            var clone = new GameObject(source.name) { hideFlags = HideFlags.HideAndDontSave, layer = source.gameObject.layer };
            clone.transform.SetParent(parent, false);
            CopyLocalTransform(source, clone.transform);
            return clone.transform;
        }

        private static void CopyLocalTransform(Transform source, Transform target)
        {
            target.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
            target.localScale = source.localScale;
        }

        private static void CopyRenderer(Renderer source, Renderer target)
        {
            target.enabled = source.enabled;
            target.sharedMaterials = source.sharedMaterials;
            target.shadowCastingMode = source.shadowCastingMode;
            target.receiveShadows = source.receiveShadows;
        }

        private static void CopySkinnedMesh(SkinnedMeshRenderer source, SkinnedMeshRenderer target,
            Dictionary<Transform, Transform> transforms)
        {
            CopyRenderer(source, target);
            target.sharedMesh = source.sharedMesh;
            target.localBounds = source.localBounds;
            target.quality = source.quality;
            Transform[] bones = source.bones;
            for (int i = 0; i < bones.Length; i++)
                bones[i] = bones[i] != null && transforms.TryGetValue(bones[i], out Transform bone) ? bone : null;
            target.bones = bones;
            if (source.rootBone != null && transforms.TryGetValue(source.rootBone, out Transform rootBone))
                target.rootBone = rootBone;
            if (source.sharedMesh != null)
                for (int i = 0; i < source.sharedMesh.blendShapeCount; i++)
                    target.SetBlendShapeWeight(i, source.GetBlendShapeWeight(i));
        }

        private static void CopyLODs(LODGroup source, LODGroup target, Dictionary<Renderer, Renderer> renderers)
        {
            LOD[] levels = source.GetLODs();
            for (int i = 0; i < levels.Length; i++)
            {
                var levelRenderers = new List<Renderer>();
                foreach (Renderer renderer in levels[i].renderers)
                    if (renderer != null && renderers.TryGetValue(renderer, out Renderer clone)) levelRenderers.Add(clone);
                levels[i].renderers = levelRenderers.ToArray();
            }
            target.SetLODs(levels);
            target.localReferencePoint = source.localReferencePoint;
            target.size = source.size;
        }

        public void Dispose()
        {
            if (anchorRoot != null) Object.DestroyImmediate(anchorRoot);
            preview.Cleanup();
        }
    }
}
