using UnityEngine;

/// <summary>
/// Keeps a player from sinking through a one-way platform (PlatformEffector2D) that it landed on after a jump that barely reached it.
///
/// Why this happens: the effector decides whether a contact passes through when the contact begins, and keeps that decision
/// until the colliders separate by more than their contact offsets. When a jump peaks with the feet just above the top, the
/// contact that began from below never ends. The ground cast still registers a landing, but physics doesn't hold the player up,
/// so the Rigidbody2D's own gravity sinks it into the platform. Once it overlaps, the ground cast misses and the player drops.
///
/// The fix: on landing, lift the player just clear of the contact range. The stale contact ends, and the next one forms from
/// above, so the effector treats it as solid.
/// </summary>
public static class OneWayPlatformLanding
{
    public static void LiftClearOfStaleContact(Rigidbody2D body, Collider2D playerCollider, Collider2D ground)
    {
        if (body == null || ground == null || !ground.usedByEffector)
            return;

        PlatformEffector2D effector = ground.GetComponent<PlatformEffector2D>();
        if (effector == null || !effector.enabled || !effector.useOneWay)
            return;

        //A contact exists while the gap is within both colliders' contact offsets, so clear a bit more than twice the offset
        float clearance = Physics2D.defaultContactOffset * 3f;
        float lift = ground.bounds.max.y + clearance - playerCollider.bounds.min.y;
        if (lift > 0f)
            body.position += Vector2.up * lift;
    }
}
