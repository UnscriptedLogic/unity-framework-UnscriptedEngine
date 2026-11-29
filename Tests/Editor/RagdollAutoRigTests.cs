using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnscriptedEngine;

public sealed class RagdollAutoRigTests
{
    private GameObject root;

    [TearDown]
    public void DestroyCharacter()
    {
        if (root == null)
            return;

        foreach (SkinnedMeshRenderer skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            Object.DestroyImmediate(skin.sharedMesh);
        Object.DestroyImmediate(root);
    }

    [Test]
    public void FindsMixamoBonesByName()
    {
        root = CreateMixamoCharacter();
        RagdollBoneMap map = RagdollBoneFinder.FindBones(root.transform);

        Assert.That(map[RagdollBone.Pelvis].name, Is.EqualTo("mixamorig:Hips"));
        Assert.That(map[RagdollBone.Torso].name, Is.EqualTo("mixamorig:Spine1"));
        Assert.That(map[RagdollBone.Head].name, Is.EqualTo("mixamorig:Head"));
        Assert.That(map[RagdollBone.LeftUpperArm].name, Is.EqualTo("mixamorig:LeftArm"));
        Assert.That(map[RagdollBone.LeftLowerArm].name, Is.EqualTo("mixamorig:LeftForeArm"));
        Assert.That(map[RagdollBone.RightHand].name, Is.EqualTo("mixamorig:RightHand"));
        Assert.That(map[RagdollBone.LeftUpperLeg].name, Is.EqualTo("mixamorig:LeftUpLeg"));
        Assert.That(map[RagdollBone.RightLowerLeg].name, Is.EqualTo("mixamorig:RightLeg"));
        Assert.That(map[RagdollBone.RightFoot].name, Is.EqualTo("mixamorig:RightFoot"));
    }

    [Test]
    public void FindsUnrealStyleBonesAndSkipsTwistBonesAndMeshes()
    {
        root = new GameObject("Character");
        new GameObject("head").AddComponent<MeshRenderer>().transform.SetParent(root.transform);
        AddBone(AddBone(root.transform, "Head_Group", Vector3.zero), "Head_M", new Vector3(0f, 1.6f, 0f));
        AddBone(root.transform, "root_ctrl", Vector3.zero);
        Transform pelvis = AddBone(root.transform, "pelvis", new Vector3(0f, 1f, 0f));
        Transform spine1 = AddBone(pelvis, "spine_01", new Vector3(0f, 1.1f, 0f));
        Transform spine2 = AddBone(spine1, "spine_02", new Vector3(0f, 1.25f, 0f));
        Transform spine3 = AddBone(spine2, "spine_03", new Vector3(0f, 1.4f, 0f));
        Transform neck = AddBone(spine3, "neck_01", new Vector3(0f, 1.55f, 0f));
        AddBone(neck, "head", new Vector3(0f, 1.62f, 0f));
        AddArm(spine3, "clavicle_{0}", "upperarm_{0}", "lowerarm_{0}", "hand_{0}", "l", -1f, "upperarm_twist_01_{0}");
        AddArm(spine3, "clavicle_{0}", "upperarm_{0}", "lowerarm_{0}", "hand_{0}", "r", 1f, "upperarm_twist_01_{0}");
        AddLeg(pelvis, "thigh_{0}", "calf_{0}", "foot_{0}", "l", -1f);
        AddLeg(pelvis, "thigh_{0}", "calf_{0}", "foot_{0}", "r", 1f);

        RagdollBoneMap map = RagdollBoneFinder.FindBones(root.transform);

        Assert.That(map[RagdollBone.Pelvis].name, Is.EqualTo("pelvis"));
        Assert.That(map[RagdollBone.Torso].name, Is.EqualTo("spine_02"));
        Assert.That(map[RagdollBone.Head].parent, Is.EqualTo(neck));
        Assert.That(map[RagdollBone.LeftUpperArm].name, Is.EqualTo("upperarm_l"));
        Assert.That(map[RagdollBone.LeftLowerArm].name, Is.EqualTo("lowerarm_l"));
        Assert.That(map[RagdollBone.RightUpperLeg].name, Is.EqualTo("thigh_r"));
        Assert.That(map[RagdollBone.RightLowerLeg].name, Is.EqualTo("calf_r"));
        Assert.That(map[RagdollBone.LeftFoot].name, Is.EqualTo("foot_l"));
    }

    [Test]
    public void BuildCreatesConnectedBodiesWithTotalMass()
    {
        root = CreateMixamoCharacter();
        RagdollBoneMap map = RagdollBoneFinder.FindBones(root.transform);
        RagdollBuildSettings settings = new RagdollBuildSettings { TotalMass = 80f };

        bool built = RagdollBuilder.TryBuild(root.transform, map, settings, out RagdollComponent ragdoll, out string error);

        Assert.That(built, Is.True, error);
        Assert.That(ragdoll, Is.Not.Null);
        Assert.That(ragdoll.Bodies.Count, Is.EqualTo(RagdollBoneMap.BodyCount));
        Assert.That(SumMass(root), Is.EqualTo(80f).Within(0.01f));
        Assert.That(root.GetComponentsInChildren<CharacterJoint>().Length, Is.EqualTo(RagdollBoneMap.BodyCount - 1));
        Assert.That(map[RagdollBone.LeftLowerArm].GetComponent<CharacterJoint>().connectedBody,
            Is.EqualTo(map[RagdollBone.LeftUpperArm].GetComponent<Rigidbody>()));
        Assert.That(map[RagdollBone.Head].GetComponent<CharacterJoint>().connectedBody,
            Is.EqualTo(map[RagdollBone.Torso].GetComponent<Rigidbody>()));
        Assert.That(map[RagdollBone.Pelvis].GetComponent<CharacterJoint>(), Is.Null);
        Assert.That(map[RagdollBone.Pelvis].GetComponent<Rigidbody>().isKinematic, Is.True);
    }

    [Test]
    public void LimbCapsulesSpanToTheNextBone()
    {
        root = CreateMixamoCharacter();
        RagdollBoneMap map = RagdollBoneFinder.FindBones(root.transform);
        Assert.That(RagdollBuilder.TryBuild(root.transform, map, new RagdollBuildSettings(), out _, out string error), Is.True, error);

        CapsuleCollider thigh = map[RagdollBone.LeftUpperLeg].GetComponent<CapsuleCollider>();
        float thighLength = Vector3.Distance(map[RagdollBone.LeftUpperLeg].position, map[RagdollBone.LeftLowerLeg].position);
        Assert.That(thigh.height, Is.EqualTo(thighLength).Within(0.001f));
        Assert.That(thigh.radius, Is.GreaterThan(0f).And.LessThan(thigh.height * 0.5f));
        Assert.That(map[RagdollBone.Head].GetComponent<SphereCollider>().radius, Is.GreaterThan(0.05f));
        Assert.That(map[RagdollBone.Torso].GetComponent<BoxCollider>().size.z, Is.GreaterThan(0.05f));
    }

    [Test]
    public void RebuildReplacesComponentsAndRemoveClearsThem()
    {
        root = CreateMixamoCharacter();
        RagdollBoneMap map = RagdollBoneFinder.FindBones(root.transform);
        Assert.That(RagdollBuilder.TryBuild(root.transform, map, new RagdollBuildSettings(), out _, out _), Is.True);
        Assert.That(RagdollBuilder.TryBuild(root.transform, map, new RagdollBuildSettings(), out _, out _), Is.True);

        Assert.That(root.GetComponentsInChildren<Rigidbody>().Length, Is.EqualTo(RagdollBoneMap.BodyCount));
        Assert.That(root.GetComponentsInChildren<Collider>().Length, Is.EqualTo(RagdollBoneMap.BodyCount));

        RagdollBuilder.Remove(root.transform, map);
        Assert.That(root.GetComponentsInChildren<Rigidbody>().Length, Is.Zero);
        Assert.That(root.GetComponentsInChildren<Joint>().Length, Is.Zero);
        Assert.That(root.GetComponent<RagdollComponent>(), Is.Null);
    }

    [Test]
    public void ValidationReportsMissingBones()
    {
        root = CreateMixamoCharacter();
        RagdollBoneMap map = RagdollBoneFinder.FindBones(root.transform);
        map[RagdollBone.Head] = null;

        Assert.That(RagdollBuilder.TryBuild(root.transform, map, new RagdollBuildSettings(), out _, out string error), Is.False);
        StringAssert.Contains("Head", error);
        Assert.That(root.GetComponentsInChildren<Rigidbody>().Length, Is.Zero);
    }

    [Test]
    public void ToggleSwitchesBodiesAndAnimator()
    {
        root = CreateMixamoCharacter();
        Animator animator = root.AddComponent<Animator>();
        RagdollBoneMap map = RagdollBoneFinder.FindBones(root.transform);
        Assert.That(RagdollBuilder.TryBuild(root.transform, map, new RagdollBuildSettings(), out RagdollComponent ragdoll, out _), Is.True);
        List<bool> changes = new List<bool>();
        ragdoll.ActiveChanged += changes.Add;

        ragdoll.ActivateRagdoll();
        Assert.That(ragdoll.IsActive, Is.True);
        Assert.That(animator.enabled, Is.False);
        Assert.That(ragdoll.Bodies[0].isKinematic, Is.False);
        Assert.That(map[RagdollBone.Head].GetComponent<Collider>().enabled, Is.True);

        ragdoll.DeactivateRagdoll();
        Assert.That(animator.enabled, Is.True);
        Assert.That(ragdoll.Bodies[0].isKinematic, Is.True);
        Assert.That(map[RagdollBone.Head].GetComponent<Collider>().enabled, Is.False);
        Assert.That(changes, Is.EqualTo(new[] { true, false }));
    }

    [Test]
    public void FindsDetachedAutoRigProStyleBones()
    {
        root = new GameObject("Character");
        Transform traj = AddBone(root.transform, "c_traj", Vector3.zero);
        Transform pelvis = AddBone(traj, "root.x", new Vector3(0f, 1f, 0f));
        AddBone(traj, "c_thigh_b.l", new Vector3(-0.09f, 0.93f, 0f));
        AddLeg(pelvis, "thigh.{0}", "leg.{0}", "foot.{0}", "l", -1f);
        AddLeg(pelvis, "thigh.{0}", "leg.{0}", "foot.{0}", "r", 1f);
        Transform spine1 = AddBone(pelvis, "spine_01.x", new Vector3(0f, 1.1f, 0f));
        Transform spine2 = AddBone(spine1, "spine_02.x", new Vector3(0f, 1.25f, 0f));
        AddBone(spine2, "spine_03.x", new Vector3(0f, 1.4f, 0f));
        AddBone(traj, "head.x", new Vector3(0f, 1.6f, 0f));
        AddBone(traj, "arm.l", new Vector3(-0.18f, 1.42f, 0f));
        Transform forearm = AddBone(traj, "forearm.l", new Vector3(-0.46f, 1.42f, 0f));
        AddBone(forearm, "hand.l", new Vector3(-0.72f, 1.42f, 0f));

        RagdollBoneMap map = RagdollBoneFinder.FindBones(root.transform);

        Assert.That(map[RagdollBone.Pelvis].name, Is.EqualTo("root.x"));
        Assert.That(map[RagdollBone.LeftUpperLeg].name, Is.EqualTo("thigh.l"));
        Assert.That(map[RagdollBone.Torso].name, Is.EqualTo("spine_02.x"));
        Assert.That(map[RagdollBone.Head].name, Is.EqualTo("head.x"));
        Assert.That(map[RagdollBone.LeftUpperArm].name, Is.EqualTo("arm.l"));
        Assert.That(map[RagdollBone.LeftLowerArm].name, Is.EqualTo("forearm.l"));
        Assert.That(map[RagdollBone.LeftHand].name, Is.EqualTo("hand.l"));
    }

    [Test]
    public void DetachedBonesBuildAndWeightedOrphansFollowTheNearestBody()
    {
        root = CreateMixamoCharacter();
        RagdollBoneMap map = RagdollBoneFinder.FindBones(root.transform);
        Transform controls = AddBone(root.transform, "controls", Vector3.zero);
        Transform forearm = map[RagdollBone.LeftLowerArm];
        forearm.SetParent(controls, true);
        Transform elbow = AddBone(controls, "Elbow_L", forearm.position + new Vector3(-0.05f, 0f, 0f));
        Transform unweighted = AddBone(controls, "c_hand_ik.l", forearm.position);
        AddSkin(root.transform, new[] { elbow, map[RagdollBone.Pelvis], unweighted, controls }, new[] { 0, 1, 0, 3 });

        Assert.That(RagdollBuilder.Validate(root.transform, map, out _, false), Is.False);
        RagdollBuildSettings strict = new RagdollBuildSettings { ResolveDetachedBones = false };
        Assert.That(RagdollBuilder.TryBuild(root.transform, map, strict, out _, out _), Is.False);

        Assert.That(RagdollBuilder.TryBuild(root.transform, map, new RagdollBuildSettings(), out RagdollComponent ragdoll, out string error), Is.True, error);
        Assert.That(ragdoll.Followers.Count, Is.EqualTo(1));
        Assert.That(ragdoll.Followers[0].Target, Is.EqualTo(elbow));
        Assert.That(ragdoll.Followers[0].Source, Is.EqualTo(forearm));

        ragdoll.ActivateRagdoll();
        Vector3 unweightedStart = unweighted.position;
        Vector3 localOffset = forearm.InverseTransformPoint(elbow.position);
        forearm.SetPositionAndRotation(forearm.position + Vector3.down * 0.5f, Quaternion.Euler(0f, 0f, 90f));
        ragdoll.UpdateFollowers();
        Assert.That(Vector3.Distance(elbow.position, forearm.TransformPoint(localOffset)), Is.LessThan(1e-4f));
        Assert.That(unweighted.position, Is.EqualTo(unweightedStart));
    }

    private static void AddSkin(Transform parent, Transform[] bones, int[] weightedBoneIndices)
    {
        GameObject body = new GameObject("Body");
        body.transform.SetParent(parent, false);
        Mesh mesh = new Mesh();
        Vector3[] vertices = new Vector3[weightedBoneIndices.Length];
        BoneWeight[] weights = new BoneWeight[weightedBoneIndices.Length];
        for (int i = 0; i < weightedBoneIndices.Length; i++)
            weights[i] = new BoneWeight { boneIndex0 = weightedBoneIndices[i], weight0 = 1f };

        Matrix4x4[] bindposes = new Matrix4x4[bones.Length];
        for (int i = 0; i < bones.Length; i++)
            bindposes[i] = bones[i].worldToLocalMatrix;

        mesh.vertices = vertices;
        mesh.boneWeights = weights;
        mesh.bindposes = bindposes;
        SkinnedMeshRenderer skin = body.AddComponent<SkinnedMeshRenderer>();
        skin.bones = bones;
        skin.sharedMesh = mesh;
    }

    private static float SumMass(GameObject target)
    {
        float total = 0f;
        foreach (Rigidbody body in target.GetComponentsInChildren<Rigidbody>())
            total += body.mass;
        return total;
    }

    /// <summary>Character facing +Z with its right side on +X, using Mixamo bone names.</summary>
    private static GameObject CreateMixamoCharacter()
    {
        GameObject character = new GameObject("Character");
        Transform hips = AddBone(character.transform, "mixamorig:Hips", new Vector3(0f, 1f, 0f));
        Transform spine = AddBone(hips, "mixamorig:Spine", new Vector3(0f, 1.1f, 0f));
        Transform spine1 = AddBone(spine, "mixamorig:Spine1", new Vector3(0f, 1.22f, 0f));
        Transform spine2 = AddBone(spine1, "mixamorig:Spine2", new Vector3(0f, 1.35f, 0f));
        Transform neck = AddBone(spine2, "mixamorig:Neck", new Vector3(0f, 1.5f, 0f));
        Transform head = AddBone(neck, "mixamorig:Head", new Vector3(0f, 1.58f, 0.02f));
        AddBone(head, "mixamorig:HeadTop_End", new Vector3(0f, 1.78f, 0.02f));
        AddArm(spine2, "mixamorig:{0}Shoulder", "mixamorig:{0}Arm", "mixamorig:{0}ForeArm", "mixamorig:{0}Hand", "Left", -1f, null);
        AddArm(spine2, "mixamorig:{0}Shoulder", "mixamorig:{0}Arm", "mixamorig:{0}ForeArm", "mixamorig:{0}Hand", "Right", 1f, null);
        AddLeg(hips, "mixamorig:{0}UpLeg", "mixamorig:{0}Leg", "mixamorig:{0}Foot", "Left", -1f);
        AddLeg(hips, "mixamorig:{0}UpLeg", "mixamorig:{0}Leg", "mixamorig:{0}Foot", "Right", 1f);
        return character;
    }

    private static void AddArm(Transform chest, string shoulderName, string upperName, string lowerName, string handName,
        string side, float sign, string twistName)
    {
        Transform shoulder = AddBone(chest, string.Format(shoulderName, side), new Vector3(0.07f * sign, 1.42f, 0f));
        Transform upper = AddBone(shoulder, string.Format(upperName, side), new Vector3(0.18f * sign, 1.42f, 0f));
        if (twistName != null)
            AddBone(upper, string.Format(twistName, side), new Vector3(0.25f * sign, 1.42f, 0f));
        Transform lower = AddBone(upper, string.Format(lowerName, side), new Vector3(0.46f * sign, 1.42f, 0f));
        AddBone(lower, string.Format(handName, side), new Vector3(0.72f * sign, 1.42f, 0f));
    }

    private static void AddLeg(Transform hips, string upperName, string lowerName, string footName, string side, float sign)
    {
        Transform upper = AddBone(hips, string.Format(upperName, side), new Vector3(0.09f * sign, 0.93f, 0f));
        Transform lower = AddBone(upper, string.Format(lowerName, side), new Vector3(0.09f * sign, 0.5f, 0f));
        AddBone(lower, string.Format(footName, side), new Vector3(0.09f * sign, 0.08f, 0f));
    }

    private static Transform AddBone(Transform parent, string name, Vector3 worldPosition)
    {
        Transform bone = new GameObject(name).transform;
        bone.SetParent(parent, false);
        bone.position = worldPosition;
        return bone;
    }
}
