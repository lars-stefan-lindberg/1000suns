using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Short lived tentacle shot out by CaveBossFight towards a fixed point:
// poke out (straight) -> telegraph (wiggle, flashes right before the lunge) -> straighten -> lunge (straight) -> hold (wiggle) -> retract (wiggle) -> despawn.
// The lunge overshoots the target point by Lunge Overshoot, but stops early when it hits the player or the orb in play.
// Put it on the prefab root together with a CaveBossTentacleChain (Start Collapsed on, Auto Length on)
// and a trigger EdgeCollider2D + KillTrigger for the hazard.
// Eli's force push hitting the hazard aborts the attack and pulls the tentacle back at Pushed Retract Speed.
public class CaveBossAttackTentacle : MonoBehaviour, IForcePushable
{
    private const string PlayerTag = "Player";
    // Sprite Shaders Ultimate "Strong Tint" color, which decides the flash color
    private static readonly int StrongTintColorId = Shader.PropertyToID("_StrongTintTint");

    [SerializeField] private CaveBossTentacleChain _chain;

    [Header("Telegraph")]
    [Tooltip("How far the tip pokes out towards the target before the lunge.")]
    [SerializeField] private float _telegraphDistance = 1f;
    [SerializeField] private float _pokeSpeed = 4f;
    [SerializeField] private float _telegraphDuration = 0.6f;
    [SerializeField, Range(0f, 1f)] private float _telegraphWiggle = 0.4f;
    [Tooltip("Time to fade the wiggle out before the lunge.")]
    [SerializeField, Min(0f)] private float _straightenDuration = 0.1f;

    [Header("Telegraph Flash")]
    [Tooltip("Material the tentacle flashes to right before the lunge (same as the boss hit flash). Leave empty for no flash.")]
    [SerializeField] private Material _flashMaterial;
    [Tooltip("Flash color, applied to the flash material's Strong Tint. Only affects this tentacle, not the boss hit flash.")]
    [SerializeField, ColorUsage(true, true)] private Color _flashColor = new Color(1f, 0.25f, 0.2f, 1f);
    [SerializeField, Min(1)] private int _flashCount = 4;
    [Tooltip("Seconds per flash on and per flash off. The flashing ends exactly when the lunge starts.")]
    [SerializeField, Min(0.01f)] private float _flashDuration = 0.05f;

    [Header("Lunge")]
    [SerializeField] private float _lungeSpeed = 25f;
    [Tooltip("How far (world units) the lunge continues horizontally past the target's position at launch. " +
             "The lunge stops earlier if it hits the player or an orb.")]
    [SerializeField, Min(0f)] private float _lungeOvershoot = 2f;

    [Header("Hold & Retract")]
    [SerializeField] private float _holdDuration = 0.3f;
    [SerializeField, Range(0f, 1f)] private float _holdWiggle = 0.6f;
    [SerializeField] private float _retractSpeed = 10f;

    [Header("Force Push")]
    [Tooltip("Speed the tentacle pulls back at when hit by Eli's force push.")]
    [SerializeField, Min(0.1f)] private float _pushedRetractSpeed = 20f;

    [Tooltip("Time to fade the wiggle in.")]
    [SerializeField, Min(0f)] private float _wiggleFadeDuration = 0.15f;

    private readonly List<Collider2D> _hazardOverlaps = new List<Collider2D>();
    // Accepts every layer, depth and trigger so the player is found regardless of its collider setup
    private readonly ContactFilter2D _unfilteredContacts = new ContactFilter2D().NoFilter();
    private Coroutine _routine;
    private Coroutine _flashRoutine;
    private Material _flashMaterialInstance; // Copy of Flash Material tinted with Flash Color
    private bool _isRetracting;
    private bool _hasHitOrb;

    void OnEnable() {
        CaveBossOrb.HitByTentacle += OnOrbHitByTentacle;
    }

    void OnDisable() {
        CaveBossOrb.HitByTentacle -= OnOrbHitByTentacle;
    }

    void OnDestroy() {
        if (_flashMaterialInstance != null) Destroy(_flashMaterialInstance);
    }

    /// <summary>
    /// Starts the attack towards the given point. The lunge keeps the target's height and, if overshoot is on,
    /// continues Lunge Overshoot past it horizontally. It stops early if the player or an orb is hit first.
    /// </summary>
    public void Launch(Vector2 target, bool overshoot = true) {
        _chain.SetWiggle(0f, 0f);
        _routine = StartCoroutine(Attack(target, overshoot ? _lungeOvershoot : 0f));
    }

    /// <summary>Aborts the attack and pulls back from wherever the tip is, then despawns.</summary>
    public void Retract() {
        RetractAt(_retractSpeed);
    }

