// Implemented by objects that react to Eli's force push projectile.
// The projectile finds it with GetComponentInParent on the collider it hits, stops there and calls OnForcePushed.
public interface IForcePushable
{
    /// <summary>Called once when a force push projectile hits one of this object's colliders.</summary>
    void OnForcePushed(Projectile projectile);
}
