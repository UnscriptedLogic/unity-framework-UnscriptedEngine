using System;
using UnityEngine;

namespace UnscriptedEngine.Editor
{
    internal static class HumanoidSkeleton
    {
        internal static readonly string[] MarkerNames =
        {
            "Chin", "Groin", "Left Shoulder", "Left Elbow", "Left Hand (Wrist)", "Left Knee", "Left Foot (Ankle)",
            "Right Shoulder", "Right Elbow", "Right Hand (Wrist)", "Right Knee", "Right Foot (Ankle)"
        };

        internal const int FirstLeftMarker = 2;
        internal const int FirstRightMarker = 7;
        internal const int PairedMarkerCount = FirstRightMarker - FirstLeftMarker;

        internal readonly struct Bone
        {
            internal readonly HumanBodyBones HumanBone;
            internal readonly int Parent;
            internal readonly Vector3 Position;
            internal readonly Vector3 End;

            internal Bone(HumanBodyBones humanBone, int parent, Vector3 position, Vector3 end)
            {
                HumanBone = humanBone;
                Parent = parent;
                Position = position;
                End = end;
            }
        }

        internal static Bone[] Fit(Vector3[] markers, Bounds bounds)
        {
            if (markers.Length != MarkerNames.Length)
                throw new ArgumentException("Place every landmark before generating a rig.");
            foreach (Vector3 marker in markers)
                if (!IsFinite(marker))
                    throw new ArgumentException("Landmark coordinates must be finite.");

            Vector3 chin = markers[0];
            Vector3 groin = markers[1];
            Vector3 leftShoulder = markers[FirstLeftMarker];
            Vector3 rightShoulder = markers[FirstRightMarker];
            float tolerance = bounds.size.y * 0.002f;
            if (chin.y <= (leftShoulder.y + rightShoulder.y) * 0.5f ||
                Mathf.Min(leftShoulder.y, rightShoulder.y) <= groin.y + tolerance ||
                leftShoulder.x >= groin.x - tolerance || rightShoulder.x <= groin.x + tolerance)
                throw new ArgumentException("Check the chin, groin and shoulders. Face the model toward +Z and use the character's left and right.");

            Vector3 shoulders = (leftShoulder + rightShoulder) * 0.5f;
            Vector3 hips = Vector3.Lerp(groin, shoulders, 0.16f);
            Vector3 spine = Vector3.Lerp(hips, shoulders, 0.36f);
            Vector3 chest = Vector3.Lerp(hips, shoulders, 0.77f);
            Vector3 neck = Vector3.Lerp(shoulders, chin, 0.25f);
            Vector3 head = Vector3.Lerp(shoulders, chin, 0.82f);
            Vector3 headEnd = new Vector3(head.x, Mathf.Max(bounds.max.y, chin.y + tolerance), head.z);

            var bones = new Bone[19];
            bones[0] = new Bone(HumanBodyBones.Hips, -1, hips, spine);
            bones[1] = new Bone(HumanBodyBones.Spine, 0, spine, chest);
            bones[2] = new Bone(HumanBodyBones.Chest, 1, chest, neck);
            bones[3] = new Bone(HumanBodyBones.Neck, 2, neck, head);
            bones[4] = new Bone(HumanBodyBones.Head, 3, head, headEnd);
            FitSide(bones, 5, markers, FirstLeftMarker, true, hips, shoulders, chest, tolerance);
            FitSide(bones, 12, markers, FirstRightMarker, false, hips, shoulders, chest, tolerance);
            return bones;
        }

        internal static Bone[] MoveJoint(Bone[] bones, int joint, Vector3 position, Bounds bounds)
        {
            if (!IsFinite(position))
                throw new ArgumentException("Joint coordinates must be finite.");

            var moved = (Bone[])bones.Clone();
            Bone edited = bones[joint];
            Vector3 end = edited.End + (position - edited.Position);
            for (int i = joint + 1; i < bones.Length; i++)
            {
                if (bones[i].Parent == joint && bones[i].Position.Equals(edited.End))
                {
                    end = edited.End;
                    break;
                }
            }
            moved[joint] = new Bone(edited.HumanBone, edited.Parent, position, end);

            if (edited.Parent >= 0)
            {
                Bone parent = bones[edited.Parent];
                if (parent.End.Equals(edited.Position))
                    moved[edited.Parent] = new Bone(parent.HumanBone, parent.Parent, parent.Position, position);
            }

            float tolerance = bounds.size.y * 0.002f;
            for (int i = 0; i < moved.Length; i++)
            {
                Bone bone = moved[i];
                if (Vector3.Distance(bone.Position, bone.End) <= tolerance ||
                    (bone.Parent >= 0 && Vector3.Distance(bone.Position, moved[bone.Parent].Position) <= tolerance))
                    throw new ArgumentException("Move the joint away from its neighboring joints.");
            }
            return moved;
        }

