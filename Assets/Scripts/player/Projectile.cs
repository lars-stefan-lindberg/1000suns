using UnityEngine;
using System.Collections.Generic;
using DG.Tweening;
using FMODUnity;

public class Projectile : MonoBehaviour
{
    private const string EnemyTag = "Enemy";
    private const string PlayerTag = "Player";
    private const float DestroyDelay = 1f;
    private const float InvisibleAlpha = 0f;
    private const int LeftDirection = -1;
    private const float FacingRightImpactRotation = 180f;
    private const float FacingLeftImpactRotation = 0f;
    private const float NoDelay = 0f;
    private const float FullyChargedAlpha = 1f;
    private static readonly int DespawnTrigger = Animator.StringToHash("Despawn");

    public float power;
    [SerializeField] private float movingSpeed = 10f;
    public int deadZone = 4;

    [Header("Visuals")]
    [Tooltip("The sprite that travels with the projectile. Faces right; it's flipped when shot to the left.")]
    [SerializeField] private SpriteRenderer _spriteRenderer;
    [SerializeField] private float _spriteFadeInTime = 0.04f;
    [Tooltip("Fades the sprite out when the projectile stops, at the same time as the despawn animation starts.")]
    [SerializeField] private float _spriteFadeOutTime = 0.1f;
    [Tooltip("Optional. The clip of the sprite Animator's despawn state, played on impact or at max range. The projectile isn't destroyed before it has finished.")]
    [SerializeField] private AnimationClip _despawnClip;
    [Tooltip("Optional. Detached from the projectile when shot, so the ghosts stay where they were dropped.")]
    [SerializeField] private GhostTrailManager _ghostTrail;

    [Header("Impact")]
    [Tooltip("Spawned where the projectile hits anything except a player. Emits along its local +X, and is turned to face back towards Eli.")]
    [SerializeField] private ParticleSystem _surfaceImpactParticlesPrefab;
    [Tooltip("Optional. Colours the impact particles by what was hit: an ImpactSurface component on the hit object or its parents first, then the object's tag. Without it the particles keep the prefab's colours.")]
    [SerializeField] private ImpactColorPalette _impactColorPalette;
    [Tooltip("Played where the projectile hits a surface that isn't a Pullable or an enemy.")]
    [SerializeField] private EventReference _surfaceImpactSfx;

    private Rigidbody2D _rigidBody;
    private PolygonCollider2D _collider;
    private ParticleSystem _particles;
    private Animator _spriteAnimator;
    private bool _hasStopped = false;
    // The alpha the sprite is authored with in the prefab, which the fade-in ends at
    private float _spriteVisibleAlpha;
    public bool isPoweredUp = false;
    public int horizontalDirection { get; private set; }
    
    // Objects without one of these tags only stop the projectile when they have an ImpactSurface or IForcePushable component
    private static readonly HashSet<string> _collisionTags = new HashSet<string>
    {
        "Enemy", "Block", "Ground", "FloatingPlatform", 
        "Rock", "Roots", "Grass", "Wood", "TreeBranch", "BreakableWall",
        "UpwardsPropeller", "HorizontalPropeller", "DreamWorldSurface"
    };

    void Awake()
    {
        _rigidBody = GetComponent<Rigidbody2D>();
        _collider = GetComponent<PolygonCollider2D>();
        _particles = GetComponent<ParticleSystem>();

        if(_spriteRenderer != null) {
            _spriteVisibleAlpha = _spriteRenderer.color.a;
            _spriteAnimator = _spriteRenderer.GetComponent<Animator>();
        }
        SetSpriteAlpha(InvisibleAlpha);

        WarnIfColliderCanTunnel();
        
        float maxTravelTime = deadZone / movingSpeed;
        Invoke(nameof(StopAndDestroy), maxTravelTime);
    }

    /// <summary>
    /// Moves the projectile vertically so the bottom of its sprite is gapPixels sprite pixels above groundY. Call before Shoot.
    /// </summary>
    public void PlaceAboveGround(float groundY, int gapPixels)
    {
        if(_spriteRenderer == null || _spriteRenderer.sprite == null)
            return;

        Sprite sprite = _spriteRenderer.sprite;
        Transform spriteTransform = _spriteRenderer.transform;
        float spriteBottomY = spriteTransform.position.y + sprite.bounds.min.y * spriteTransform.lossyScale.y;
        float gap = gapPixels / sprite.pixelsPerUnit * spriteTransform.lossyScale.y;

        Vector3 position = transform.position;
        position.y += groundY + gap - spriteBottomY;
        transform.position = position;
    }

