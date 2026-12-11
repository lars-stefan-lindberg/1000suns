using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Procedural tentacle with tiered sprite thickness.
/// A FABRIK-style chain is simulated with a few joints; sprites ("stamps")
/// are then placed at even spacing along the curve, using a thicker sprite
/// near the base and thinner ones toward the tip.
/// Setup: put this on an empty child of the boss body, fill in Tiers
/// (base first, tip last), and call SetTarget() from your boss script.
/// </summary>
public class CaveBossTentacleChain : MonoBehaviour
{
    [System.Serializable]
    public class Tier
    {
        public GameObject prefab;
        [Tooltip("Tier is used until this fraction of the tentacle length (0 = base, 1 = tip). Last tier should be 1.")]
        [Range(0f, 1f)] public float endsAt = 1f;
        [Tooltip("Distance between stamps in world units. Roughly the sprite's diameter, a bit less to overlap.")]
        public float spacing = 0.2f;
        [Tooltip("Optional. Slightly larger silhouette stamped at the same positions behind the main stamps, " +
                 "forming an outline around the whole tentacle. Give it a lower sorting order than Prefab.")]
        public GameObject outlinePrefab;
    }

    [Header("Tiers (base -> tip)")]
    public Tier[] tiers;

    [Header("Chain")]
    [Tooltip("When on, the tentacle always reaches the target: joint count and joint length are derived from the distance to the target.")]
    public bool autoLength = true;
    [Tooltip("Auto length: preferred length of each link. Smaller = more joints, smoother bends.")]
    public float preferredJointLength = 0.5f;
    public int minJoints = 3;
    public int maxJoints = 64;
    [Tooltip("Fixed length only (Auto Length off).")]
    public int jointCount = 8;
    [Tooltip("Fixed length only (Auto Length off).")]
    public float jointLength = 0.5f;
    public float tipSpeed = 12f;
    public int solverIterations = 2;
    [Tooltip("Start with all joints at the root (zero length, nothing drawn) instead of hanging down.")]
    public bool startCollapsed = false;

    [Header("Wiggle (visual only)")]
    [Tooltip("Multiplies the wiggle amplitude. 0 = straight. Fade it with SetWiggle().")]
    [Range(0f, 1f)] public float wiggleWeight = 1f;
    public float wiggleAmplitude = 0.25f;
    public float wiggleFrequency = 2.5f;
    public float wigglePhasePerJoint = 0.6f;

    [Header("Variation (per tentacle)")]
    [Tooltip("Random +/- fraction picked once per tentacle at start.")]
    [Range(0f, 1f)] public float tipSpeedVariation = 0.3f;
    [Range(0f, 1f)] public float wiggleAmplitudeVariation = 0.3f;
    [Range(0f, 1f)] public float wiggleFrequencyVariation = 0.3f;
    [Range(0f, 1f)] public float wigglePhasePerJointVariation = 0.2f;
    [Tooltip("How much wiggle amplitude and frequency slowly drift over time (+/- fraction).")]
    [Range(0f, 1f)] public float wiggleModulation = 0.3f;
    [Tooltip("Speed of that drift. Keep low for smooth changes.")]
    public float wiggleModulationSpeed = 0.2f;

    [Header("Pixel look")]
    public bool snapToPixels = true;
    public float pixelsPerUnit = 16f;

    [Header("Hierarchy")]
    [Tooltip("Parent for spawned stamps. Leave empty to use this object. Should have scale (1,1,1) and no flip/rotation.")]
    public Transform stampParent;

    [Header("Outline")]
    [Tooltip("Draws the tiers' Outline Prefabs. Toggle at runtime with SetOutlineVisible().")]
    public bool outlineVisible = true;

    [Header("Hazard (optional)")]
    [Tooltip("Trigger collider kept along the drawn tentacle (wiggle included). Disabled while the tentacle is shorter than Min Collider Length.")]
    public EdgeCollider2D hazardCollider;
    public float minColliderLength = 0.1f;

    Vector2[] pos;          // simulated joints
    Vector2[] draw;         // joints with wiggle applied
    float[] lens;           // length of each drawn piece
    Vector2 targetPoint;
    Vector2 tipPoint;
    Vector2 rootPoint;      // root position this frame (and last frame, before it's updated)
    List<Transform>[] pools;
    int[] used;
    List<Transform>[] outlinePools;
    int[] outlineUsed;
    Material flashMaterial; // While set, replaces the material of all main stamps
    float segLen;           // current length of each link
    float wigglePhase;      // random per tentacle so copies don't move in sync
    float tipSpeedScale, amplitudeScale, frequencyScale, phasePerJointScale;
    float noiseSeed;
    float wiggleWeightTarget;
    float wiggleWeightSpeed;
    // Eased fade (SetWiggle with easeInOut): weight goes from start to target along a smooth step over the duration
    bool isWiggleFadeEased;
    float wiggleFadeStartWeight;
    float wiggleFadeDuration;
    float wiggleFadeElapsed;
    float wiggleSpeedMultiplier = 1f;
    readonly List<Vector2> colliderPoints = new List<Vector2>();

