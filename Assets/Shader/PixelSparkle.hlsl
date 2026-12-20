#ifndef PIXEL_SPARKLE_INCLUDED
#define PIXEL_SPARKLE_INCLUDED

// Offset added to the texel coordinate so the phase hash differs from the tick hash.
static const float SPARKLE_PHASE_SEED_OFFSET = 17.0;
// Wrap value for the tick counter, keeps the hash input small to avoid float precision loss.
static const float SPARKLE_TICK_WRAP = 289.0;
// Per-tick seed step, so every tick yields a new random value per pixel.
static const float2 SPARKLE_TICK_SEED_STEP = float2(37.0, 59.0);
// Seed offsets for the X and Y tilt hashes.
static const float SPARKLE_TILT_X_SEED_OFFSET = 101.0;
static const float SPARKLE_TILT_Y_SEED_OFFSET = 211.0;
// Seed offsets for the X and Y dither pattern shift hashes.
static const float SPARKLE_SHIFT_X_SEED_OFFSET = 307.0;
static const float SPARKLE_SHIFT_Y_SEED_OFFSET = 401.0;
// Number of discrete tilt steps per axis (-1, 0, +1).
static const float SPARKLE_TILT_STEP_COUNT = 3.0;
// Smallest allowed normal Z, keeps the tilted normal facing the viewer.
static const float SPARKLE_MIN_NORMAL_Z = 0.001;
// Smallest fade window, avoids division by zero when Fade is 0 (pure snapping).
static const float SPARKLE_MIN_FADE = 0.0001;

// Ordered dither (Bayer) matrix size and its 4x4 threshold indices, row by row.
static const uint SPARKLE_BAYER_SIZE = 4;
static const float SPARKLE_BAYER_CELL_COUNT = 16.0;
static const float SPARKLE_BAYER_4X4[16] =
{
     0.0,  8.0,  2.0, 10.0,
    12.0,  4.0, 14.0,  6.0,
     3.0, 11.0,  1.0,  9.0,
    15.0,  7.0, 13.0,  5.0
};

// Returns a pseudo-random value in 0..1 for a 2D position.
float SparkleHash(float2 position)
{
    float3 p3 = frac(position.xyx * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

// Returns the ordered-dither threshold (0..1) for a pixel. The Bayer pattern is shifted
// by a random whole-pixel offset per dither cell and tick, so it moves while staying evenly spread.
float SparkleBayerThreshold(float2 texel, float2 ditherCell, float wrappedTick)
{
    float2 shiftSeed = ditherCell + wrappedTick * SPARKLE_TICK_SEED_STEP;
    float2 shift = floor(float2(
        SparkleHash(shiftSeed + SPARKLE_SHIFT_X_SEED_OFFSET),
        SparkleHash(shiftSeed + SPARKLE_SHIFT_Y_SEED_OFFSET)) * SPARKLE_BAYER_SIZE);

    uint2 bayerCoord = (uint2)(texel + shift) % SPARKLE_BAYER_SIZE;
    float bayerIndex = SPARKLE_BAYER_4X4[bayerCoord.y * SPARKLE_BAYER_SIZE + bayerCoord.x];
    return (bayerIndex + 0.5) / SPARKLE_BAYER_CELL_COUNT;
}

// Returns the normal offset (tilt * on/off) for one art pixel during one tick.
// Dither blends the on/off decision from random (0) to ordered Bayer dithering (1).
float2 SparkleTickOffset(float2 texel, float2 ditherCell, float tick, float density, float dither)
{
    float wrappedTick = fmod(tick, SPARKLE_TICK_WRAP);
    float2 seed = texel + wrappedTick * SPARKLE_TICK_SEED_STEP;

    float threshold = lerp(
        SparkleHash(seed),
        SparkleBayerThreshold(texel, ditherCell, wrappedTick),
        saturate(dither));
    float isOn = step(threshold, density);

    // Tilt by -1, 0 or +1 on each axis.
    float2 tilt = float2(
        floor(SparkleHash(seed + SPARKLE_TILT_X_SEED_OFFSET) * SPARKLE_TILT_STEP_COUNT) - 1.0,
        floor(SparkleHash(seed + SPARKLE_TILT_Y_SEED_OFFSET) * SPARKLE_TILT_STEP_COUNT) - 1.0);
    return tilt * isOn;
}

// Shader Graph Custom Function. Function name in the node: PixelSparkle.
// Tilts the tangent-space normal of a subset of art pixels, holds the tilt,
// then blends into a new one. Only shows where light hits the sprite.
void PixelSparkle_float(
    float2 UV,          // sprite UV
    float2 TexSize,     // texture width, height in pixels
    float Time,         // Time node
    float Speed,        // changes per second, per pixel
    float Density,      // 0..1, share of pixels sparkling at once
    float Strength,     // how far the normal tilts
    float Fade,         // 0..1, share of each tick spent blending (0 = snap, 1 = always drifting)
    float Dither,       // 0..1, random placement (0) to ordered dither pattern (1)
    float3 NormalIn,    // sampled normal map (tangent space)
    out float3 NormalOut)
{
    // Which art pixel are we in, and which 4x4 dither cell?
    float2 texel = floor(UV * TexSize);
    float2 ditherCell = floor(texel / SPARKLE_BAYER_SIZE);

    // Random: each pixel has its own phase. Dithered: a whole cell changes together,
    // so the ordered pattern inside it stays intact.
    float pixelPhase = SparkleHash(texel + SPARKLE_PHASE_SEED_OFFSET);
    float cellPhase = SparkleHash(ditherCell + SPARKLE_PHASE_SEED_OFFSET);
    float phase = lerp(pixelPhase, cellPhase, step(0.5, Dither));

    float tickTime = Time * Speed + phase;
    float tick = floor(tickTime);
    float tickProgress = frac(tickTime);

    // Hold the current tilt, then blend into the next tick's tilt during the last
    // 'Fade' share of the tick. Smoothstep-style easing avoids a linear look.
    float blendStart = 1.0 - saturate(Fade);
    float blend = saturate((tickProgress - blendStart) / max(saturate(Fade), SPARKLE_MIN_FADE));
    blend = blend * blend * (3.0 - 2.0 * blend);

    float2 offset = lerp(
        SparkleTickOffset(texel, ditherCell, tick, Density, Dither),
        SparkleTickOffset(texel, ditherCell, tick + 1.0, Density, Dither),
        blend);

    NormalOut = normalize(float3(
        NormalIn.xy + offset * Strength,
        max(NormalIn.z, SPARKLE_MIN_NORMAL_Z)));
}

#endif
