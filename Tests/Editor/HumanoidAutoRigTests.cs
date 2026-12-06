using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace UnscriptedEngine.Editor.Tests
{
    public sealed class HumanoidAutoRigTests
    {
        [Test]
        public void BuildAndSave_ProducesUsableAvatarAndKeepsSourceMeshUnchanged()
        {
            var source = new GameObject("Source Character");
            var mesh = new Mesh();
            var baked = new Mesh();
            string folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "HumanoidAutoRigTest"));
            Scene scene = EditorSceneManager.NewPreviewScene();
            try
            {
                mesh.vertices = new[]
                {
                    new Vector3(-0.65f, 1.52f, 0.02f), new Vector3(-0.72f, 1.65f, 0f), new Vector3(-0.82f, 1.58f, 0.02f),
                    new Vector3(-0.65f, 1.52f, 0.02f), new Vector3(-0.82f, 1.58f, 0.02f), new Vector3(-0.82f, 1.50f, 0f),
                    new Vector3(0.65f, 1.52f, 0.02f), new Vector3(0.72f, 1.65f, 0f), new Vector3(0.82f, 1.58f, 0.02f),
                    new Vector3(0f, 0f, 0f), new Vector3(0.1f, 1.9f, 0f), new Vector3(-0.1f, 1.9f, 0f)
                };
                mesh.subMeshCount = 2;
                mesh.SetTriangles(new[] { 0, 1, 2, 3, 4, 5 }, 0);
                mesh.SetTriangles(new[] { 6, 7, 8, 9, 10, 11 }, 1);
                var body = new GameObject("Offset Body");
                body.transform.SetParent(source.transform, false);
                body.transform.localPosition = new Vector3(0f, 0f, 0.02f);
                body.AddComponent<MeshFilter>().sharedMesh = mesh;
                body.AddComponent<MeshRenderer>();

                var model = new HumanoidRigModel(source, 0);
                HumanoidSkeleton.Bone[] skeleton = HumanoidSkeleton.Fit(CreateMarkers(), model.Bounds);
                using var rig = new HumanoidRig(source.name, model, skeleton);
                SceneManager.MoveGameObjectToScene(rig.Root, scene);
                Assert.That(rig.Avatar.isValid && rig.Avatar.isHuman, Is.True);
                Vector3 elbow = rig.Animator.GetBoneTransform(HumanBodyBones.LeftLowerArm).position;
                Assert.That(Vector3.Distance(elbow, CreateMarkers()[3]), Is.LessThan(0.0001f));
                Assert.That(mesh.bindposeCount, Is.Zero);
                Assert.That(rig.Mesh.subMeshCount, Is.EqualTo(2));
                Assert.That(rig.Mesh.bindposeCount, Is.EqualTo(skeleton.Length));
                AssertWeights(rig.Mesh);

                GameObject prefab = rig.SavePrefab(folder + "/Rigged Character.prefab");
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                Animator animator = instance.GetComponent<Animator>();
                Assert.That(AssetDatabase.Contains(animator.avatar), Is.True);
                Assert.That(animator.avatar.isValid && animator.avatar.isHuman, Is.True);
                var renderer = instance.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.That(AssetDatabase.Contains(renderer.sharedMesh), Is.True);
                renderer.BakeMesh(baked);
                Vector3[] rest = baked.vertices;
                Assert.That(Vector3.Distance(rest[0], mesh.vertices[0]), Is.LessThan(0.001f));

                using var poseHandler = new HumanPoseHandler(animator.avatar, instance.transform);
                var pose = new HumanPose();
                poseHandler.GetHumanPose(ref pose);
                poseHandler.SetHumanPose(ref pose);
                renderer.BakeMesh(baked);
                Vector3[] neutral = baked.vertices;
                Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                Vector3 neutralRightArm = hips.InverseTransformPoint(renderer.transform.TransformPoint(neutral[6]));
                int muscle = System.Array.IndexOf(HumanTrait.MuscleName, "Left Forearm Stretch");
                Assert.That(muscle, Is.GreaterThanOrEqualTo(0));
                pose.muscles[muscle] = 0.8f;
                poseHandler.SetHumanPose(ref pose);
                renderer.BakeMesh(baked);
                Vector3[] bent = baked.vertices;
                Vector3 bentRightArm = hips.InverseTransformPoint(renderer.transform.TransformPoint(bent[6]));
                Assert.That(Vector3.Distance(bent[0], neutral[0]), Is.GreaterThan(0.03f));
                Assert.That(Vector3.Distance(bentRightArm, neutralRightArm), Is.LessThan(0.0001f));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                AssetDatabase.DeleteAsset(folder);
                Object.DestroyImmediate(baked);
                Object.DestroyImmediate(source);
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Fit_RejectsLeftAndRightShouldersSwapped()
        {
            Vector3[] markers = CreateMarkers();
            (markers[2], markers[7]) = (markers[7], markers[2]);
            Assert.That(() => HumanoidSkeleton.Fit(markers, new Bounds(Vector3.up, Vector3.one * 2f)),
                Throws.ArgumentException);
        }

        [Test]
        public void MoveJoint_UpdatesTheAttachedSegmentAndKeepsOtherJointsInPlace()
        {
            var bounds = new Bounds(Vector3.up, Vector3.one * 2f);
            HumanoidSkeleton.Bone[] original = HumanoidSkeleton.Fit(CreateMarkers(), bounds);
            int wrist = System.Array.FindIndex(original, bone => bone.HumanBone == HumanBodyBones.LeftHand);
            int elbow = original[wrist].Parent;
            Vector3 position = original[wrist].Position + Vector3.forward * 0.03f;
            HumanoidSkeleton.Bone[] adjusted = HumanoidSkeleton.MoveJoint(original, wrist, position, bounds);
            Assert.That(adjusted[wrist].Position, Is.EqualTo(position));
            Assert.That(adjusted[elbow].End, Is.EqualTo(position));
            Assert.That(adjusted[elbow].Position, Is.EqualTo(original[elbow].Position));
            Assert.That(original[wrist].Position, Is.Not.EqualTo(position));
        }

        private static void AssertWeights(Mesh mesh)
        {
            var counts = mesh.GetBonesPerVertex();
            var weights = mesh.GetAllBoneWeights();
            int cursor = 0;
            for (int i = 0; i < counts.Length; i++)
            {
                Assert.That(counts[i], Is.InRange(1, 4));
                float sum = 0f;
                for (int j = 0; j < counts[i]; j++)
                    sum += weights[cursor++].weight;
                Assert.That(sum, Is.EqualTo(1f).Within(0.0001f));
            }
            Assert.That(counts[0], Is.EqualTo(counts[3]));
            int seam = counts[0] + counts[1] + counts[2];
            for (int i = 0; i < counts[0]; i++)
            {
                Assert.That(weights[seam + i].boneIndex, Is.EqualTo(weights[i].boneIndex));
                Assert.That(weights[seam + i].weight, Is.EqualTo(weights[i].weight));
            }
        }

        private static Vector3[] CreateMarkers() => new[]
        {
            new Vector3(0f, 1.73f, 0.06f), new Vector3(0f, 0.94f, 0.02f),
            new Vector3(-0.22f, 1.58f, 0.02f), new Vector3(-0.48f, 1.58f, 0.02f), new Vector3(-0.74f, 1.58f, 0.02f),
            new Vector3(-0.11f, 0.53f, 0.05f), new Vector3(-0.12f, 0.09f, 0.02f),
            new Vector3(0.22f, 1.58f, 0.02f), new Vector3(0.48f, 1.58f, 0.02f), new Vector3(0.74f, 1.58f, 0.02f),
            new Vector3(0.11f, 0.53f, 0.05f), new Vector3(0.12f, 0.09f, 0.02f)
        };
    }
}