    // Triggers get no continuous collision detection, so a collider thinner than the distance moved per
    // physics step can skip over thin colliders between two steps
    private void WarnIfColliderCanTunnel()
    {
        Vector2[] points = _collider.points;
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        foreach(Vector2 point in points) {
            minX = Mathf.Min(minX, point.x);
            maxX = Mathf.Max(maxX, point.x);
        }

        float colliderDepth = (maxX - minX) * Mathf.Abs(transform.lossyScale.x);
        float distancePerStep = movingSpeed * Time.fixedDeltaTime;
        if(colliderDepth < distancePerStep)
            Debug.LogWarning($"Projectile collider is {colliderDepth:F2} units deep but moves {distancePerStep:F2} units per physics step, so it can miss thin colliders. Make the collider deeper or lower the speed.", this);
    }

    /// <summary>
    /// Fires the projectile horizontally. -1 shoots left, 1 shoots right.
    /// A fully charged projectile fades its sprite in to full alpha, otherwise to the alpha set on the sprite in the prefab.
    /// </summary>
    public void Shoot(int horizontalDirection, float power, bool isPoweredUp, bool isFullyCharged)
    {
        this.power = power;
        this.isPoweredUp = isPoweredUp;
        this.horizontalDirection = horizontalDirection;

        if(horizontalDirection == LeftDirection)
            FaceLeft();

        _rigidBody.velocity = new Vector2(movingSpeed * horizontalDirection, 0);

        float targetAlpha = isFullyCharged ? FullyChargedAlpha : _spriteVisibleAlpha;
        FadeSprite(targetAlpha, _spriteFadeInTime, NoDelay);
        StartGhostTrail();
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if(_hasStopped)
            return;

        // A block's wide trigger only detects nearby objects; the projectile should stop on its solid collider
        if(IsBlockTrigger(collision))
            return;

        Transform collisionTransform = collision.transform;
        ImpactSurface impactSurface = collision.GetComponentInParent<ImpactSurface>();
        IForcePushable forcePushable = collision.GetComponentInParent<IForcePushable>();
        
        if(_collisionTags.Contains(collisionTransform.tag) || impactSurface != null || forcePushable != null) {
            HandleImpact(collision, impactSurface);
            forcePushable?.OnForcePushed(this);
            StopAndDestroy();
        }
        else if(collisionTransform.CompareTag(PlayerTag)) {
            if(PlayerManager.obj.GetPlayerTypeFromCollider(collision) != PlayerManager.PlayerType.HUMAN) {
                StopAndDestroy();
            }
        }
    }

    private void HandleImpact(Collider2D collision, ImpactSurface impactSurface)
    {
        Vector2 impactPoint = collision.ClosestPoint(transform.position);
        bool isEnemy = collision.CompareTag(EnemyTag);
        Pullable pullable = FindPullable(collision);

        if(pullable != null)
            pullable.PlayGrabbedSfx();
        else if(!isEnemy)
            PlaySurfaceImpactSfx(impactPoint);

        Block block = collision.GetComponentInParent<Block>();
        if(block != null)
            block.PushFromProjectile(this);

        FloatyPlatform floatyPlatform = collision.GetComponentInParent<FloatyPlatform>();
        if(floatyPlatform != null)
            floatyPlatform.PushFromProjectile(this);

        SpawnImpactParticles(impactPoint, collision, impactSurface);
    }

    // The Pullable can sit on a sibling collider of the hit one (e.g. a floating platform's trigger on the root and
    // the Pullable on its SolidCollider child), so fall back to searching everything under the attached Rigidbody2D
    private static Pullable FindPullable(Collider2D collision)
    {
        Pullable pullable = collision.GetComponentInParent<Pullable>();
        if(pullable == null && collision.attachedRigidbody != null)
            pullable = collision.attachedRigidbody.GetComponentInChildren<Pullable>();
        return pullable;
    }

    private static bool IsBlockTrigger(Collider2D collision)
    {
        return collision.isTrigger
            && collision.attachedRigidbody != null
            && collision.attachedRigidbody.TryGetComponent(out Block _);
    }

