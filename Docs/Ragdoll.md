# Ragdoll auto rig

## 🎯 What it does

Turns a rigged humanoid into a ragdoll in one click. The tool finds the skeleton's bones, then adds sized colliders, Rigidbodies with human mass proportions, and limited CharacterJoints. A `RagdollComponent` on the root switches between Animator-driven and physics-driven bodies at runtime.

| Piece | Role |
| --- | --- |
| `RagdollAutoRigWindow` | Editor window: detect, review, build, remove. Supports Undo. |
| `RagdollBoneFinder` | Maps transforms to the 11 body parts plus hands and feet. |
| `RagdollBuilder` | Creates or removes the physics components. Works in the Editor and at runtime. |
| `RagdollComponent` | Runtime toggle, forces, follower bones and the `ActiveChanged` event. |

## 🛠️ How to use it

1. Select the character root in the scene or in Prefab Mode.
2. Open **Tools > UnscriptedEngine > Physics > Ragdoll Auto Rig**. Bones are detected immediately and drawn in the Scene view.
3. Fix any red (missing) or wrong fields by dragging the right transform in.
4. Adjust **Settings**, then click **Build Ragdoll**. Building again replaces the previous ragdoll.

Then trigger it from gameplay:

```csharp
[SerializeField]
[Tooltip("Ragdoll on this character.")]
private RagdollComponent ragdoll;

private void Die(Vector3 hitForce, Vector3 hitPoint)
{
    ragdoll.ActivateRagdoll();
    ragdoll.AddForceAtPosition(hitForce, hitPoint);
}
```

Add the character's own collider (CharacterController or capsule) to **Character Colliders** and movement or input scripts to **Disable While Active**. They switch off while ragdolling, and body colliders never collide with them.

| Setting | Effect |
| --- | --- |
| Total Mass | Split across parts: pelvis 20%, torso 30%, head 8%, each thigh 10%, and so on. |
| Thickness | Scales collider radii, widths and depths. Lengths follow the bones. |
| Joint Limit Scale | Scales every joint angle. 0 is rigid; 1 is the default human range. |
| Resolve Detached Bones | Builds even when parts are not parented in a chain, and makes stray skinned bones follow the ragdoll. On by default. |
| Start Active | Starts simulated. Otherwise bodies are kinematic and follow the Animator. |
| Keep Colliders When Inactive | Leaves body colliders on while animated, so they work as hitboxes. |

## ⚙️ How it works

```mermaid
flowchart LR
    Root[Character root] --> Finder[RagdollBoneFinder]
    Finder --> Map[RagdollBoneMap]
    Map --> Builder[RagdollBuilder]
    Builder --> Parts[Colliders + Rigidbodies + CharacterJoints]
    Builder --> Component[RagdollComponent]
```

- **Detection.** A Humanoid avatar is used first. Remaining parts are matched by name: Mixamo, Unreal, 3ds Max Biped, Rigify, Auto-Rig Pro and similar `_l`/`.L`/`Left` patterns work. Exact names beat partial ones, and bones with skin weights beat control bones. Twist, IK/FK, pole, stretch and end bones are skipped, as are objects with a Renderer. A strict pass expects a parented chain; a loose pass then fills the gaps anywhere under the root.
- **Colliders.** Pelvis and torso get boxes that enclose the hips, shoulders and neck. The head gets a sphere sized from a head-top bone or the shoulder width. Limbs get capsules that run to the next bone.
- **Joints.** Axes come from the skeleton's own up, right and forward, so root rotation and T-pose or A-pose do not matter. Elbows and knees only bend the natural way; hips flex 80° forward and 20° back. Limits are measured from the pose at build time.
- **Detached rigs.** Joints connect bodies whether or not their transforms are nested, so a loose rig can still simulate. The remaining risk is skinned bones that no body moves. When a body sits under such a weighted bone, the body moves up to it. Any other weighted bone outside the ragdoll becomes a follower: it copies the body it sits on, or else its ancestor's body or the nearest body. Followers keep the offset they had when the ragdoll activated and update in `LateUpdate` only while active. A clean rig gets no followers.
- **Toggle.** Activating makes bodies dynamic, enables body colliders, and disables the Animator, character colliders and listed behaviours. Deactivating reverses this.

## 🧩 How to extend it

Build at runtime, or from another tool, with `RagdollBuilder.TryBuild`. Pass a custom `IRagdollBuildContext` to control how components are added and removed; the window uses one that records Undo.

```csharp
RagdollBoneMap bones = RagdollBoneFinder.FindBones(character.transform);
RagdollBuildSettings settings = new RagdollBuildSettings { TotalMass = 60f, StartActive = true };
if (!RagdollBuilder.TryBuild(character.transform, bones, settings, out RagdollComponent ragdoll, out string error))
    Debug.LogWarning(error);
```

Override any single detection result by assigning `bones[RagdollBone.Head] = myHead;` before building. Tune individual joints or colliders on the bones afterwards; they are ordinary Unity components.

## ⚠️ Limitations

- **Remove Ragdoll and rebuilding delete every Joint, Rigidbody and Collider on the 11 mapped bones**, including ones you added yourself. Other bones are untouched.
- Detached rigs are resolved by heuristics. The raw Auto-Rig Pro export `Klara_a_DL.fbx` builds, falls and keeps its mesh intact, but review the chosen bones. Duplicate head rigs, for example, can leave one head following the torso. Followers are rigid, so hair or cloth chains move as one piece with their body. Turn **Resolve Detached Bones** off to require a parented chain. A clean game/Humanoid export is still the most reliable input.
- Bodies cover the classic 11 parts. Hands, feet, fingers, neck and extra spine bones follow their parent body.
- Deactivating snaps back to the current animation. Getting up from the fallen pose, matching animation velocity on activation, and network replication are not included.
- Each character adds 11 bodies. While inactive they are kinematic and follow the Animator, which still costs transform syncs; keep **Keep Colliders When Inactive** off unless you need hitboxes. On browser builds, budget the number of simultaneously active ragdolls.
- Followers cost one transform write each per frame while ragdolling. Klara needs 35.
- Covered by `Tests/Editor/RagdollAutoRigTests.cs`. Joint bend directions were checked with physics on a rotated test rig; tune limits per character as needed.
