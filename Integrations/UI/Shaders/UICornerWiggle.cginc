#ifndef UNSCRIPTED_UI_CORNER_WIGGLE_INCLUDED
#define UNSCRIPTED_UI_CORNER_WIGGLE_INCLUDED

// Shared scaled and unscaled clocks, both in seconds.
float4 _UnscriptedUICornerWiggleClock;

float2 GetUICornerWiggle(float2 encodedPosition, float4 timing, float4 top, float4 bottom)
{
    // Plain graphics leave the spare position channel unmarked.
    if (timing.x == 0.0 || encodedPosition.x < 2.0 || encodedPosition.x > 3.0)
        return 0.0;

    float clock = timing.x < 0.0 ? _UnscriptedUICornerWiggleClock.y : _UnscriptedUICornerWiggleClock.x;
    float elapsed = max(0.0, clock - timing.w);
    if (timing.y > 0.0)
        elapsed = floor(elapsed * timing.y) / timing.y;

    float phase = elapsed * abs(timing.x);
    float4 topPhase = frac(timing.z * float4(1.000, 1.618, 2.414, 3.732) + float4(0.05, 0.32, 0.56, 0.87)) * 6.283185;
    float4 bottomPhase = frac(timing.z * float4(1.414, 2.236, 2.718, 3.142) + float4(0.71, 0.20, 0.92, 0.61)) * 6.283185;
    float4 topWave = sin(phase * float4(1.51, 1.93, 1.20, 1.69) +
        topPhase) * top;
    float4 bottomWave = sin(phase * float4(1.71, 1.29, 2.05, 1.43) +
        bottomPhase) * bottom;
    float2 uv = encodedPosition - float2(2.0, 0.0);
    return lerp(lerp(bottomWave.xy, bottomWave.zw, uv.x), lerp(topWave.xy, topWave.zw, uv.x), uv.y);
}

#endif
