using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace UnscriptedEngine.Editor
{
    internal static class HumanoidSkinWeights
    {
        private const int MaxInfluences = 4;

        internal static float[] ReadInfluence(Mesh mesh, int boneIndex)
        {
            NativeArray<byte> counts = mesh.GetBonesPerVertex();
            NativeArray<BoneWeight1> weights = mesh.GetAllBoneWeights();
            var influence = new float[counts.Length];
            int cursor = 0;
            for (int vertex = 0; vertex < counts.Length; vertex++)
            {
                for (int i = 0; i < counts[vertex]; i++)
                {
                    BoneWeight1 weight = weights[cursor++];
                    if (weight.boneIndex == boneIndex)
                        influence[vertex] = weight.weight;
                }
            }
            return influence;
        }

        internal static void Bind(Mesh mesh, Vector3[] vertices, int[] triangles, Bounds bounds, HumanoidSkeleton.Bone[] bones)
        {
            float weldDistance = bounds.size.magnitude * 0.00001f;
            float blendDistance = bounds.size.y * 0.05f;
            var vertexGroups = new int[vertices.Length];
            var groups = new Dictionary<Vector3Int, int>();
            var positions = new List<Vector3>();
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3Int key = Vector3Int.RoundToInt((vertices[i] - bounds.min) / weldDistance);
                if (!groups.TryGetValue(key, out int group))
                {
                    group = positions.Count;
                    groups.Add(key, group);
                    positions.Add(vertices[i]);
                }
                vertexGroups[i] = group;
            }

            int boneCount = bones.Length;
            var closestBones = new int[positions.Count];
            var weights = new float[positions.Count * boneCount];
            var distances = new float[boneCount];
            for (int group = 0; group < positions.Count; group++)
            {
                int closest = 0;
                for (int bone = 0; bone < boneCount; bone++)
                {
                    distances[bone] = DistanceToSegment(positions[group], bones[bone]);
                    if (distances[bone] < distances[closest])
                        closest = bone;
                }
                closestBones[group] = closest;
                float total = 0f;
                int start = group * boneCount;
                for (int bone = 0; bone < boneCount; bone++)
                {
                    if (!SharesJoint(bones, closest, bone))
                        continue;
                    float weight = 1f - Mathf.Clamp01((distances[bone] - distances[closest]) / blendDistance);
                    weights[start + bone] = weight * weight;
                    total += weights[start + bone];
                }
                for (int bone = 0; bone < boneCount; bone++)
                    weights[start + bone] /= total;
            }

            SmoothAlongSurface(weights, closestBones, vertexGroups, triangles, bones);
            WriteWeights(mesh, weights, vertexGroups, boneCount);
        }

        private static float DistanceToSegment(Vector3 point, HumanoidSkeleton.Bone bone)
        {
            Vector3 segment = bone.End - bone.Position;
            float fraction = Mathf.Clamp01(Vector3.Dot(point - bone.Position, segment) / segment.sqrMagnitude);
            return Vector3.Distance(point, bone.Position + segment * fraction);
        }

        private static bool SharesJoint(HumanoidSkeleton.Bone[] bones, int first, int second) =>
            first == second || bones[first].Parent == second || bones[second].Parent == first;

        private static void SmoothAlongSurface(float[] weights, int[] closestBones, int[] groups, int[] triangles,
            HumanoidSkeleton.Bone[] bones)
        {
            var edges = new HashSet<(int, int)>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = groups[triangles[i]];
                int b = groups[triangles[i + 1]];
                int c = groups[triangles[i + 2]];
                AddEdge(edges, a, b);
                AddEdge(edges, b, c);
                AddEdge(edges, c, a);
            }

            int boneCount = bones.Length;
            var neighbors = new float[weights.Length];
            var neighborCounts = new int[closestBones.Length];
            foreach ((int a, int b) in edges)
            {
                if (!SharesJoint(bones, closestBones[a], closestBones[b]))
                    continue;
                neighborCounts[a]++;
                neighborCounts[b]++;
                for (int bone = 0; bone < boneCount; bone++)
                {
                    neighbors[a * boneCount + bone] += weights[b * boneCount + bone];
                    neighbors[b * boneCount + bone] += weights[a * boneCount + bone];
                }
            }

            for (int group = 0; group < closestBones.Length; group++)
            {
                if (neighborCounts[group] == 0)
                    continue;
                int start = group * boneCount;
                for (int bone = 0; bone < boneCount; bone++)
                {
                    if (SharesJoint(bones, closestBones[group], bone))
                        weights[start + bone] = Mathf.Lerp(weights[start + bone], neighbors[start + bone] / neighborCounts[group], 0.35f);
                }
            }
        }

        private static void AddEdge(HashSet<(int, int)> edges, int a, int b)
        {
            if (a != b)
                edges.Add(a < b ? (a, b) : (b, a));
        }

        private static void WriteWeights(Mesh mesh, float[] weights, int[] groups, int boneCount)
        {
            using var counts = new NativeArray<byte>(groups.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            using var skin = new NativeArray<BoneWeight1>(groups.Length * MaxInfluences, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            int written = PackWeights(weights, groups, boneCount, counts, skin);
            mesh.SetBoneWeights(counts, skin.GetSubArray(0, written));
        }

        private static int PackWeights(float[] weights, int[] groups, int boneCount, NativeArray<byte> counts, NativeArray<BoneWeight1> skin)
        {
            var strongest = new BoneWeight1[MaxInfluences];
            int cursor = 0;
            for (int vertex = 0; vertex < groups.Length; vertex++)
            {
                int start = groups[vertex] * boneCount;
                int count = 0;
                for (int bone = 0; bone < boneCount; bone++)
                {
                    float weight = weights[start + bone];
                    if (weight <= 0f)
                        continue;
                    int slot = Mathf.Min(count, MaxInfluences - 1);
                    if (count == MaxInfluences && weight <= strongest[slot].weight)
                        continue;
                    while (slot > 0 && weight > strongest[slot - 1].weight)
                    {
                        strongest[slot] = strongest[slot - 1];
                        slot--;
                    }
                    strongest[slot] = new BoneWeight1 { boneIndex = bone, weight = weight };
                    count = Mathf.Min(count + 1, MaxInfluences);
                }

                float total = 0f;
                for (int i = 0; i < count; i++)
                    total += strongest[i].weight;
                counts[vertex] = (byte)count;
                for (int i = 0; i < count; i++)
                    skin[cursor++] = new BoneWeight1 { boneIndex = strongest[i].boneIndex, weight = strongest[i].weight / total };
            }
            return cursor;
        }
    }
}
