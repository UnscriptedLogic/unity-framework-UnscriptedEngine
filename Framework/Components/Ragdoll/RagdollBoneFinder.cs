using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using UnityEngine;

namespace UnscriptedEngine
{
    /// <summary>
    /// Finds ragdoll bones under a character root. Humanoid Animator avatars are used first.
    /// Remaining parts are matched by common rig names (Mixamo, Unreal, Biped, Rigify, Auto-Rig Pro and similar).
    /// A strict pass expects a parented chain; a loose pass then fills gaps in rigs whose bones are not chained.
    /// </summary>
    public static class RagdollBoneFinder
    {
        private enum BoneSide { Center, Left, Right }

        private readonly struct BoneCandidate
        {
            public readonly Transform Transform;
            public readonly string Name;
            public readonly BoneSide Side;
            public readonly bool IsHelper;
            public readonly bool IsWeighted;

            public BoneCandidate(Transform transform, string name, BoneSide side, bool isHelper, bool isWeighted)
            {
                Transform = transform;
                Name = name;
                Side = side;
                IsHelper = isHelper;
                IsWeighted = isWeighted;
            }
        }

        /// <summary>Lookup rules for one pass. A loose pass ignores parenting requirements.</summary>
        private readonly struct SearchPass
        {
            public readonly List<BoneCandidate> Candidates;
            public readonly RagdollBoneMap Map;
            public readonly bool IsLoose;
            public readonly bool WeightedOnly;

            public SearchPass(List<BoneCandidate> candidates, RagdollBoneMap map, bool isLoose, bool weightedOnly)
            {
                Candidates = candidates;
                Map = map;
                IsLoose = isLoose;
                WeightedOnly = weightedOnly;
            }
        }

        private static readonly string[] HelperTokens =
        {
            "twist", "roll", "end", "nub", "ik", "fk", "pole", "target", "ctrl", "control", "helper", "socket",
            "corrective", "mch", "org", "ref", "pin", "stretch", "snap", "nostr"
        };

        // Rig suffixes that mark a center bone, such as Auto-Rig Pro "spine_01.x" or Advanced Skeleton "Root_M".
        private static readonly string[] CenterTokens = { "x", "m", "mid", "center" };

        private static readonly string[] PelvisNames = { "hips", "pelvis", "hip" };
        private static readonly string[] PelvisFallbackNames = { "root" };
        private static readonly string[] HeadNames = { "head" };
        private static readonly string[] HeadExclusions = { "top", "eye", "jaw" };
        private static readonly string[] SpineNames = { "spine", "chest" };
        private static readonly string[] UpperArmNames = { "upperarm", "uparm", "arm" };
        private static readonly string[] UpperArmExclusions = { "fore", "lower", "lowarm" };
        private static readonly string[] LowerArmNames = { "forearm", "lowerarm", "lowarm", "elbow", "arm" };
        private static readonly string[] LowerArmExclusions = { "upper", "uparm" };
        private static readonly string[] HandNames = { "hand", "wrist" };
        private static readonly string[] UpperLegNames = { "upleg", "upperleg", "thigh", "hip", "leg" };
        private static readonly string[] UpperLegExclusions = { "lower", "lowleg", "calf", "shin" };
        private static readonly string[] LowerLegNames = { "calf", "shin", "knee", "lowerleg", "lowleg", "leg" };
        private static readonly string[] LowerLegExclusions = { "up" };
        private static readonly string[] FootNames = { "foot", "ankle" };
        private static readonly string[] FootExclusions = { "toe" };

        /// <summary>Returns a new map with every part that could be identified under <paramref name="root"/>.</summary>
        public static RagdollBoneMap FindBones(Transform root)
        {
            RagdollBoneMap map = new RagdollBoneMap();
            if (root == null)
                return map;

            AssignHumanoidBones(root, map);

            // Skin-weighted (deform) bones win over control bones, even when their parenting is loose.
            HashSet<Transform> weighted = CollectWeightedBones(root);
            List<BoneCandidate> candidates = CollectCandidates(root, weighted);
            if (weighted.Count > 0)
            {
                AssignNamedBones(new SearchPass(candidates, map, false, true));
                AssignNamedBones(new SearchPass(candidates, map, true, true));
            }
            AssignNamedBones(new SearchPass(candidates, map, false, false));
            AssignNamedBones(new SearchPass(candidates, map, true, false));
            if (weighted.Count > 0)
                PromoteToWeightedAncestors(root, map, weighted);
            return map;
        }

