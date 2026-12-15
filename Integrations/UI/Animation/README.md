# UIAnims

Reusable uGUI motion components in `UnscriptedEngine.UI`. Requires the existing UnscriptedEngine update dispatcher. No DOTween or Animator dependency.

## Set up a transition

1. Search Add Component for **UIAnimMove**, **UIAnimRotate**, **UIAnimScale**, **UIAnimFade**, or **UIAnimReveal**. Combine different effects on one visual or across children.
2. Search for **UIAnimGroup** in Add Component. Assign effects to **Animations** manually, or click **Find UI Anims** to replace the list with enabled effects on the group GameObject and all its children, including inactive children. Rescanning removes disabled effects. Each effect has its own timing and easing.
3. Call the group's HideImmediately() then Show() to play an entrance. Call Hide() to play an exit. A single effect also supports these calls directly.

Move offsets use anchored UI units. Rotate uses signed local Z angles and shortest-path interpolation. **UIAnimScale** multiplies the resting X and Y scales independently. For Rotate or Scale, set **Pivot Offset** or enable **Edit Pivot in Scene** and drag the handle. The offset is relative to the RectTransform pivot in local UI units. A zero offset uses the RectTransform pivot. Fade writes CanvasGroup alpha.

In Edit Mode, use **Preview In** or **Preview Out** on an individual animation or on UIAnimGroup. The preview restores the original pose when it ends or when you click **Stop Preview**. New `UIAnimComponent` types inherit these controls.

Each effect Inspector groups its settings under **Entry**, **Exit**, and **Shared Settings**.

Add **UIAnimRadialSpread** to a **RadialMenuLayout** to animate its radius while keeping each button's size and bearing. **Hidden Radius Fraction** set to zero gathers buttons at the layout center. Set **Enter Stagger** and **Exit Stagger** to space their start times. Assign an optional **Center Visuals** CanvasGroup outside other animated opacity groups to fade the center after the last button settles. Add the effect to your **UIAnimGroup** to coordinate it with scale or fade.

Use **Presets** beside **Easing** to apply a curve, then edit it in Unity's curve editor. **Mirror Timing** flips the curve horizontally around time 0.5 and preserves key values. Effects that clamp progress, such as UIAnimReveal, clip values outside 0 to 1.

Add **UIAnimReveal** to a uGUI Image to wipe its opacity across the image. Set the direction and the width of the fading edge, then assign the component to the group. Standard Images use the reveal shader. Corner Warp and other reveal-compatible materials keep their shader and settings during the wipe. The original material returns when the image is fully revealed or reset. Unsupported custom materials keep their appearance and skip the wipe.

Enable **Override Exit Direction** to set where the edge travels on exit. By default, the exit retraces the entrance. Reversing a wipe mid-transition keeps the current edge in place so the image does not jump.

Add **UIAnimImprovedShadows** alongside **Improved Shadow**. Under **Entry** and **Exit**, click **Add Missing Layers** to copy the primary shadow and additional layers into that section. Edit each layer's color, offset, angle, and **Use Graphic Alpha**. Entry animates from those values to the authored shadows. Exit animates to its configured values. **Use Graphic Alpha** switches when eased progress reaches halfway. Layers pair by list order, and unconfigured layers keep their authored settings.

For a cascade, set each layer's **Delay** in seconds. It adds to the component's Entry or Exit delay. Each layer uses the component's duration and easing once it starts. The preview and group wait for the last layer to finish.

## Existing combined transitions

UIAnim animates one RectTransform's anchored position, local scale, and CanvasGroup alpha. Call `HideImmediately()` to prepare an entrance, `Show()` to enter, and `Hide()` to exit. Entrance and exit have independent offsets, duration, and delay. Hidden Alpha = 1 and Hidden Scale = 1 make a solid sliding wipe. Unscaled Time defaults to enabled so paused menus keep moving.

Rest pose is captured on first use, after layout/parenting. `ResetPose()` cancels and restores it, releasing the capture so the next use captures any deliberate layout changes. Disable also resets; re-enable does not resume automatically. `Stop()` freezes the current pose. A direct Show/Hide reversal starts from the current pose. Natural completion snaps to the exact target and invokes `Completed(UIAnim, bool shown)` once. Cancellation does not invoke completion.

Keep one writer per animated transform and CanvasGroup alpha. Put motion on a visual child under a stable layout root. The Debug / Show Gizmos toggle draws bounds and labeled offsets. `Advance(seconds)` supports deterministic Edit Mode previews; runtime scheduling is already supplied by UpdateManager, so do not also call Advance every frame.

`UIAnimGroup` coordinates explicit members, including each member's stagger delay. Assign an interaction CanvasGroup on a child content root, separate from UCanvasComponent's controller-owned group. Show/Hide gate that content until the entrance completes; hidden groups remain non-interactive. `Completed(bool shown)` signals aggregate completion. Duplicate members are ignored. The group cancels and unsubscribes when disabled.

Groups own their member playback. Use one group per animation. A member disabled during playback leaves the current transition. The group finishes after the remaining members finish, and the member can join again on the next transition once enabled. Stop the group before changing its composition. Components contain no persistent static state and remove dispatcher callbacks when playback ends or is cancelled.
