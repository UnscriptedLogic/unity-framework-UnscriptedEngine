using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace UnscriptedEngine.Editor
{
    internal sealed class HumanoidRigModel
    {
        internal readonly Mesh Mesh;
        internal readonly Material[] Materials;
        internal readonly Matrix4x4 MeshToCharacter;
        internal readonly Vector3[] Vertices;
        internal readonly int[] Triangles;
        internal readonly Bounds Bounds;

        internal HumanoidRigModel(GameObject source, int yaw)
        {
            if (source.GetComponentInChildren<SkinnedMeshRenderer>(true) != null)
                throw new ArgumentException("Choose an unrigged model with one Mesh Renderer.");
            MeshFilter[] filters = source.GetComponentsInChildren<MeshFilter>(true);
            if (filters.Length != 1 || !filters[0].TryGetComponent(out MeshRenderer renderer) || filters[0].sharedMesh == null)
                throw new ArgumentException("Choose a model with one Mesh Filter and Mesh Renderer.");

            Mesh = filters[0].sharedMesh;
            Materials = renderer.sharedMaterials;
            MeshToCharacter = Matrix4x4.Rotate(Quaternion.Euler(0f, yaw, 0f)) * Matrix4x4.Scale(source.transform.localScale) *
                source.transform.worldToLocalMatrix * filters[0].transform.localToWorldMatrix;
            if (!MeshToCharacter.ValidTRS() || MeshToCharacter.determinant <= 0f)
                throw new ArgumentException("The mesh transform must have positive scale and no shear. Apply transforms in the modeling tool.");

            Vertices = Mesh.vertices;
            if (Vertices.Length == 0)
                throw new ArgumentException("The source mesh has no vertices.");
            Vertices[0] = MeshToCharacter.MultiplyPoint3x4(Vertices[0]);
            Bounds = new Bounds(Vertices[0], Vector3.zero);
            for (int i = 1; i < Vertices.Length; i++)
            {
                Vertices[i] = MeshToCharacter.MultiplyPoint3x4(Vertices[i]);
                Bounds.Encapsulate(Vertices[i]);
            }

            var indices = new List<int>();
            var submesh = new List<int>();
            for (int i = 0; i < Mesh.subMeshCount; i++)
            {
                if (Mesh.GetTopology(i) != MeshTopology.Triangles)
                    throw new ArgumentException("All submeshes must use triangle topology.");
                Mesh.GetTriangles(submesh, i);
                indices.AddRange(submesh);
            }
            if (indices.Count == 0 || Bounds.size.y <= 0.00001f)
                throw new ArgumentException("The model needs an upright body mesh with triangles.");
            Triangles = indices.ToArray();
        }

        internal bool TryPick(Ray ray, out Vector3 point)
        {
            float nearest = float.PositiveInfinity;
            float farthest = 0f;
            for (int i = 0; i < Triangles.Length; i += 3)
            {
                Vector3 a = Vertices[Triangles[i]];
                Vector3 edge1 = Vertices[Triangles[i + 1]] - a;
                Vector3 edge2 = Vertices[Triangles[i + 2]] - a;
                Vector3 cross = Vector3.Cross(ray.direction, edge2);
                float determinant = Vector3.Dot(edge1, cross);
                if (Mathf.Abs(determinant) <= Bounds.size.sqrMagnitude * 1e-9f)
                    continue;
                Vector3 offset = ray.origin - a;
                float u = Vector3.Dot(offset, cross) / determinant;
                if (u < 0f || u > 1f)
                    continue;
                Vector3 q = Vector3.Cross(offset, edge1);
                float v = Vector3.Dot(ray.direction, q) / determinant;
                if (v < 0f || u + v > 1f)
                    continue;
                float distance = Vector3.Dot(edge2, q) / determinant;
                if (distance < 0f)
                    continue;
                nearest = Mathf.Min(nearest, distance);
                farthest = Mathf.Max(farthest, distance);
            }

            // Place the first guess inside the body. The orthogonal view can correct its depth.
            point = float.IsPositiveInfinity(nearest) ? default : ray.GetPoint((nearest + farthest) * 0.5f);
            return !float.IsPositiveInfinity(nearest);
        }
    }

    internal sealed class HumanoidRig : IDisposable
    {
        internal readonly GameObject Root;
        internal Avatar Avatar { get; private set; }
        internal Mesh Mesh { get; private set; }
        internal Animator Animator { get; private set; }
        internal Transform[] Bones { get; private set; }
        private SkinnedMeshRenderer renderer;

        internal HumanoidRig(string characterName, HumanoidRigModel model, HumanoidSkeleton.Bone[] skeleton)
        {
            Root = EditorUtility.CreateGameObjectWithHideFlags(characterName, HideFlags.HideAndDontSave);
            try
            {
                Bones = HumanoidSkeleton.CreateBones(Root.transform, skeleton, out Avatar avatar);
                Avatar = avatar;
                if (Avatar == null || !Avatar.isValid || !Avatar.isHuman)
                    throw new InvalidOperationException("Unity could not map this Humanoid Avatar. Check the landmark placement and neutral pose.");
                Avatar.name = characterName + " Avatar";
                Animator = Root.AddComponent<Animator>();
                Animator.avatar = Avatar;

                Transform body = new GameObject("Body").transform;
                body.SetParent(Root.transform, false);
                body.SetLocalPositionAndRotation(model.MeshToCharacter.GetPosition(), model.MeshToCharacter.rotation);
                body.localScale = model.MeshToCharacter.lossyScale;
                renderer = body.gameObject.AddComponent<SkinnedMeshRenderer>();
                renderer.bones = Bones;
                renderer.rootBone = Bones[0];
                renderer.sharedMaterials = model.Materials;
                renderer.quality = SkinQuality.Bone4;
                Mesh = Object.Instantiate(model.Mesh);
                Mesh.name = characterName + " Skinned Mesh";
                var bindPoses = new Matrix4x4[Bones.Length];
                for (int i = 0; i < Bones.Length; i++)
                    bindPoses[i] = Bones[i].worldToLocalMatrix * body.localToWorldMatrix;
                Mesh.bindposes = bindPoses;
                HumanoidSkinWeights.Bind(Mesh, model.Vertices, model.Triangles, model.Bounds, skeleton);
                renderer.sharedMesh = Mesh;

                // Bounds follow the root bone. Add room for raised limbs and crouching.
                Bounds skinBounds = model.Bounds;
                skinBounds.center = Bones[0].InverseTransformPoint(skinBounds.center);
                skinBounds.Expand(model.Bounds.size.y * 0.55f);
                renderer.localBounds = skinBounds;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal GameObject SavePrefab(string path)
        {
            foreach (Material material in renderer.sharedMaterials)
                if (material != null && !EditorUtility.IsPersistent(material))
                    throw new InvalidOperationException("Save the source renderer's materials as project assets before saving the prefab.");

            path = AssetDatabase.GenerateUniqueAssetPath(path);
            string assetPath = AssetDatabase.GenerateUniqueAssetPath(Path.ChangeExtension(path, ".asset"));
            Mesh savedMesh = Object.Instantiate(Mesh);
            Avatar savedAvatar = Object.Instantiate(Avatar);
            savedMesh.name = Mesh.name;
            savedAvatar.name = Avatar.name;
            HideFlags previousFlags = Root.hideFlags;
            try
            {
                AssetDatabase.CreateAsset(savedMesh, assetPath);
                AssetDatabase.AddObjectToAsset(savedAvatar, savedMesh);
                AssetDatabase.SaveAssetIfDirty(savedMesh);
                renderer.sharedMesh = savedMesh;
                Animator.avatar = savedAvatar;
                Root.hideFlags = HideFlags.None;
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(Root, path, out bool success);
                if (!success || prefab == null)
                    throw new InvalidOperationException("Unity could not save the rigged prefab.");
                return prefab;
            }
            catch
            {
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.DeleteAsset(assetPath);
                if (savedMesh != null && !EditorUtility.IsPersistent(savedMesh))
                    Object.DestroyImmediate(savedMesh);
                if (savedAvatar != null && !EditorUtility.IsPersistent(savedAvatar))
                    Object.DestroyImmediate(savedAvatar);
                throw;
            }
            finally
            {
                Root.hideFlags = previousFlags;
                renderer.sharedMesh = Mesh;
                Animator.avatar = Avatar;
            }
        }

        public void Dispose()
        {
            Object.DestroyImmediate(Root);
            Object.DestroyImmediate(Mesh);
            Object.DestroyImmediate(Avatar);
        }
    }
}
