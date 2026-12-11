using UnityEngine;

public class ProjectileManager : MonoBehaviour
{
    public static ProjectileManager obj;
    public GameObject projectile;

    private void Awake()
    {
        obj = this;
    }

    private void OnDestroy()
    {
        obj = null;
    }

    /// <summary>
    /// Spawns and fires a projectile. groundSpawnLocation.y is the ground level; the projectile's sprite is placed groundGapPixels above it.
    /// A fully charged projectile's sprite is shown at full alpha.
    /// </summary>
    public void ShootProjectile(Vector3 groundSpawnLocation, int groundGapPixels, int horizontalDirection, float power, bool isPoweredUp, bool isFullyCharged)
    {
        GameObject projectilePrefab = Instantiate(this.projectile, groundSpawnLocation, transform.rotation);
        Projectile projectileComponent = projectilePrefab.GetComponent<Projectile>();
        projectileComponent.PlaceAboveGround(groundSpawnLocation.y, groundGapPixels);
        projectileComponent.Shoot(horizontalDirection, power, isPoweredUp, isFullyCharged);
    }
}
