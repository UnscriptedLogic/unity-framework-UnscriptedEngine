using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnscriptedEngine
{
    /// <summary>
    /// Body parts recognized by the ragdoll auto-rig. Parts before <see cref="LeftHand"/> receive a
    /// Rigidbody, collider and joint. Hands and feet only size the lower limbs.
    /// </summary>
    public enum RagdollBone
    {
        Pelvis,
        Torso,
        Head,
        LeftUpperArm,
        LeftLowerArm,
        RightUpperArm,
        RightLowerArm,
        LeftUpperLeg,
        LeftLowerLeg,
        RightUpperLeg,
        RightLowerLeg,
        LeftHand,
        RightHand,
        LeftFoot,
        RightFoot
    }

    /// <summary>Assignment of skeleton transforms to ragdoll body parts.</summary>
    [Serializable]
    public sealed class RagdollBoneMap
    {
        public const int BodyCount = 11;
        public const int BoneCount = 15;

        [SerializeField]
        [Tooltip("Skeleton transforms indexed by RagdollBone.")]
        private Transform[] bones = new Transform[BoneCount];

        public Transform this[RagdollBone bone]
        {
            get
            {
                EnsureCapacity();
                return bones[(int)bone];
            }
            set
            {
                EnsureCapacity();
                bones[(int)bone] = value;
            }
        }

        public static bool IsBody(RagdollBone bone) => (int)bone < BodyCount;

        /// <summary>The body this part's joint connects to. Returns false for the pelvis and helper bones.</summary>
        public static bool TryGetParentBody(RagdollBone bone, out RagdollBone parent)
        {
            switch (bone)
            {
                case RagdollBone.Torso:
                case RagdollBone.LeftUpperLeg:
                case RagdollBone.RightUpperLeg:
                    parent = RagdollBone.Pelvis;
                    return true;
                case RagdollBone.Head:
                case RagdollBone.LeftUpperArm:
                case RagdollBone.RightUpperArm:
                    parent = RagdollBone.Torso;
                    return true;
                case RagdollBone.LeftLowerArm:
                    parent = RagdollBone.LeftUpperArm;
                    return true;
                case RagdollBone.RightLowerArm:
                    parent = RagdollBone.RightUpperArm;
                    return true;
                case RagdollBone.LeftLowerLeg:
                    parent = RagdollBone.LeftUpperLeg;
                    return true;
                case RagdollBone.RightLowerLeg:
                    parent = RagdollBone.RightUpperLeg;
                    return true;
                default:
                    parent = RagdollBone.Pelvis;
                    return false;
            }
        }

        /// <summary>The bone a limb segment points toward. Returns false for non-limb parts.</summary>
        public static bool TryGetLimbEnd(RagdollBone bone, out RagdollBone end)
        {
            switch (bone)
            {
                case RagdollBone.LeftUpperArm: end = RagdollBone.LeftLowerArm; return true;
                case RagdollBone.RightUpperArm: end = RagdollBone.RightLowerArm; return true;
                case RagdollBone.LeftLowerArm: end = RagdollBone.LeftHand; return true;
                case RagdollBone.RightLowerArm: end = RagdollBone.RightHand; return true;
                case RagdollBone.LeftUpperLeg: end = RagdollBone.LeftLowerLeg; return true;
                case RagdollBone.RightUpperLeg: end = RagdollBone.RightLowerLeg; return true;
                case RagdollBone.LeftLowerLeg: end = RagdollBone.LeftFoot; return true;
                case RagdollBone.RightLowerLeg: end = RagdollBone.RightFoot; return true;
                default: end = bone; return false;
            }
        }

        /// <summary>Appends body parts without an assigned transform. Does not clear the list.</summary>
        public void CollectMissingBodies(List<RagdollBone> missing)
        {
            for (int i = 0; i < BodyCount; i++)
            {
                RagdollBone bone = (RagdollBone)i;
                if (this[bone] == null)
                    missing.Add(bone);
            }
        }

        public void Clear()
        {
            EnsureCapacity();
            Array.Clear(bones, 0, bones.Length);
        }

        private void EnsureCapacity()
        {
            if (bones == null)
                bones = new Transform[BoneCount];
            else if (bones.Length != BoneCount)
                Array.Resize(ref bones, BoneCount);
        }
    }
}
