#ifndef UNSCRIPTED_UI_REVEAL_INCLUDED
#define UNSCRIPTED_UI_REVEAL_INCLUDED

float4 _Reveal;
float4 _RevealBounds;

float GetUIRevealOpacity(float2 localPosition)
{
    if (_Reveal.x <= 0.0) return 0.0;
    if (_Reveal.x >= 1.0) return 1.0;

    float2 uv = saturate((localPosition - _RevealBounds.xy) / max(_RevealBounds.zw, 0.00001));
    float position = _Reveal.z < 0.5 ? uv.x : _Reveal.z < 1.5 ? 1.0 - uv.x :
        _Reveal.z < 2.5 ? uv.y : 1.0 - uv.y;
    float softness = _Reveal.y;
    float edge = _Reveal.x * (1.0 + softness);
    return softness > 0.0 ? saturate((edge - position) / softness) : step(position, edge);
}

#endif