    // Hazard colliders of all tentacles, so they can be recognized regardless of hierarchy
    static readonly HashSet<Collider2D> hazardColliders = new HashSet<Collider2D>();
    public static bool IsHazard(Collider2D collider) => hazardColliders.Contains(collider);

    float MaxReach => jointLength * (jointCount - 1);

    // Simulated tip (without wiggle)
    public Vector2 TipPosition => tipPoint;

    // Initialized in Awake so SetTip/SetWiggle work right after Instantiate
    void Awake()
    {
        int n = Mathf.Max(jointCount, 2);
        pos = new Vector2[n];
        draw = new Vector2[n];
        lens = new float[n - 1];

        Vector2 root = transform.position;
        for (int i = 0; i < n; i++)
            pos[i] = startCollapsed ? root : root + Vector2.down * jointLength * i;

        tipPoint = pos[n - 1];
        rootPoint = root;
        wigglePhase = Random.value * Mathf.PI * 2f;
        tipSpeedScale = RandomScale(tipSpeedVariation);
        amplitudeScale = RandomScale(wiggleAmplitudeVariation);
        frequencyScale = RandomScale(wiggleFrequencyVariation);
        phasePerJointScale = RandomScale(wigglePhasePerJointVariation);
        noiseSeed = Random.Range(0f, 1000f);
        targetPoint = tipPoint;
        wiggleWeightTarget = wiggleWeight;

        pools = new List<Transform>[tiers.Length];
        used = new int[tiers.Length];
        outlinePools = new List<Transform>[tiers.Length];
        outlineUsed = new int[tiers.Length];
        for (int i = 0; i < tiers.Length; i++) {
            pools[i] = new List<Transform>();
            outlinePools[i] = new List<Transform>();
        }
        if (hazardCollider != null) {
            hazardCollider.enabled = false;
            hazardColliders.Add(hazardCollider);
        }
    }

    public void SetTarget(Vector2 worldPoint) => targetPoint = worldPoint;

    // Moves the tip instantly (no smoothing), for scripted straight-line movement
    public void SetTip(Vector2 worldPoint) => targetPoint = tipPoint = worldPoint;

    /// <summary>
    /// Fades the wiggle weight to the given value. A fade time of 0 applies it immediately.
    /// With easeInOut the fade starts and ends gently (smooth step) instead of changing at a constant rate.
    /// </summary>
    public void SetWiggle(float weight, float fadeTime, bool easeInOut = false)
    {
        wiggleWeightTarget = Mathf.Clamp01(weight);
        if (fadeTime <= 0f) wiggleWeight = wiggleWeightTarget;
        wiggleWeightSpeed = fadeTime > 0f ? Mathf.Abs(wiggleWeightTarget - wiggleWeight) / fadeTime : 0f;

        isWiggleFadeEased = easeInOut && fadeTime > 0f;
        wiggleFadeStartWeight = wiggleWeight;
        wiggleFadeDuration = fadeTime;
        wiggleFadeElapsed = 0f;
    }

    void UpdateWiggleWeight()
    {
        if (!isWiggleFadeEased)
        {
            wiggleWeight = Mathf.MoveTowards(wiggleWeight, wiggleWeightTarget, wiggleWeightSpeed * Time.deltaTime);
            return;
        }
        wiggleFadeElapsed += Time.deltaTime;
        float progress = Mathf.Clamp01(wiggleFadeElapsed / wiggleFadeDuration);
        wiggleWeight = Mathf.Lerp(wiggleFadeStartWeight, wiggleWeightTarget, Mathf.SmoothStep(0f, 1f, progress));
        if (progress >= 1f) isWiggleFadeEased = false;
    }

    // Multiplies how fast the wiggle moves (1 = normal). Safe to change every frame, the wiggle never jumps.
    public void SetWiggleSpeed(float multiplier) => wiggleSpeedMultiplier = Mathf.Max(0f, multiplier);

    /// <summary>
    /// Shows or hides the outline drawn from the tiers' Outline Prefabs. Takes effect on the next stamp pass.
    /// </summary>
    public void SetOutlineVisible(bool visible) => outlineVisible = visible;

    /// <summary>
    /// Swaps the material of all main stamps (not the outline) to the given material, e.g. a white flash.
    /// Pass null to restore each tier's own material. Stamps spawned while flashing get the flash material too.
    /// </summary>
    public void SetFlash(Material material)
    {
        flashMaterial = material;
        for (int t = 0; t < pools.Length; t++)
            foreach (Transform stamp in pools[t])
                ApplyStampMaterial(stamp, t);
    }