    private void PlaySurfaceImpactSfx(Vector2 impactPoint)
    {
        if(_surfaceImpactSfx.IsNull)
            return;

        SoundFXManager.obj.PlayAtPosition(_surfaceImpactSfx, impactPoint);
    }

    private void SpawnImpactParticles(Vector2 impactPoint, Collider2D collision, ImpactSurface impactSurface)
    {
        if(_surfaceImpactParticlesPrefab == null)
            return;

        // Emits along local +X, so turn it to face back towards Eli
        float rotationZ = horizontalDirection == LeftDirection ? FacingLeftImpactRotation : FacingRightImpactRotation;
        ParticleSystem impactParticles = Instantiate(_surfaceImpactParticlesPrefab, impactPoint, Quaternion.Euler(0, 0, rotationZ));

        ParticleSystem.MainModule main = impactParticles.main;
        if(TryGetImpactColors(collision, impactSurface, out Color colorA, out Color colorB))
            main.startColor = new ParticleSystem.MinMaxGradient(colorA, colorB);

        impactParticles.Play();
        Destroy(impactParticles.gameObject, main.duration + main.startLifetime.constantMax);
    }

    // An ImpactSurface's custom colours win, then its category, then the hit object's tag
    private bool TryGetImpactColors(Collider2D collision, ImpactSurface impactSurface, out Color colorA, out Color colorB)
    {
        if(impactSurface != null && impactSurface.TryGetCustomColors(out colorA, out colorB))
            return true;

        if(_impactColorPalette == null) {
            colorA = colorB = default;
            return false;
        }

        ImpactSurfaceCategory category = impactSurface != null
            ? impactSurface.Category
            : ImpactSurfaceCategories.FromTag(collision.tag);
        return _impactColorPalette.TryGetColors(category, out colorA, out colorB);
    }

    private void FaceLeft()
    {
        if(_spriteRenderer != null)
            _spriteRenderer.flipX = true;

        // The collider is authored for a right-facing sprite, so mirror it
        Vector2[] points = _collider.points;
        for (int i = 0; i < points.Length; i++)
            points[i].x = -points[i].x;
        _collider.points = points;
    }

    private void StartGhostTrail()
    {
        if(_ghostTrail == null)
            return;

        _ghostTrail.transform.SetParent(null, true);
        _ghostTrail.ShowGhosts();
        Destroy(_ghostTrail.gameObject, _ghostTrail.TotalDuration);
    }

    private void FadeSprite(float alpha, float duration, float delay)
    {
        if(_spriteRenderer == null)
            return;

        _spriteRenderer.DOKill();
        _spriteRenderer.DOFade(alpha, duration).SetDelay(delay);
    }

    // Plays the despawn animation if there is one, and returns how long it takes
    private float PlayDespawnAnimation()
    {
        if(_spriteAnimator == null || _despawnClip == null)
            return NoDelay;

        _spriteAnimator.SetTrigger(DespawnTrigger);
        return _despawnClip.length;
    }

    private void SetSpriteAlpha(float alpha)
    {
        if(_spriteRenderer == null)
            return;

        Color color = _spriteRenderer.color;
        color.a = alpha;
        _spriteRenderer.color = color;
    }

    private void StopAndDestroy() {
        if(_hasStopped)
            return;

        _hasStopped = true;
        CancelInvoke(nameof(StopAndDestroy));
        _rigidBody.velocity = Vector3.zero;
        _collider.enabled = false;
        _particles.Stop();
        // Ghosts placed after stopping would pile up on the stopped projectile, e.g. when hitting something close by
        if(_ghostTrail != null)
            _ghostTrail.StopPlacingGhosts();
        // The fade-out runs alongside the despawn animation; the projectile lives until both have finished
        float despawnDuration = PlayDespawnAnimation();
        FadeSprite(InvisibleAlpha, _spriteFadeOutTime, NoDelay);
        float visualsDuration = Mathf.Max(despawnDuration, _spriteFadeOutTime);
        Destroy(gameObject, Mathf.Max(DestroyDelay, visualsDuration));
    }

    private void OnDestroy()
    {
        if(_spriteRenderer != null)
            _spriteRenderer.DOKill();
    }
}
