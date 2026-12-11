using System.Collections;
using UnityEngine;

// Scene placed tentacle that protects the boss during a fight stage.
// Grows out straight to its target, then idles with a wiggle that eases in. Retracts (still wiggling) when its stage is cleared
// (unless it's also assigned to the next stage) and on the final hit.
// Eli's force push hitting the hazard pulls it back for Pushed Regrow Delay seconds, then it grows out again.
// Put it on an object with a CaveBossTentacleChain (Start Collapsed on, Auto Length on)
// and a trigger EdgeCollider2D + KillTrigger for the hazard. The hazard collider must be on this object or a child of it,
// so the force push projectile finds this component.
public class CaveBossGuardTentacle : MonoBehaviour, IForcePushable
{
    private const float DefaultWiggleEaseInDuration = 1.5f;

    [SerializeField] private CaveBossTentacleChain _chain;
    [SerializeField] private Transform _target;
    [SerializeField] private float _growSpeed = 6f;
    [SerializeField] private float _retractSpeed = 8f;
    [SerializeField, Range(0f, 1f)] private float _idleWiggle = 1f;
    [Tooltip("Seconds the wiggle eases in (smooth start and end) once the tentacle has grown out.")]
    [SerializeField, Min(0f)] private float _wiggleEaseInDuration = DefaultWiggleEaseInDuration;

    [Header("Force Push")]
    [Tooltip("Speed the tentacle pulls back at when hit by Eli's force push.")]
    [SerializeField, Min(0.1f)] private float _pushedRetractSpeed = 16f;
    [Tooltip("Seconds the tentacle stays pulled back after a force push before it grows out again.")]
    [SerializeField, Min(0f)] private float _pushedRegrowDelay = 3f;

    private Coroutine _routine;
    private bool _isActive;
    // True from the force push until the tentacle starts growing out again; further pushes are ignored meanwhile
    private bool _isPushedBack;

    /// <summary>Grows the tentacle out to its target. Does nothing if it's already active.</summary>
    public void Activate() {
        if (_isActive) return;
        _isActive = true;
        Restart(Grow());
    }

    /// <summary>Pulls the tentacle back to its root, still wiggling. Does nothing if it isn't active.</summary>
    public void Retract() {
        if (!_isActive) return;
        _isActive = false;
        _isPushedBack = false;
        Restart(Shrink());
    }

    /// <summary>Hit by Eli's force push: pulls back fast, waits, then grows out again if still active.</summary>
    public void OnForcePushed(Projectile projectile) {
        if (!_isActive || _isPushedBack) return;
        Restart(RetreatFromPush());
    }

    private void Restart(IEnumerator routine) {
        if (_routine != null) StopCoroutine(_routine);
        _routine = StartCoroutine(routine);
    }

    private IEnumerator Grow() {
        _chain.SetWiggle(0f, 0f);
        yield return MoveTip(_target.position, _growSpeed);
        _chain.SetWiggle(_idleWiggle, _wiggleEaseInDuration, true);
    }

    // Pulls back right away, keeping the current wiggle (it's invisible once fully retracted, and Grow straightens it again)
    private IEnumerator Shrink() {
        yield return MoveTip(transform.position, _retractSpeed);
    }

    // Pulls back right away (keeping the wiggle so it looks like a recoil), then regrows
    private IEnumerator RetreatFromPush() {
        _isPushedBack = true;
        yield return MoveTip(transform.position, _pushedRetractSpeed);
        yield return new WaitForSeconds(_pushedRegrowDelay);
        _isPushedBack = false;
        yield return Grow();
    }

    private IEnumerator MoveTip(Vector2 destination, float speed) {
        Vector2 tip = _chain.TipPosition;
        while (tip != destination) {
            tip = Vector2.MoveTowards(tip, destination, speed * Time.deltaTime);
            _chain.SetTip(tip);
            yield return null;
        }
    }
}