        private static bool IsFinite(Vector3 point) =>
            float.IsFinite(point.x) && float.IsFinite(point.y) && float.IsFinite(point.z);

        private static void FitSide(Bone[] bones, int start, Vector3[] markers, int firstMarker, bool left,
            Vector3 hips, Vector3 shoulders, Vector3 chest, float tolerance)
        {
            Vector3 shoulder = markers[firstMarker];
            Vector3 elbow = markers[firstMarker + 1];
            Vector3 wrist = markers[firstMarker + 2];
            Vector3 knee = markers[firstMarker + 3];
            Vector3 ankle = markers[firstMarker + 4];
            float side = left ? -1f : 1f;
            float shoulderWidth = Mathf.Abs(shoulder.x - shoulders.x);
            if (side * (elbow.x - shoulder.x) <= tolerance || side * (wrist.x - elbow.x) <= tolerance ||
                hips.y - knee.y <= tolerance || knee.y - ankle.y <= tolerance || side * (knee.x - hips.x) <= 0f)
                throw new ArgumentException($"Check the {(left ? "left" : "right")} landmarks. Arms should extend outward and knees should sit above ankles.");

            Vector3 clavicle = Vector3.Lerp(chest, shoulder, 0.3f);
            Vector3 hip = hips;
            hip.x += side * Mathf.Clamp(Mathf.Abs(knee.x - hips.x) * 0.75f, shoulderWidth * 0.22f, shoulderWidth * 0.64f);
            Vector3 handEnd = wrist + (wrist - elbow) * 0.48f;
            float lowerLeg = Vector3.Distance(knee, ankle);
            Vector3 footEnd = ankle + new Vector3(0f, -lowerLeg * 0.12f, lowerLeg * 0.45f);

            bones[start] = new Bone(left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder, 2, clavicle, shoulder);
            bones[start + 1] = new Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm, start, shoulder, elbow);
            bones[start + 2] = new Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, start + 1, elbow, wrist);
            bones[start + 3] = new Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand, start + 2, wrist, handEnd);
            bones[start + 4] = new Bone(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg, 0, hip, knee);
            bones[start + 5] = new Bone(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg, start + 4, knee, ankle);
            bones[start + 6] = new Bone(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot, start + 5, ankle, footEnd);
        }

        internal static Transform[] CreateBones(Transform root, Bone[] bones, out Avatar avatar)
        {
            var transforms = new Transform[bones.Length];
            var human = new HumanBone[bones.Length];
            var skeleton = new SkeletonBone[bones.Length + 1];
            skeleton[0] = ReadSkeletonBone(root);
            for (int i = 0; i < bones.Length; i++)
            {
                Bone bone = bones[i];
                string name = bone.HumanBone.ToString();
                Transform joint = new GameObject(name).transform;
                joint.SetParent(bone.Parent < 0 ? root : transforms[bone.Parent], false);
                joint.position = root.TransformPoint(bone.Position);
                transforms[i] = joint;
                skeleton[i + 1] = ReadSkeletonBone(joint);
                human[i] = new HumanBone
                {
                    boneName = name,
                    humanName = HumanTrait.BoneName[(int)bone.HumanBone],
                    limit = new HumanLimit { useDefaultValues = true }
                };
            }

            avatar = AvatarBuilder.BuildHumanAvatar(root.gameObject, new HumanDescription
            {
                human = human,
                skeleton = skeleton,
                upperArmTwist = 0.5f,
                lowerArmTwist = 0.5f,
                upperLegTwist = 0.5f,
                lowerLegTwist = 0.5f,
                armStretch = 0.05f,
                legStretch = 0.05f
            });
            return transforms;
        }

        private static SkeletonBone ReadSkeletonBone(Transform joint) => new SkeletonBone
        {
            name = joint.name,
            position = joint.localPosition,
            rotation = joint.localRotation,
            scale = joint.localScale
        };
    }
}