    void ApplyStampMaterial(Transform stamp, int tier)
    {
        var stampRenderer = stamp.GetComponent<SpriteRenderer>();
        if (stampRenderer == null) return;
        stampRenderer.sharedMaterial = flashMaterial != null
            ? flashMaterial
            : tiers[tier].prefab.GetComponent<SpriteRenderer>().sharedMaterial;
    }

    void LateUpdate()
    {
        UpdateWiggleWeight();
        Vector2 root = transform.position;

        // Carry the whole chain with the root so body movement doesn't bend or stretch it.
        // The target is carried too, otherwise an idle tentacle (e.g. a collapsed guard tentacle) slowly
        // reaches back to where the body was when it was enabled, and later grows out from there
        Vector2 rootDelta = root - rootPoint;
        for (int i = 0; i < pos.Length; i++) pos[i] += rootDelta;
        tipPoint += rootDelta;
        targetPoint += rootDelta;
        rootPoint = root;

        float follow = 1f - Mathf.Exp(-tipSpeed * tipSpeedScale * Time.deltaTime);

        if (autoLength)
        {
            // Length follows the smoothed tip, so the tentacle grows/shrinks smoothly
            tipPoint = Vector2.Lerp(tipPoint, targetPoint, follow);
            float length = Vector2.Distance(root, tipPoint);
            int n = Mathf.Clamp(Mathf.RoundToInt(length / Mathf.Max(preferredJointLength, 0.01f)) + 1,
                                Mathf.Max(minJoints, 2), Mathf.Max(maxJoints, minJoints, 2));
            if (n != pos.Length) Resize(n);
            segLen = length / (n - 1);
        }
        else
        {
            if (pos.Length != Mathf.Max(jointCount, 2)) Resize(Mathf.Max(jointCount, 2));
            segLen = jointLength;

            Vector2 toTarget = targetPoint - root;
            if (toTarget.magnitude > MaxReach)
                toTarget = toTarget.normalized * MaxReach;
            tipPoint = Vector2.Lerp(tipPoint, root + toTarget, follow);
        }

        Solve(root);
        ApplyWiggle();
        PlaceStamps();
        UpdateCollider();
    }

    void UpdateCollider()
    {
        if (hazardCollider == null) return;
        float total = 0f;
        for (int i = 0; i < lens.Length; i++) total += lens[i];
        bool active = total >= minColliderLength;
        if (hazardCollider.enabled != active) hazardCollider.enabled = active;
        if (!active) return;

        Transform space = hazardCollider.transform;
        colliderPoints.Clear();
        for (int i = 0; i < draw.Length; i++)
            colliderPoints.Add(space.InverseTransformPoint(draw[i]));
        hazardCollider.SetPoints(colliderPoints);
    }

    // Resample the current chain shape to a new joint count, keeping its shape
    void Resize(int n)
    {
        int oldN = pos.Length;
        float[] cum = new float[oldN];
        for (int i = 1; i < oldN; i++)
            cum[i] = cum[i - 1] + Vector2.Distance(pos[i - 1], pos[i]);
        float total = cum[oldN - 1];

        var newPos = new Vector2[n];
        int seg = 0;
        for (int i = 0; i < n; i++)
        {
            float d = total * i / (n - 1);
            while (seg < oldN - 2 && cum[seg + 1] < d) seg++;
            float segL = cum[seg + 1] - cum[seg];
            float u = segL > 0.0001f ? (d - cum[seg]) / segL : 0f;
            newPos[i] = Vector2.Lerp(pos[seg], pos[seg + 1], u);
        }

        pos = newPos;
        draw = new Vector2[n];
        lens = new float[n - 1];
    }

    void Solve(Vector2 root)
    {
        int last = pos.Length - 1;
        for (int iter = 0; iter < solverIterations; iter++)
        {
            pos[last] = tipPoint;
            for (int i = last - 1; i >= 0; i--)
                pos[i] = pos[i + 1] + SafeDir(pos[i] - pos[i + 1]) * segLen;

            pos[0] = root;
            for (int i = 1; i <= last; i++)
                pos[i] = pos[i - 1] + SafeDir(pos[i] - pos[i - 1]) * segLen;
        }
    }

