# Physics grab

`UnscriptedEngine.PhysicsGrab` holds a Rigidbody in front of a viewer, like a gravity gun. It has no input, networking or item dependencies.

## 🛠️ How to use it

```csharp
private readonly PhysicsGrabHold hold = new PhysicsGrabHold();
[SerializeField]
[Tooltip("How the held body follows the hold point.")]
private PhysicsGrabSettings settings = PhysicsGrabSettings.Default;

private void Grab(Rigidbody body, RaycastHit hit, Ray ray)
{
    Vector3 bodyPoint = PhysicsGrabHold.ToBodySpace(body, hit.point);
    hold.Begin(body, bodyPoint, hit.distance, ray.origin, ray.direction);
}

private void FixedUpdate()
{
    if (!hold.IsHolding) return;
    hold.SetView(viewTransform.position, viewTransform.forward);
    hold.Step(Time.fixedDeltaTime, settings);
}

private void OnDisable() => hold.End();
```

- `Begin` fails when the hold is busy, another hold owns the body (`PhysicsGrabHold.IsHeld`), or input is not finite.
- `SetDistance(value, min, max)` moves the hold point along the view, for example from scroll input.
- `End` restores gravity and keeps the current velocity, so a moving release throws the body.
- `PhysicsGrabToggles.Apply(body, toggle)` flips kinematic, `FreezePosition` or `FreezeRotation` and returns the new state. These states stay after release.

## ⚙️ How it works

A dynamic body is given a velocity of `(holdPoint − grabPoint) × FollowStrength`, capped at `MaxSpeed`. Because this sets velocity rather than force, any mass stays stable. Rotation follows the viewer's yaw at the offset it had when grabbed. Looking straight up or down keeps the last yaw. Kinematic bodies are moved with `MovePosition`/`MoveRotation`. Locked axes are skipped, because constraints do not limit those calls.

## ⚠️ Limitations

Call `Step` only on the peer that simulates the body. The owner must call `End` on teardown; the static held-body registry resets on play-mode start for disabled domain reload. The sandbox Physics Wand (`Assets/Prototypes/Default/Experiments/Gameplay/PhysicsWand`) adds targeting, exemption and server-authoritative networking.