    /// <summary>Hit by Eli's force push: aborts the attack and pulls back fast, then despawns.</summary>
    public void OnForcePushed(Projectile projectile) {
        RetractAt(_pushedRetractSpeed);
    }

    private void RetractAt(float speed) {
        if (_isRetracting) return;
        if (_routine != null) StopCoroutine(_routine);
        StopFlash();
        _routine = StartCoroutine(RetractAndDespawn(speed));
    }

    private IEnumerator Attack(Vector2 target, float overshootDistance) {
        Vector2 root = transform.position;
        Vector2 toTarget = target - root;
        Vector2 poke = root + Vector2.ClampMagnitude(toTarget, _telegraphDistance);
        float lungeDirection = Mathf.Sign(toTarget.x);
        Vector2 lungeEnd = new Vector2(target.x + lungeDirection * overshootDistance, target.y);

        yield return MoveTip(poke, _pokeSpeed);
        if (_flashMaterial != null)
            _flashRoutine = StartCoroutine(FlashBeforeLunge(_telegraphDuration + _straightenDuration));
        _chain.SetWiggle(_telegraphWiggle, _wiggleFadeDuration);
        yield return new WaitForSeconds(_telegraphDuration);
        _chain.SetWiggle(0f, _straightenDuration);
        yield return new WaitForSeconds(_straightenDuration);

        yield return Lunge(lungeEnd);
        _chain.SetWiggle(_holdWiggle, _wiggleFadeDuration);
        yield return new WaitForSeconds(_holdDuration);

        yield return RetractAndDespawn(_retractSpeed);
    }

    // Flashes Flash Count times so the last flash-off ends when timeUntilLunge has passed.
    // Starts right away if the flashing is longer than the time left.
    private IEnumerator FlashBeforeLunge(float timeUntilLunge) {
        float totalFlashTime = _flashCount * 2f * _flashDuration;
        float delay = timeUntilLunge - totalFlashTime;
        if (delay > 0f) yield return new WaitForSeconds(delay);

        Material flash = GetTintedFlashMaterial();
        for (int i = 0; i < _flashCount; i++) {
            _chain.SetFlash(flash);
            yield return new WaitForSeconds(_flashDuration);
            _chain.SetFlash(null);
            yield return new WaitForSeconds(_flashDuration);
        }
        _flashRoutine = null;
    }

    // Creates the tinted copy on first use and refreshes the color, so Flash Color can be tweaked in Play Mode
    private Material GetTintedFlashMaterial() {
        if (_flashMaterialInstance == null) _flashMaterialInstance = new Material(_flashMaterial);
        _flashMaterialInstance.SetColor(StrongTintColorId, _flashColor);
        return _flashMaterialInstance;
    }

    private void StopFlash() {
        if (_flashRoutine == null) return;
        StopCoroutine(_flashRoutine);
        _flashRoutine = null;
        _chain.SetFlash(null);
    }

    private IEnumerator RetractAndDespawn(float speed) {
        _isRetracting = true;
        _chain.SetWiggle(_holdWiggle, _wiggleFadeDuration);
        yield return MoveTip(transform.position, speed);
        Destroy(gameObject);
    }

    // Moves the tip to the lunge end, stopping where it is as soon as the player or an orb is hit
    private IEnumerator Lunge(Vector2 lungeEnd) {
        Vector2 tip = _chain.TipPosition;
        while (tip != lungeEnd && !HasHitTarget()) {
            tip = Vector2.MoveTowards(tip, lungeEnd, _lungeSpeed * Time.deltaTime);
            _chain.SetTip(tip);
            yield return null;
        }
    }

    private IEnumerator MoveTip(Vector2 destination, float speed) {
        Vector2 tip = _chain.TipPosition;
        while (tip != destination) {
            tip = Vector2.MoveTowards(tip, destination, speed * Time.deltaTime);
            _chain.SetTip(tip);
            yield return null;
        }
    }

    // The orb disables its colliders the moment it's hit, so orb hits are reported by CaveBossOrb.HitByTentacle
    // instead of being found through overlaps. The player is found by overlapping the hazard collider.
    private bool HasHitTarget() {
        if (_hasHitOrb) return true;

        EdgeCollider2D hazard = _chain.hazardCollider;
        if (hazard == null || !hazard.enabled) return false;

        hazard.OverlapCollider(_unfilteredContacts, _hazardOverlaps);
        foreach (Collider2D overlap in _hazardOverlaps)
            if (overlap.CompareTag(PlayerTag)) return true;
        return false;
    }

    private void OnOrbHitByTentacle(Collider2D hazard) {
        if (hazard == _chain.hazardCollider) _hasHitOrb = true;
    }
}
