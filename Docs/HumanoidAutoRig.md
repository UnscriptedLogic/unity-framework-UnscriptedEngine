# Humanoid Auto Rig

**Tools > UnscriptedEngine > Humanoid Auto Rig** fits, skins, and saves a Unity Humanoid character from an unrigged model. All processing runs inside the Unity Editor.

1. Select an imported model, prefab, or scene object with one body `MeshFilter` and `MeshRenderer`. Start in an upright T-pose, with arms out and legs apart. Use **Rotate Model 90°** until the model faces the Front camera.
2. Click the chin, groin, shoulder joint, elbow, wrist, knee, and ankle as prompted in the **Landmark** field. **Mirror** fills the opposite side across the groin. Turn it off for an asymmetric character. Left and right mean the character’s left and right.
3. Check the **Side** view. Shift-click an existing landmark to move it in that view while retaining its depth along the view axis. Use **Position** to edit all three coordinates directly.
4. Click **Generate Rig**. Drop in a clip imported as **Humanoid** and scrub **Preview Time** to check the shoulders, knees, and elbows. Open **Joint Positions and Weights** to adjust individual joints, rebind, or inspect influences in the rest pose. Use **Edit Landmarks** to start a fresh fit from the current landmarks.
5. Click **Save Rigged Prefab**. Unity writes a prefab and companion `.asset` containing the skinned mesh and Avatar. Keep both files together when moving the rig between projects. Assign an Animator Controller or use Timeline to animate it. Materials reference the source material assets.

The generated character has a root Animator, a bone hierarchy, and a `Body` child with a Skinned Mesh Renderer. The tool processes the selected model’s geometry. Add colliders, gameplay scripts, and accessories to the generated prefab as needed. Fingers and multiple body meshes are outside the current solver’s scope.

`HumanoidSkeleton` fits landmarks in character-local space and creates the Unity Avatar. `HumanoidSkinWeights` bounds influences to neighboring joints and smooths weights over welded triangle edges. `HumanoidRigModel` reads the source mesh and resolves landmark picks, and `HumanoidRig` owns generated assets and prefab saving.
