using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Lifts a player collider over "micro ledges": tiny height differences between neighboring colliders (blocks in a row,
/// tiles, platforms) that are invisible on screen but stop horizontal movement.
///
/// Why these happen even when objects line up: every Box2D collider has a skin of Physics2D.defaultContactOffset around it,
/// and the player sinks slightly into the ground under gravity. When the player's box reaches the next collider, the
/// solver may pick the side face as the contact normal and block the player, even if the next collider's top is level
/// with, or slightly below, the one the player stands on. So a ledge has to be detected from somewhat below the
/// collider's bottom, and the player has to be lifted clear of the skin, not just above the geometry.
///
/// Detection uses two sources:
/// - A thin box cast in the movement direction, covering the band around the feet (predicts the next ledge).
/// - The collider's current contacts (catches the case where the player already overlaps the ledge, which casts ignore).
/// For a candidate, a downward ray just past the edge measures the exact top, and the lift is only done if the player fits there.
/// All queries ignore triggers (the project has queriesHitTriggers on).
///
/// With LogWhenStuck on, a detailed report is logged when the player keeps pushing in a direction without moving.
/// </summary>
public static class MicroLedgeStepper
{
    //Highest lip that is stepped over. Keep below one pixel (0.125 at 8 PPU) so real steps are not climbed automatically
    public const float MaxStepHeight = 0.07f;
    //Logs a report when the player is stuck while pushing in a direction. For tracking down remaining micro ledge cases
    public static bool LogWhenStuck = false;

    //How far a horizontal contact normal has to dominate for a hit to count as a ledge face
    private const float MinHorizontalNormal = 0.7f;
    //How far past the ledge edge the downward ray measures the top
    private const float TopProbeInset = 0.02f;
    //How far the forward cast starts behind the front edge, to catch ledges that are already slightly overlapped
    private const float CastStartInset = 0.03f;
    private const float CastBandWidth = 0.02f;
    private const float ExtraLookAhead = 0.03f;
    private const float LiftMargin = 0.002f;

    //Stuck detection for the log
    private const float StuckMinSpeed = 0.5f;
    private const float StuckMaxMove = 0.002f;
    private const int StuckFramesBeforeLog = 4;

    //Both colliders' skins: a lip this far below the feet can still block
    private static float Skin => 2f * Physics2D.defaultContactOffset;

    private static readonly RaycastHit2D[] _castHits = new RaycastHit2D[8];
    private static readonly RaycastHit2D[] _probeHits = new RaycastHit2D[8];
    private static readonly Collider2D[] _overlaps = new Collider2D[8];
    private static readonly ContactPoint2D[] _contacts = new ContactPoint2D[16];

    private class StuckState
    {
        public Vector2 lastPosition;
        public int stuckFrames;
        public bool logged;
    }
    private static readonly Dictionary<Rigidbody2D, StuckState> _stuckStates = new Dictionary<Rigidbody2D, StuckState>();

    /// <summary>
    /// Lifts the body over a micro ledge in front of the collider, if there is one.
    /// </summary>
    /// <param name="direction">Movement direction. Only the sign is used.</param>
    /// <param name="horizontalSpeed">Current horizontal speed, used to look ahead one physics step.</param>
    /// <returns>True if the body was lifted.</returns>
    public static bool TryStepUp(Rigidbody2D body, BoxCollider2D collider, float direction, float horizontalSpeed, LayerMask groundMask)
    {
        if (body == null || collider == null || !collider.enabled)
            return false;

        StringBuilder log = LogWhenStuck ? UpdateStuckState(body, direction, horizontalSpeed) : null;

        if (direction == 0)
            return false;

        float dir = Mathf.Sign(direction);
        Bounds bounds = collider.bounds;
        float bottom = bounds.min.y;
        float front = dir > 0 ? bounds.max.x : bounds.min.x;

        bool cachedStartInColliders = Physics2D.queriesStartInColliders;
        Physics2D.queriesStartInColliders = false;
        ContactFilter2D filter = SolidFilter(groundMask);

        if (log != null) {
            log.AppendLine($"[MicroLedge] {body.name} stuck moving {(dir > 0 ? "right" : "left")}, speed {horizontalSpeed:F2}, " +
                $"body {body.position.x:F4},{body.position.y:F4}, bodyType {body.bodyType}, vel {body.velocity.x:F3},{body.velocity.y:F3}");
            log.AppendLine($"  collider bottom {bottom:F4}, front {front:F4}, size {bounds.size.x:F4}x{bounds.size.y:F4}, contactOffset {Physics2D.defaultContactOffset}");
            LogSupport(log, body, bounds, filter);
        }

        float bestTop = float.NegativeInfinity;

        //1. Predict: cast a thin band around the feet forward
        float bandBottom = bottom - Skin;
        float bandTop = bottom + MaxStepHeight;
        Vector2 castOrigin = new Vector2(front - dir * (CastStartInset + CastBandWidth / 2f), (bandBottom + bandTop) / 2f);
        Vector2 castSize = new Vector2(CastBandWidth, bandTop - bandBottom);
        float castDistance = CastStartInset + Mathf.Abs(horizontalSpeed) * Time.fixedDeltaTime + Skin + ExtraLookAhead;
        int hitCount = Physics2D.BoxCast(castOrigin, castSize, 0, new Vector2(dir, 0), filter, _castHits, castDistance);
        log?.AppendLine($"  sweep: {hitCount} hit(s), band y {bandBottom:F4}..{bandTop:F4}, distance {castDistance:F3}");
        for (int i = 0; i < hitCount; i++) {
            RaycastHit2D hit = _castHits[i];
            log?.AppendLine($"    sweep hit {Describe(hit.collider)} point {hit.point.x:F4},{hit.point.y:F4} normal {hit.normal.x:F2},{hit.normal.y:F2} distance {hit.distance:F4}");
            if (IsOwn(hit.collider, body))
                continue;
            if (hit.distance <= 0 || Mathf.Abs(hit.normal.x) < MinHorizontalNormal) {
                log?.AppendLine("      skipped (starts overlapped or not a side face)");
                continue;
            }
            ConsiderLedge(body, hit.point.x, dir, bottom, filter, ref bestTop, log);
        }

        //2. React: contacts from the last physics step that block horizontally near the feet
        int contactCount = collider.GetContacts(_contacts);
        log?.AppendLine($"  contacts: {contactCount}");
        for (int i = 0; i < contactCount; i++) {
            ContactPoint2D contact = _contacts[i];
            Collider2D other = contact.collider == collider ? contact.otherCollider : contact.collider;
            log?.AppendLine($"    contact {Describe(other)} point {contact.point.x:F4},{contact.point.y:F4} normal {contact.normal.x:F2},{contact.normal.y:F2} separation {contact.separation:F4}" +
                (other != null ? $" otherTop {other.bounds.max.y:F4} (feet {other.bounds.max.y - bottom:+0.0000;-0.0000})" : ""));
            if (other == null || other.isTrigger || IsOwn(other, body) || (groundMask.value & (1 << other.gameObject.layer)) == 0)
                continue;
            if (Mathf.Abs(contact.normal.x) < MinHorizontalNormal)
                continue;
            //Must be at the leading edge, at foot height
            if (Mathf.Abs(contact.point.x - front) > Skin + CastStartInset) {
                log?.AppendLine("      skipped (not at the leading edge)");
                continue;
            }
            if (contact.point.y > bandTop || contact.point.y < bandBottom - Skin) {
                log?.AppendLine("      skipped (not at foot height)");
                continue;
            }
            ConsiderLedge(body, contact.point.x, dir, bottom, filter, ref bestTop, log);
        }

        bool lifted = false;
        if (!float.IsNegativeInfinity(bestTop)) {
            //Put the feet just outside both skins above the ledge top, so the solver can only push up from there
            float lift = bestTop + Skin + LiftMargin - bottom;
            if (lift <= 0) {
                log?.AppendLine($"  no lift: feet already clear of top {bestTop:F4} (lift would be {lift:F4})");
            } else if (lift > MaxStepHeight + Skin + LiftMargin) {
                log?.AppendLine($"  no lift: {lift:F4} is above the max step");
            } else {
                Collider2D blocker = FindBlocker(body, bounds, dir, lift, filter);
                if (blocker != null) {
                    log?.AppendLine($"  no lift: lifted collider would overlap {Describe(blocker)}");
                } else {
                    body.position += Vector2.up * lift;
                    if (body.velocity.y < 0)
                        body.velocity = new Vector2(body.velocity.x, 0);
                    lifted = true;
                    log?.AppendLine($"  LIFTED by {lift:F4} to clear top {bestTop:F4}");
                }
            }
        } else {
            log?.AppendLine("  no ledge top found");
        }

        Physics2D.queriesStartInColliders = cachedStartInColliders;
        if (log != null)
            Debug.LogWarning(log.ToString(), body);
        return lifted;
    }

    private static ContactFilter2D SolidFilter(LayerMask groundMask)
    {
        ContactFilter2D filter = new ContactFilter2D();
        filter.SetLayerMask(groundMask);
        filter.useTriggers = false;
        return filter;
    }

    //Measures the top of whatever is just past the ledge edge. Ignores it if the top is not within step height
    private static void ConsiderLedge(Rigidbody2D body, float edgeX, float dir, float bottom, ContactFilter2D filter, ref float bestTop, StringBuilder log)
    {
        float probeStartY = bottom + MaxStepHeight + 0.01f;
        Vector2 probeOrigin = new Vector2(edgeX + dir * TopProbeInset, probeStartY);
        //If the probe starts inside something (a wall), that collider is ignored and the probe finds no valid top below
        int count = Physics2D.Raycast(probeOrigin, Vector2.down, filter, _probeHits, MaxStepHeight + 0.01f + Skin * 2f);
        if (!TryGetNearest(_probeHits, count, body, out RaycastHit2D top)) {
            log?.AppendLine($"      top probe at x {probeOrigin.x:F4}: nothing");
            return;
        }
        log?.AppendLine($"      top probe at x {probeOrigin.x:F4}: {Describe(top.collider)} top {top.point.y:F4} (feet {top.point.y - bottom:+0.0000;-0.0000}) normal {top.normal.x:F2},{top.normal.y:F2}");
        if (top.distance <= 0 || top.normal.y < MinHorizontalNormal)
            return;
        if (top.point.y > bottom + MaxStepHeight || top.point.y < bottom - Skin)
            return;
        bestTop = Mathf.Max(bestTop, top.point.y);
    }

    //Returns a solid collider the body would overlap when lifted and nudged slightly forward, or null if it fits
    private static Collider2D FindBlocker(Rigidbody2D body, Bounds bounds, float dir, float lift, ContactFilter2D filter)
    {
        Vector2 center = (Vector2)bounds.center + new Vector2(dir * TopProbeInset, lift);
        Vector2 size = new Vector2(bounds.size.x - 0.01f, bounds.size.y - 0.01f);
        //Overlap queries always include colliders they start in, so the player's own colliders have to be skipped here
        int count = Physics2D.OverlapBox(center, size, 0, filter, _overlaps);
        for (int i = 0; i < count; i++)
            if (!IsOwn(_overlaps[i], body))
                return _overlaps[i];
        return null;
    }

    //The ground mask may include the players' own layer, so all queries skip colliders on the moving body
    private static bool IsOwn(Collider2D c, Rigidbody2D body)
    {
        return c != null && c.attachedRigidbody == body;
    }

    private static bool TryGetNearest(RaycastHit2D[] hits, int count, Rigidbody2D body, out RaycastHit2D nearest)
    {
        nearest = default;
        bool found = false;
        for (int i = 0; i < count; i++) {
            if (IsOwn(hits[i].collider, body))
                continue;
            if (!found || hits[i].distance < nearest.distance) {
                nearest = hits[i];
                found = true;
            }
        }
        return found;
    }

    private static StringBuilder UpdateStuckState(Rigidbody2D body, float direction, float horizontalSpeed)
    {
        if (!_stuckStates.TryGetValue(body, out StuckState state)) {
            state = new StuckState { lastPosition = body.position };
            _stuckStates[body] = state;
        }
        float moved = Mathf.Abs(body.position.x - state.lastPosition.x);
        state.lastPosition = body.position;

        bool pushing = direction != 0 && Mathf.Abs(horizontalSpeed) > StuckMinSpeed && Mathf.Sign(direction) == Mathf.Sign(horizontalSpeed);
        if (!pushing || moved > StuckMaxMove || body.bodyType != RigidbodyType2D.Dynamic) {
            state.stuckFrames = 0;
            state.logged = false;
            return null;
        }
        state.stuckFrames++;
        if (state.stuckFrames < StuckFramesBeforeLog || state.logged)
            return null;
        state.logged = true;
        return new StringBuilder();
    }

    private static void LogSupport(StringBuilder log, Rigidbody2D body, Bounds bounds, ContactFilter2D filter)
    {
        float[] xs = { bounds.min.x + 0.01f, bounds.center.x, bounds.max.x - 0.01f };
        string[] names = { "back", "mid", "front" };
        for (int i = 0; i < xs.Length; i++) {
            int count = Physics2D.Raycast(new Vector2(xs[i], bounds.min.y + 0.05f), Vector2.down, filter, _probeHits, 0.3f);
            if (!TryGetNearest(_probeHits, count, body, out RaycastHit2D hit)) {
                log.AppendLine($"  ground under {names[i]}: nothing within 0.25");
                continue;
            }
            log.AppendLine($"  ground under {names[i]}: {Describe(hit.collider)} top {hit.point.y:F4} (feet {hit.point.y - bounds.min.y:+0.0000;-0.0000})");
        }
    }

    private static string Describe(Collider2D c)
    {
        if (c == null) return "<none>";
        Transform root = c.attachedRigidbody != null ? c.attachedRigidbody.transform : c.transform;
        string rb = c.attachedRigidbody != null ? c.attachedRigidbody.bodyType.ToString() : "no rb";
        return $"'{root.name}/{c.name}' ({c.GetType().Name}, layer {LayerMask.LayerToName(c.gameObject.layer)}, {rb}, rootPos {root.position.x:F4},{root.position.y:F4})";
    }

    public static void DrawGizmos(BoxCollider2D collider, float direction)
    {
        if (collider == null)
            return;
        Bounds bounds = collider.bounds;
        float bottom = bounds.min.y;
        float skin = 2f * Physics2D.defaultContactOffset;
        Gizmos.color = Color.cyan;
        foreach (float dir in direction == 0 ? new[] { -1f, 1f } : new[] { Mathf.Sign(direction) }) {
            float front = dir > 0 ? bounds.max.x : bounds.min.x;
            Vector3 center = new Vector3(front + dir * ExtraLookAhead / 2f, bottom + (MaxStepHeight - skin) / 2f);
            Gizmos.DrawWireCube(center, new Vector3(CastStartInset + ExtraLookAhead, MaxStepHeight + skin));
        }
    }
}