        /// <summary>
        /// In loose rigs a found body bone can sit below a weighted deform bone that nothing else would move, such as
        /// an elbow bone under a stretch bone. Moves the body up to the highest such ancestor, as long as that ancestor
        /// is under no body and contains no body outside the original bone's own subtree.
        /// </summary>
        private static void PromoteToWeightedAncestors(Transform root, RagdollBoneMap map, HashSet<Transform> weighted)
        {
            for (int i = 0; i < RagdollBoneMap.BodyCount; i++)
            {
                RagdollBone bone = (RagdollBone)i;
                Transform body = map[bone];
                if (body == null)
                    continue;

                Transform promoted = body;
                for (Transform ancestor = body.parent; ancestor != null && ancestor != root; ancestor = ancestor.parent)
                {
                    if (!weighted.Contains(ancestor) || IsAssigned(map, ancestor) || IsUnderBody(map, ancestor, root)
                        || ContainsOtherBodies(map, ancestor, body))
                        break;
                    promoted = ancestor;
                }

                map[bone] = promoted;
            }
        }

        private static bool IsUnderBody(RagdollBoneMap map, Transform bone, Transform root)
        {
            for (Transform current = bone.parent; current != null && current != root; current = current.parent)
            {
                if (IsBodyBone(map, current))
                    return true;
            }

            return false;
        }

        private static bool ContainsOtherBodies(RagdollBoneMap map, Transform ancestor, Transform body)
        {
            for (int i = 0; i < RagdollBoneMap.BodyCount; i++)
            {
                Transform other = map[(RagdollBone)i];
                if (other != null && other.IsChildOf(ancestor) && !other.IsChildOf(body))
                    return true;
            }

            return false;
        }

