using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnscriptedEngine
{
    /// <summary>
    /// Creates and removes ragdoll components. The default context edits directly; the Editor supplies an
    /// Undo-aware context so the same build logic serves both runtime and authoring.
    /// </summary>
    public interface IRagdollBuildContext
    {
        T AddComponent<T>(GameObject target) where T : Component;
        void RemoveComponent(Component component);

        /// <summary>Called before an existing object is modified.</summary>
        void RecordChange(Object target);
    }

    /// <summary>
    /// Generates Rigidbodies, colliders and CharacterJoints for a mapped humanoid skeleton.
    /// Collider sizes come from bone positions; joint axes come from the character's own up/right/forward.
    /// </summary>
    public static class RagdollBuilder
    {
        private sealed class DirectBuildContext : IRagdollBuildContext
        {
            public T AddComponent<T>(GameObject target) where T : Component => target.AddComponent<T>();
            public void RemoveComponent(Component component) => Object.DestroyImmediate(component);
            public void RecordChange(Object target) { }
        }

        /// <summary>Joint axes and limits in character space. Negative twist bends toward the character's front.</summary>
        private readonly struct JointProfile
        {
            public readonly float LowTwist;
            public readonly float HighTwist;
            public readonly float Swing1;
            public readonly float Swing2;

            public JointProfile(float lowTwist, float highTwist, float swing1, float swing2)
            {
                LowTwist = lowTwist;
                HighTwist = highTwist;
                Swing1 = swing1;
                Swing2 = swing2;
            }
        }

        private readonly struct CharacterFrame
        {
            public readonly Vector3 Up;
            public readonly Vector3 Right;
            public readonly Vector3 Forward;

            public CharacterFrame(Vector3 up, Vector3 right, Vector3 forward)
            {
                Up = up;
                Right = right;
                Forward = forward;
            }
        }

        private static readonly DirectBuildContext Direct = new DirectBuildContext();

        // Segment mass fractions loosely based on human body proportions. Normalized when applied.
        private static readonly float[] MassFractions = { 0.2f, 0.3f, 0.08f, 0.028f, 0.022f, 0.028f, 0.022f, 0.1f, 0.061f, 0.1f, 0.061f };

        private const float UpperArmRadius = 0.2f;
        private const float LowerArmRadius = 0.15f;
        private const float UpperLegRadius = 0.16f;
        private const float LowerLegRadius = 0.12f;
        private const float MissingHandExtension = 0.9f;
        private const float MissingFootExtension = 1f;
        private const float LowerArmReach = 1.15f;
        private const float PelvisWidthPadding = 1.5f;
        private const float PelvisDepthRatio = 0.7f;
        private const float TorsoDepthRatio = 0.55f;
        private const float HeadRadiusFromShoulders = 0.28f;
        private const float CoincidentBoneDistance = 0.005f;
        private const float RetargetDistanceRatio = 0.5f;

        /// <summary>
        /// Checks that every body part is assigned, unique and under the root. Unless <paramref name="allowDetached"/>
        /// is set, each part must also be a child of its parent part.
        /// </summary>
        public static bool Validate(Transform root, RagdollBoneMap map, out string error, bool allowDetached = false)
        {
            if (root == null || map == null)
            {
                error = "Assign a character root.";
                return false;
            }

            List<RagdollBone> missing = new List<RagdollBone>();
            map.CollectMissingBodies(missing);
            if (missing.Count > 0)
            {
                error = $"Missing bones: {string.Join(", ", missing)}.";
                return false;
            }

            HashSet<Transform> used = new HashSet<Transform>();
            for (int i = 0; i < RagdollBoneMap.BodyCount; i++)
            {
                RagdollBone bone = (RagdollBone)i;
                Transform transform = map[bone];
                if (!transform.IsChildOf(root))
                {
                    error = $"{bone} ({transform.name}) is not under {root.name}.";
                    return false;
                }
                if (!used.Add(transform))
                {
                    error = $"{transform.name} is assigned to more than one body part.";
                    return false;
                }
                if (!allowDetached && RagdollBoneMap.TryGetParentBody(bone, out RagdollBone parent) && !transform.IsChildOf(map[parent]))
                {
                    error = $"{bone} ({transform.name}) must be a child of {parent} ({map[parent].name}).";
                    return false;
                }
            }

            error = null;
            return true;
        }

        /// <summary>Appends assigned body parts that are not children of their parent part. Does not clear the list.</summary>
        public static void CollectDetachedBodies(RagdollBoneMap map, List<RagdollBone> detached)
        {
            for (int i = 0; i < RagdollBoneMap.BodyCount; i++)
            {
                RagdollBone bone = (RagdollBone)i;
                if (!RagdollBoneMap.TryGetParentBody(bone, out RagdollBone parent))
                    continue;
                if (map[bone] != null && map[parent] != null && !map[bone].IsChildOf(map[parent]))
                    detached.Add(bone);
            }
        }

        /// <summary>
        /// Replaces any existing ragdoll on the mapped bones with a freshly sized one.
        /// Returns the RagdollComponent when one is requested in the settings, otherwise null.
        /// </summary>
        public static bool TryBuild(Transform root, RagdollBoneMap map, RagdollBuildSettings settings,
            out RagdollComponent ragdoll, out string error, IRagdollBuildContext context = null)
        {
            ragdoll = null;
            settings ??= new RagdollBuildSettings();
            if (!Validate(root, map, out error, settings.ResolveDetachedBones))
                return false;

            context ??= Direct;

            RemoveBodies(map, context);
            CharacterFrame frame = MeasureCharacterFrame(root, map);

            Rigidbody[] bodies = new Rigidbody[RagdollBoneMap.BodyCount];
            Collider[] colliders = new Collider[RagdollBoneMap.BodyCount];
            float massTotal = SumMassFractions();
            for (int i = 0; i < RagdollBoneMap.BodyCount; i++)
            {
                RagdollBone bone = (RagdollBone)i;
                ApplyLayer(map[bone].gameObject, settings, context);
                colliders[i] = AddCollider(bone, map, frame, settings.Thickness, context);
                bodies[i] = AddBody(map[bone].gameObject, settings, settings.TotalMass * MassFractions[i] / massTotal, context);
            }

            for (int i = 0; i < RagdollBoneMap.BodyCount; i++)
            {
                RagdollBone bone = (RagdollBone)i;
                if (RagdollBoneMap.TryGetParentBody(bone, out RagdollBone parent))
                    AddJoint(bone, map, bodies[(int)parent], frame, settings.JointLimitScale, context);
            }

            if (settings.AddRagdollComponent)
            {
                RagdollFollower[] followers = settings.ResolveDetachedBones
                    ? CollectFollowers(root, map, frame, bodies)
                    : Array.Empty<RagdollFollower>();
                ragdoll = ConfigureRagdollComponent(root, bodies, colliders, followers, settings, context);
            }
            return true;
        }

        /// <summary>Removes joints, Rigidbodies and colliders from the mapped body bones, and the root RagdollComponent.</summary>
        public static void Remove(Transform root, RagdollBoneMap map, IRagdollBuildContext context = null)
        {
            context ??= Direct;
            if (map != null)
                RemoveBodies(map, context);
            if (root != null && root.TryGetComponent(out RagdollComponent ragdoll))
                context.RemoveComponent(ragdoll);
        }

        private static void RemoveBodies(RagdollBoneMap map, IRagdollBuildContext context)
        {
            List<Component> found = new List<Component>();

            // Joints depend on Rigidbodies, so remove all joints first.
            for (int i = 0; i < RagdollBoneMap.BodyCount; i++)
                RemoveAll<Joint>(map[(RagdollBone)i], found, context);
            for (int i = 0; i < RagdollBoneMap.BodyCount; i++)
            {
                RemoveAll<Rigidbody>(map[(RagdollBone)i], found, context);
                RemoveAll<Collider>(map[(RagdollBone)i], found, context);
            }
        }

        private static void RemoveAll<T>(Transform bone, List<Component> buffer, IRagdollBuildContext context) where T : Component
        {
            if (bone == null)
                return;

            buffer.Clear();
            bone.GetComponents(typeof(T), buffer);
            foreach (Component component in buffer)
                context.RemoveComponent(component);
        }

        private static float SumMassFractions()
        {
            float total = 0f;
            foreach (float fraction in MassFractions)
                total += fraction;
            return total;
        }

        /// <summary>Derives up/right/forward from the skeleton so builds work regardless of root rotation.</summary>
        private static CharacterFrame MeasureCharacterFrame(Transform root, RagdollBoneMap map)
        {
            Vector3 up = map[RagdollBone.Head].position - map[RagdollBone.Pelvis].position;
            up = up.sqrMagnitude > 1e-8f ? up.normalized : root.up;

            Vector3 right = (map[RagdollBone.RightUpperLeg].position - map[RagdollBone.LeftUpperLeg].position)
                + (map[RagdollBone.RightUpperArm].position - map[RagdollBone.LeftUpperArm].position);
            right = Vector3.ProjectOnPlane(right, up);
            right = right.sqrMagnitude > 1e-8f ? right.normalized : Vector3.ProjectOnPlane(root.right, up).normalized;

            return new CharacterFrame(up, right, Vector3.Cross(right, up));
        }

        private static void ApplyLayer(GameObject target, RagdollBuildSettings settings, IRagdollBuildContext context)
        {
            if (!settings.OverrideLayer || target.layer == settings.Layer)
                return;

            context.RecordChange(target);
            target.layer = settings.Layer;
        }

        private static Rigidbody AddBody(GameObject target, RagdollBuildSettings settings, float mass, IRagdollBuildContext context)
        {
            Rigidbody body = context.AddComponent<Rigidbody>(target);
            body.mass = mass;
            body.interpolation = settings.Interpolation;
            body.collisionDetectionMode = settings.CollisionDetection;
            body.isKinematic = !settings.StartActive;
            return body;
        }

        private static Collider AddCollider(RagdollBone bone, RagdollBoneMap map, CharacterFrame frame, float thickness,
            IRagdollBuildContext context)
        {
            switch (bone)
            {
                case RagdollBone.Pelvis:
                    return AddPelvisBox(map, frame, thickness, context);
                case RagdollBone.Torso:
                    return AddTorsoBox(map, frame, thickness, context);
                case RagdollBone.Head:
                    return AddHeadSphere(map, frame, thickness, context);
                default:
                    return AddLimbCapsule(bone, map, thickness, context);
            }
        }

        private static BoxCollider AddPelvisBox(RagdollBoneMap map, CharacterFrame frame, float thickness, IRagdollBuildContext context)
        {
            Transform pelvis = map[RagdollBone.Pelvis];
            Vector3[] points =
            {
                pelvis.position,
                map[RagdollBone.LeftUpperLeg].position,
                map[RagdollBone.RightUpperLeg].position,
                map[RagdollBone.Torso].position
            };
            return AddBodyBox(pelvis, points, frame, PelvisWidthPadding * thickness, PelvisDepthRatio, context);
        }

        private static BoxCollider AddTorsoBox(RagdollBoneMap map, CharacterFrame frame, float thickness, IRagdollBuildContext context)
        {
            Transform torso = map[RagdollBone.Torso];
            Vector3[] points =
            {
                torso.position,
                map[RagdollBone.LeftUpperArm].position,
                map[RagdollBone.RightUpperArm].position,
                map[RagdollBone.Head].position
            };
            return AddBodyBox(torso, points, frame, thickness, TorsoDepthRatio, context);
        }

        /// <summary>
        /// Encloses the points in the bone's local space, widens the axis facing sideways and gives the
        /// axis facing forward a depth proportional to that width.
        /// </summary>
        private static BoxCollider AddBodyBox(Transform bone, Vector3[] worldPoints, CharacterFrame frame, float widthScale,
            float depthRatio, IRagdollBuildContext context)
        {
            Bounds bounds = new Bounds(bone.InverseTransformPoint(worldPoints[0]), Vector3.zero);
            for (int i = 1; i < worldPoints.Length; i++)
                bounds.Encapsulate(bone.InverseTransformPoint(worldPoints[i]));

            int widthAxis = DominantAxis(bone.InverseTransformDirection(frame.Right));
            int depthAxis = DominantAxis(bone.InverseTransformDirection(frame.Forward));
            Vector3 size = bounds.size;
            size[widthAxis] *= widthScale;
            if (depthAxis != widthAxis)
                size[depthAxis] = Mathf.Max(size[depthAxis], size[widthAxis] * depthRatio);

            BoxCollider box = context.AddComponent<BoxCollider>(bone.gameObject);
            box.center = bounds.center;
            box.size = size;
            return box;
        }

        private static SphereCollider AddHeadSphere(RagdollBoneMap map, CharacterFrame frame, float thickness, IRagdollBuildContext context)
        {
            Transform head = map[RagdollBone.Head];
            // A head-top bone gives the real height; shoulder width is the floor when it is missing or too low.
            float shoulderWidth = Vector3.Distance(map[RagdollBone.LeftUpperArm].position, map[RagdollBone.RightUpperArm].position);
            float worldRadius = Mathf.Max(MeasureHeadTop(head, frame.Up) * 0.5f, shoulderWidth * HeadRadiusFromShoulders);

            Vector3 worldCenter = head.position + frame.Up * worldRadius;
            SphereCollider sphere = context.AddComponent<SphereCollider>(head.gameObject);
            sphere.center = head.InverseTransformPoint(worldCenter);
            sphere.radius = worldRadius * thickness / MaxAbsComponent(head.lossyScale);
            return sphere;
        }

        /// <summary>Height of the highest descendant above the head bone, such as a HeadTop_End bone. Zero if none.</summary>
        private static float MeasureHeadTop(Transform head, Vector3 up)
        {
            float best = 0f;
            foreach (Transform child in head.GetComponentsInChildren<Transform>(true))
            {
                if (child == head || child.GetComponent<Renderer>() != null)
                    continue;
                best = Mathf.Max(best, Vector3.Dot(child.position - head.position, up));
            }

            return best;
        }

        private static CapsuleCollider AddLimbCapsule(RagdollBone bone, RagdollBoneMap map, float thickness, IRagdollBuildContext context)
        {
            Transform limb = map[bone];
            Vector3 localEnd = limb.InverseTransformPoint(FindLimbEnd(bone, map));
            int axis = DominantAxis(localEnd);
            float length = Mathf.Abs(localEnd[axis]);

            Vector3 center = Vector3.zero;
            center[axis] = localEnd[axis] * 0.5f;

            CapsuleCollider capsule = context.AddComponent<CapsuleCollider>(limb.gameObject);
            capsule.direction = axis;
            capsule.center = center;
            capsule.height = length;
            capsule.radius = length * LimbRadiusRatio(bone) * thickness;
            return capsule;
        }

        /// <summary>World point where a limb segment ends. Missing hands and feet are extrapolated from the parent segment.</summary>
        private static Vector3 FindLimbEnd(RagdollBone bone, RagdollBoneMap map)
        {
            RagdollBoneMap.TryGetLimbEnd(bone, out RagdollBone endBone);
            Transform limb = map[bone];
            Transform end = map[endBone];
            bool isLowerArm = bone == RagdollBone.LeftLowerArm || bone == RagdollBone.RightLowerArm;

            if (end != null)
                return isLowerArm ? limb.position + (end.position - limb.position) * LowerArmReach : end.position;

            RagdollBoneMap.TryGetParentBody(bone, out RagdollBone parent);
            Vector3 parentSegment = limb.position - map[parent].position;
            float extension = isLowerArm ? MissingHandExtension * LowerArmReach : MissingFootExtension;
            return limb.position + parentSegment * extension;
        }

        private static float LimbRadiusRatio(RagdollBone bone)
        {
            switch (bone)
            {
                case RagdollBone.LeftUpperArm:
                case RagdollBone.RightUpperArm:
                    return UpperArmRadius;
                case RagdollBone.LeftLowerArm:
                case RagdollBone.RightLowerArm:
                    return LowerArmRadius;
                case RagdollBone.LeftUpperLeg:
                case RagdollBone.RightUpperLeg:
                    return UpperLegRadius;
                default:
                    return LowerLegRadius;
            }
        }

        private static void AddJoint(RagdollBone bone, RagdollBoneMap map, Rigidbody parentBody, CharacterFrame frame,
            float limitScale, IRagdollBuildContext context)
        {
            Transform transform = map[bone];
            ResolveJointAxes(bone, map, frame, out Vector3 twistAxis, out Vector3 swingAxis);
            JointProfile profile = GetJointProfile(bone);

            CharacterJoint joint = context.AddComponent<CharacterJoint>(transform.gameObject);
            joint.connectedBody = parentBody;
            joint.anchor = Vector3.zero;
            joint.axis = transform.InverseTransformDirection(twistAxis);
            joint.swingAxis = transform.InverseTransformDirection(swingAxis);
            joint.lowTwistLimit = CreateLimit(profile.LowTwist * limitScale);
            joint.highTwistLimit = CreateLimit(profile.HighTwist * limitScale);
            joint.swing1Limit = CreateLimit(profile.Swing1 * limitScale);
            joint.swing2Limit = CreateLimit(profile.Swing2 * limitScale);
            joint.enableProjection = true;
        }

        /// <summary>
        /// Spine, hips, knees and head bend around the character's right axis. Arms bend around the axis
        /// perpendicular to the arm and the character's forward, which mirrors automatically per side.
        /// </summary>
        private static void ResolveJointAxes(RagdollBone bone, RagdollBoneMap map, CharacterFrame frame,
            out Vector3 twistAxis, out Vector3 swingAxis)
        {
            swingAxis = frame.Forward;
            twistAxis = frame.Right;

            bool isArm = bone == RagdollBone.LeftUpperArm || bone == RagdollBone.RightUpperArm
                || bone == RagdollBone.LeftLowerArm || bone == RagdollBone.RightLowerArm;
            if (!isArm)
                return;

            Vector3 armDirection = FindLimbEnd(bone, map) - map[bone].position;
            Vector3 bendAxis = Vector3.Cross(armDirection, frame.Forward);
            twistAxis = bendAxis.sqrMagnitude > 1e-8f ? bendAxis.normalized : frame.Up;
        }

        private static JointProfile GetJointProfile(RagdollBone bone)
        {
            switch (bone)
            {
                case RagdollBone.Torso: return new JointProfile(-30f, 20f, 15f, 15f);
                case RagdollBone.Head: return new JointProfile(-40f, 25f, 25f, 35f);
                case RagdollBone.LeftUpperArm:
                case RagdollBone.RightUpperArm: return new JointProfile(-80f, 30f, 70f, 25f);
                case RagdollBone.LeftLowerArm:
                case RagdollBone.RightLowerArm: return new JointProfile(-120f, 0f, 0f, 0f);
                case RagdollBone.LeftUpperLeg:
                case RagdollBone.RightUpperLeg: return new JointProfile(-35f, 115f, 70f, 45f);
                default: return new JointProfile(-120f, 0f, 0f, 0f);
            }
        }

        private static SoftJointLimit CreateLimit(float degrees)
        {
            SoftJointLimit limit = new SoftJointLimit();
            limit.limit = Mathf.Clamp(degrees, -177f, 177f);
            return limit;
        }

        private static RagdollComponent ConfigureRagdollComponent(Transform root, Rigidbody[] bodies, Collider[] colliders,
            RagdollFollower[] followers, RagdollBuildSettings settings, IRagdollBuildContext context)
        {
            if (root.TryGetComponent(out RagdollComponent ragdoll))
                context.RecordChange(ragdoll);
            else
                ragdoll = context.AddComponent<RagdollComponent>(root.gameObject);

            Animator animator = root.GetComponentInChildren<Animator>(true);
            if (animator != null)
                context.RecordChange(animator);
            ragdoll.ConfigureBodies(animator, bodies, colliders, followers, settings.StartActive, settings.KeepCollidersWhenInactive);
            return ragdoll;
        }

        /// <summary>
        /// Finds weighted skin bones that no ragdoll body moves: not a body, not under one, and not above one.
        /// A bone sitting on a body bone (a stretch or twin bone) follows that body. A bone under a followed bone keeps
        /// its ancestor's body unless it is much closer to another one, so hair and cloth chains stay rigid. Other bones
        /// follow the nearest body segment. Redundant followers are skipped; parents come before children.
        /// </summary>
        private static RagdollFollower[] CollectFollowers(Transform root, RagdollBoneMap map, CharacterFrame frame, Rigidbody[] bodies)
        {
            HashSet<Transform> weighted = RagdollBoneFinder.CollectWeightedBones(root);
            if (weighted.Count == 0)
                return Array.Empty<RagdollFollower>();

            Transform[] bodyBones = new Transform[RagdollBoneMap.BodyCount];
            Vector3[] segmentStarts = new Vector3[RagdollBoneMap.BodyCount];
            Vector3[] segmentEnds = new Vector3[RagdollBoneMap.BodyCount];
            MeasureBodySegments(map, frame, bodyBones, segmentStarts, segmentEnds);

            List<Transform> orphans = new List<Transform>();
            foreach (Transform bone in weighted)
            {
                if (!IsMovedByBody(bone, root, bodyBones) && !ContainsBody(bone, bodyBones))
                    orphans.Add(bone);
            }
            orphans.Sort((a, b) => Depth(a, root).CompareTo(Depth(b, root)));

            Dictionary<Transform, int> followedBody = new Dictionary<Transform, int>();
            List<RagdollFollower> followers = new List<RagdollFollower>();
            foreach (Transform orphan in orphans)
            {
                int ancestorBody = FindFollowedAncestorBody(orphan, root, followedBody);
                int body = ChooseFollowedBody(orphan.position, ancestorBody, bodyBones, segmentStarts, segmentEnds);
                followedBody[orphan] = body;
                if (ancestorBody != body)
                    followers.Add(new RagdollFollower(orphan, bodies[body].transform));
            }

            return followers.ToArray();
        }

        /// <summary>Line segments that approximate each body: limbs run to their end, the head extends upward.</summary>
        private static void MeasureBodySegments(RagdollBoneMap map, CharacterFrame frame, Transform[] bodyBones,
            Vector3[] starts, Vector3[] ends)
        {
            float shoulderWidth = Vector3.Distance(map[RagdollBone.LeftUpperArm].position, map[RagdollBone.RightUpperArm].position);
            for (int i = 0; i < RagdollBoneMap.BodyCount; i++)
            {
                RagdollBone bone = (RagdollBone)i;
                bodyBones[i] = map[bone];
                starts[i] = map[bone].position;
                switch (bone)
                {
                    case RagdollBone.Pelvis: ends[i] = map[RagdollBone.Torso].position; break;
                    case RagdollBone.Torso: ends[i] = map[RagdollBone.Head].position; break;
                    case RagdollBone.Head: ends[i] = starts[i] + frame.Up * shoulderWidth * 0.6f; break;
                    default: ends[i] = FindLimbEnd(bone, map); break;
                }
            }
        }

        private static int ChooseFollowedBody(Vector3 point, int ancestorBody, Transform[] bodyBones, Vector3[] starts, Vector3[] ends)
        {
            for (int i = 0; i < bodyBones.Length; i++)
            {
                if ((bodyBones[i].position - point).sqrMagnitude < CoincidentBoneDistance * CoincidentBoneDistance)
                    return i;
            }

            int nearest = 0;
            float nearestDistance = float.MaxValue;
            for (int i = 0; i < starts.Length; i++)
            {
                // A bone sitting on a joint belongs to the child body that starts there.
                float distance = DistanceToSegment(point, starts[i], ends[i]);
                bool isTie = Mathf.Abs(distance - nearestDistance) < CoincidentBoneDistance;
                bool startsCloser = (starts[i] - point).sqrMagnitude < (starts[nearest] - point).sqrMagnitude;
                if (isTie ? startsCloser : distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = i;
                }
            }

            if (ancestorBody < 0)
                return nearest;

            float ancestorDistance = DistanceToSegment(point, starts[ancestorBody], ends[ancestorBody]);
            return nearestDistance < ancestorDistance * RetargetDistanceRatio ? nearest : ancestorBody;
        }

        private static float DistanceToSegment(Vector3 point, Vector3 start, Vector3 end)
        {
            Vector3 segment = end - start;
            float t = segment.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(point - start, segment) / segment.sqrMagnitude) : 0f;
            return Vector3.Distance(start + segment * t, point);
        }

        private static bool IsMovedByBody(Transform bone, Transform root, Transform[] bodyBones)
        {
            for (Transform current = bone; current != null && current != root.parent; current = current.parent)
            {
                if (Array.IndexOf(bodyBones, current) >= 0)
                    return true;
            }

            return false;
        }

        private static bool ContainsBody(Transform bone, Transform[] bodyBones)
        {
            foreach (Transform body in bodyBones)
            {
                if (body.IsChildOf(bone))
                    return true;
            }

            return false;
        }

        private static int FindFollowedAncestorBody(Transform bone, Transform root, Dictionary<Transform, int> followedBody)
        {
            for (Transform current = bone.parent; current != null && current != root.parent; current = current.parent)
            {
                if (followedBody.TryGetValue(current, out int body))
                    return body;
            }

            return -1;
        }

        private static int Depth(Transform bone, Transform root)
        {
            int depth = 0;
            for (Transform current = bone; current != null && current != root; current = current.parent)
                depth++;
            return depth;
        }

        private static int DominantAxis(Vector3 vector)
        {
            Vector3 absolute = new Vector3(Mathf.Abs(vector.x), Mathf.Abs(vector.y), Mathf.Abs(vector.z));
            if (absolute.x >= absolute.y && absolute.x >= absolute.z)
                return 0;
            return absolute.y >= absolute.z ? 1 : 2;
        }

        private static float MaxAbsComponent(Vector3 vector)
        {
            float max = Mathf.Max(Mathf.Abs(vector.x), Mathf.Max(Mathf.Abs(vector.y), Mathf.Abs(vector.z)));
            return max > 1e-6f ? max : 1f;
        }
    }
}