    void ApplyWiggle()
    {
        int last = pos.Length - 1;

        // Slow noise modulation; phase is accumulated so frequency changes never cause jumps
        float noiseTime = Time.time * wiggleModulationSpeed;
        float ampMod = 1f + wiggleModulation * (Mathf.PerlinNoise(noiseSeed, noiseTime) * 2f - 1f);
        float freqMod = 1f + wiggleModulation * (Mathf.PerlinNoise(noiseTime, noiseSeed + 53.7f) * 2f - 1f);
        wigglePhase += Time.deltaTime * wiggleFrequency * frequencyScale * freqMod * wiggleSpeedMultiplier;
        float amplitude = wiggleAmplitude * amplitudeScale * ampMod * wiggleWeight;
        float phasePerJoint = wigglePhasePerJoint * phasePerJointScale;

        for (int i = 0; i < pos.Length; i++)
        {
            Vector2 a = pos[Mathf.Max(i - 1, 0)];
            Vector2 b = pos[Mathf.Min(i + 1, last)];
            Vector2 dir = SafeDir(b - a);
            Vector2 perp = new Vector2(-dir.y, dir.x);

            float t = i / (float)last;
            float wave = Mathf.Sin(wigglePhase - i * phasePerJoint);
            draw[i] = pos[i] + perp * wave * amplitude * t;
        }
    }

    static float RandomScale(float variation) => 1f + Random.Range(-variation, variation);

    void PlaceStamps()
    {
        for (int i = 0; i < used.Length; i++) used[i] = 0;
        for (int i = 0; i < outlineUsed.Length; i++) outlineUsed[i] = 0;

        float total = 0f;
        for (int i = 0; i < lens.Length; i++)
        {
            lens[i] = Vector2.Distance(draw[i], draw[i + 1]);
            total += lens[i];
        }

        if (total > 0.0001f)
        {
            float d = 0f, segStart = 0f;
            int seg = 0;

            while (d < total)
            {
                while (seg < lens.Length - 1 && segStart + lens[seg] < d)
                {
                    segStart += lens[seg];
                    seg++;
                }

                float u = lens[seg] > 0.0001f ? (d - segStart) / lens[seg] : 0f;
                Vector2 p = Vector2.Lerp(draw[seg], draw[seg + 1], u);

                int tier = TierFor(d / total);
                Stamp(tier, p);
                d += Mathf.Max(tiers[tier].spacing, 0.01f);
            }

            // Always finish with a stamp exactly at the tip
            Stamp(tiers.Length - 1, draw[draw.Length - 1]);
        }

        // Hide stamps we didn't use this frame
        HideUnused(pools, used);
        HideUnused(outlinePools, outlineUsed);
    }

    static void HideUnused(List<Transform>[] tierPools, int[] tierUsed)
    {
        for (int t = 0; t < tierPools.Length; t++)
            for (int i = tierUsed[t]; i < tierPools[t].Count; i++)
                if (tierPools[t][i].gameObject.activeSelf) tierPools[t][i].gameObject.SetActive(false);
    }

    int TierFor(float t)
    {
        for (int i = 0; i < tiers.Length - 1; i++)
            if (t <= tiers[i].endsAt) return i;
        return tiers.Length - 1;
    }

    void Stamp(int tier, Vector2 p)
    {
        // Snap relative to the snapped root so the tentacle moves as one block, not stamp by stamp
        if (snapToPixels)
            p = SnapToPixel(rootPoint) + SnapToPixel(p - rootPoint);

        int mainPoolSize = pools[tier].Count;
        PlaceFromPool(pools[tier], ref used[tier], tiers[tier].prefab, p);
        if (flashMaterial != null && pools[tier].Count > mainPoolSize)
            ApplyStampMaterial(pools[tier][mainPoolSize], tier);

        // The outline stamp shares the position, so the union of outlines is the tentacle grown by its border
        GameObject outlinePrefab = tiers[tier].outlinePrefab;
        if (outlineVisible && outlinePrefab != null)
            PlaceFromPool(outlinePools[tier], ref outlineUsed[tier], outlinePrefab, p);
    }

    void PlaceFromPool(List<Transform> pool, ref int usedCount, GameObject prefab, Vector2 p)
    {
        if (usedCount >= pool.Count)
            pool.Add(Instantiate(prefab, stampParent != null ? stampParent : transform).transform);

        var tr = pool[usedCount++];
        if (!tr.gameObject.activeSelf) tr.gameObject.SetActive(true);
        tr.position = p;
    }

    Vector2 SnapToPixel(Vector2 p)
    {
        return new Vector2(Mathf.Round(p.x * pixelsPerUnit), Mathf.Round(p.y * pixelsPerUnit)) / pixelsPerUnit;
    }

    static Vector2 SafeDir(Vector2 v)
    {
        return v.sqrMagnitude > 1e-6f ? v.normalized : Vector2.down;
    }

    void OnDestroy()
    {
        if (hazardCollider != null) hazardColliders.Remove(hazardCollider);
        DestroyPools(pools);
        DestroyPools(outlinePools);
    }

    static void DestroyPools(List<Transform>[] tierPools)
    {
        if (tierPools == null) return;
        foreach (var pool in tierPools)
            foreach (var tr in pool)
                if (tr != null) Destroy(tr.gameObject);
    }
}