        private static bool IsBodyBone(RagdollBoneMap map, Transform transform)
        {
            for (int i = 0; i < RagdollBoneMap.BodyCount; i++)
            {
                if (map[(RagdollBone)i] == transform)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Bones with a non-zero skin weight in any SkinnedMeshRenderer under the root. Meshes whose weights cannot be
        /// read (unreadable meshes in a player) count all of their bones.
        /// </summary>
        internal static HashSet<Transform> CollectWeightedBones(Transform root)
        {
            HashSet<Transform> weighted = new HashSet<Transform>();
            foreach (SkinnedMeshRenderer skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Transform[] bones = skin.bones;
                Mesh mesh = skin.sharedMesh;
                bool[] used = new bool[bones.Length];
                bool readWeights = false;
                if (mesh != null && (mesh.isReadable || Application.isEditor))
                {
                    NativeArray<BoneWeight1> weights = mesh.GetAllBoneWeights();
                    foreach (BoneWeight1 weight in weights)
                    {
                        if (weight.weight > 0f && weight.boneIndex < used.Length)
                            used[weight.boneIndex] = true;
                    }
                    readWeights = weights.Length > 0;
                }

                for (int i = 0; i < bones.Length; i++)
                {
                    if (bones[i] != null && (used[i] || !readWeights) && bones[i].IsChildOf(root))
                        weighted.Add(bones[i]);
                }
            }

            return weighted;
        }

        private static void AssignHumanoidBones(Transform root, RagdollBoneMap map)
        {
            Animator animator = root.GetComponentInChildren<Animator>(true);
            if (animator == null || animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman)
                return;

            map[RagdollBone.Pelvis] = animator.GetBoneTransform(HumanBodyBones.Hips);
            map[RagdollBone.Torso] = FirstHumanBone(animator, HumanBodyBones.Chest, HumanBodyBones.Spine, HumanBodyBones.UpperChest);
            map[RagdollBone.Head] = animator.GetBoneTransform(HumanBodyBones.Head);
            map[RagdollBone.LeftUpperArm] = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            map[RagdollBone.LeftLowerArm] = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            map[RagdollBone.RightUpperArm] = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            map[RagdollBone.RightLowerArm] = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            map[RagdollBone.LeftUpperLeg] = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            map[RagdollBone.LeftLowerLeg] = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            map[RagdollBone.RightUpperLeg] = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            map[RagdollBone.RightLowerLeg] = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            map[RagdollBone.LeftHand] = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            map[RagdollBone.RightHand] = animator.GetBoneTransform(HumanBodyBones.RightHand);
            map[RagdollBone.LeftFoot] = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            map[RagdollBone.RightFoot] = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        }

        private static Transform FirstHumanBone(Animator animator, params HumanBodyBones[] candidates)
        {
            foreach (HumanBodyBones candidate in candidates)
            {
                Transform bone = animator.GetBoneTransform(candidate);
                if (bone != null)
                    return bone;
            }

            return null;
        }

        private static void AssignNamedBones(SearchPass pass)
        {
            RagdollBoneMap map = pass.Map;

            // Legs first: the pelvis must contain both thighs, which rules out mesh groups and armature roots.
            AssignLeg(pass, BoneSide.Left, RagdollBone.LeftUpperLeg, RagdollBone.LeftLowerLeg, RagdollBone.LeftFoot);
            AssignLeg(pass, BoneSide.Right, RagdollBone.RightUpperLeg, RagdollBone.RightLowerLeg, RagdollBone.RightFoot);
            AssignIfMissing(map, RagdollBone.Pelvis, FindPelvis(pass));

            AssignIfMissing(map, RagdollBone.Head, FindBest(pass, map[RagdollBone.Pelvis], BoneSide.Center, HeadNames, HeadExclusions));
            AssignIfMissing(map, RagdollBone.Torso, FindTorso(pass));

            Transform torso = map[RagdollBone.Torso];
            AssignArm(pass, torso, BoneSide.Left, RagdollBone.LeftUpperArm, RagdollBone.LeftLowerArm, RagdollBone.LeftHand);
            AssignArm(pass, torso, BoneSide.Right, RagdollBone.RightUpperArm, RagdollBone.RightLowerArm, RagdollBone.RightHand);
        }

        private static void AssignArm(SearchPass pass, Transform torso, BoneSide side, RagdollBone upper, RagdollBone lower, RagdollBone hand)
        {
            RagdollBoneMap map = pass.Map;
            AssignIfMissing(map, upper, FindBest(pass, torso, side, UpperArmNames, UpperArmExclusions));
            AssignIfMissing(map, lower, FindBest(pass, map[upper], side, LowerArmNames, LowerArmExclusions));
            AssignIfMissing(map, hand, FindBest(pass, map[lower], side, HandNames, null));
        }

        private static void AssignLeg(SearchPass pass, BoneSide side, RagdollBone upper, RagdollBone lower, RagdollBone foot)
        {
            RagdollBoneMap map = pass.Map;
            AssignIfMissing(map, upper, FindBest(pass, null, side, UpperLegNames, UpperLegExclusions));
            AssignIfMissing(map, lower, FindBest(pass, map[upper], side, LowerLegNames, LowerLegExclusions));
            AssignIfMissing(map, foot, FindBest(pass, map[lower], side, FootNames, FootExclusions));
        }

        private static void AssignIfMissing(RagdollBoneMap map, RagdollBone bone, Transform found)
        {
            if (map[bone] == null && found != null)
                map[bone] = found;
        }

        private static Transform FindPelvis(SearchPass pass)
        {
            Transform pelvis = FindLegAncestor(pass, PelvisNames);
            return pelvis != null ? pelvis : FindLegAncestor(pass, PelvisFallbackNames);
        }

        /// <summary>Strict passes require a bone containing both thighs; loose passes take the best name match.</summary>
        private static Transform FindLegAncestor(SearchPass pass, string[] names)
        {
            Transform leftLeg = pass.Map[RagdollBone.LeftUpperLeg];
            Transform rightLeg = pass.Map[RagdollBone.RightUpperLeg];
            for (int exact = 1; exact >= 0; exact--)
            {
                foreach (string name in names)
                {
                    foreach (BoneCandidate candidate in pass.Candidates)
                    {
                        if (!IsUsable(pass, candidate, null, BoneSide.Center) || !MatchesName(candidate.Name, name, exact == 1))
                            continue;
                        if (pass.IsLoose || (ContainsBone(candidate.Transform, leftLeg) && ContainsBone(candidate.Transform, rightLeg)))
                            return candidate.Transform;
                    }
                }
            }

            return null;
        }

        /// <summary>Prefers a chest bone, otherwise the middle of the spine chain between pelvis and head.</summary>
        private static Transform FindTorso(SearchPass pass)
        {
            Transform pelvis = pass.Map[RagdollBone.Pelvis];
            Transform head = pass.Map[RagdollBone.Head];
            List<Transform> spine = new List<Transform>();
            foreach (BoneCandidate candidate in pass.Candidates)
            {
                if (!IsUsable(pass, candidate, pelvis, BoneSide.Center) || !ContainsAny(candidate.Name, SpineNames))
                    continue;
                if (!pass.IsLoose && head != null && !head.IsChildOf(candidate.Transform))
                    continue;

                if (candidate.Name.Contains("chest") && !candidate.Name.Contains("upper"))
                    return candidate.Transform;
                spine.Add(candidate.Transform);
            }

            if (spine.Count == 0)
                return null;
            if (pass.IsLoose)
                SortByHeight(spine);
            return spine[(spine.Count - 1) / 2];
        }

        /// <summary>
        /// Returns the best name match: exact names before partial ones, earlier keywords first, then shallowest.
        /// Candidates are breadth-first, so the first hit within a keyword is the shallowest one.
        /// </summary>
        private static Transform FindBest(SearchPass pass, Transform under, BoneSide side, string[] names, string[] exclusions)
        {
            for (int exact = 1; exact >= 0; exact--)
            {
                foreach (string name in names)
                {
                    foreach (BoneCandidate candidate in pass.Candidates)
                    {
                        if (!IsUsable(pass, candidate, under, side) || ContainsAny(candidate.Name, exclusions))
                            continue;
                        if (MatchesName(candidate.Name, name, exact == 1))
                            return candidate.Transform;
                    }
                }
            }

            return null;
        }

        private static bool MatchesName(string candidateName, string keyword, bool exact)
        {
            return exact ? candidateName == keyword : candidateName.Contains(keyword);
        }

        private static bool IsUsable(SearchPass pass, BoneCandidate candidate, Transform under, BoneSide side)
        {
            if (candidate.IsHelper || candidate.Side != side || (pass.WeightedOnly && !candidate.IsWeighted))
                return false;
            if (IsAssigned(pass.Map, candidate.Transform))
                return false;
            if (pass.IsLoose || under == null)
                return true;
            return candidate.Transform != under && candidate.Transform.IsChildOf(under);
        }

        private static bool IsAssigned(RagdollBoneMap map, Transform transform)
        {
            for (int i = 0; i < RagdollBoneMap.BoneCount; i++)
            {
                if (map[(RagdollBone)i] == transform)
                    return true;
            }

            return false;
        }

        private static bool ContainsBone(Transform ancestor, Transform bone) => bone == null || bone.IsChildOf(ancestor);

        private static void SortByHeight(List<Transform> bones)
        {
            bones.Sort((a, b) => a.position.y.CompareTo(b.position.y));
        }

        private static bool ContainsAny(string name, string[] keywords)
        {
            if (keywords == null)
                return false;

            foreach (string keyword in keywords)
            {
                if (name.Contains(keyword))
                    return true;
            }

            return false;
        }

        private static List<BoneCandidate> CollectCandidates(Transform root, HashSet<Transform> weighted)
        {
            List<BoneCandidate> candidates = new List<BoneCandidate>();
            List<string> tokens = new List<string>();
            Queue<Transform> pending = new Queue<Transform>();
            pending.Enqueue(root);

            while (pending.Count > 0)
            {
                Transform current = pending.Dequeue();
                for (int i = 0; i < current.childCount; i++)
                    pending.Enqueue(current.GetChild(i));

                // Mesh objects named "Head" or "Body" are not skeleton bones.
                if (current.GetComponent<Renderer>() != null)
                    continue;

                candidates.Add(DescribeCandidate(current, tokens, weighted.Contains(current)));
            }

            return candidates;
        }

        private static BoneCandidate DescribeCandidate(Transform transform, List<string> tokens, bool isWeighted)
        {
            SplitNameTokens(transform.name, tokens);

            BoneSide side = BoneSide.Center;
            bool isHelper = false;
            StringBuilder partName = new StringBuilder();
            foreach (string token in tokens)
            {
                if (token == "l" || token == "left" || token == "lft")
                    side = BoneSide.Left;
                else if (token == "r" || token == "right" || token == "rt")
                    side = BoneSide.Right;
                else if (System.Array.IndexOf(CenterTokens, token) < 0)
                    partName.Append(token);

                if (System.Array.IndexOf(HelperTokens, token) >= 0)
                    isHelper = true;
            }

            return new BoneCandidate(transform, partName.ToString(), side, isHelper, isWeighted);
        }

        /// <summary>Splits "mixamorig:LeftUpLeg", "upperarm_l" or "Bip01 L Thigh" into lowercase words.</summary>
        private static void SplitNameTokens(string name, List<string> tokens)
        {
            tokens.Clear();
            int prefixEnd = name.LastIndexOf(':');
            if (prefixEnd >= 0)
                name = name.Substring(prefixEnd + 1);

            StringBuilder token = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char current = name[i];
                if (!char.IsLetterOrDigit(current))
                {
                    FlushToken(token, tokens);
                    continue;
                }

                if (i > 0 && token.Length > 0 && StartsCamelCaseWord(name, i))
                    FlushToken(token, tokens);
                token.Append(char.ToLowerInvariant(current));
            }

            FlushToken(token, tokens);
        }

        private static bool StartsCamelCaseWord(string name, int index)
        {
            char previous = name[index - 1];
            char current = name[index];
            if (!char.IsUpper(current))
                return false;
            if (char.IsLower(previous) || char.IsDigit(previous))
                return true;

            // "LArm" splits into "L" + "Arm".
            return char.IsUpper(previous) && index + 1 < name.Length && char.IsLower(name[index + 1]);
        }

        private static void FlushToken(StringBuilder token, List<string> tokens)
        {
            if (token.Length == 0)
                return;

            tokens.Add(token.ToString());
            token.Clear();
        }
    }
}
