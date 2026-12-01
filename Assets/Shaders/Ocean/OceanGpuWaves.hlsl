#ifndef WHITEWHALE_OCEAN_GPU_WAVES
#define WHITEWHALE_OCEAN_GPU_WAVES

float _OceanWaveCount;
float4 _OceanWaveX[32]; // direction XZ, phase
float4 _OceanWaveZ[32]; // vertical and horizontal amplitudes, wave vector XZ
float4 _OceanGroup;     // wave vector XZ, phase, contrast
float4 _OceanPatchOffset;

float3 OceanDisplace(float2 oceanXZ, bool calculateTangents, out float3 tangentX, out float3 tangentZ)
{
    float envelopePhase = dot(_OceanGroup.xy, oceanXZ) + _OceanGroup.z;
    float envelopeSin = 0.0;
    float envelopeCos;
    if (calculateTangents)
        sincos(envelopePhase, envelopeSin, envelopeCos);
    else
        envelopeCos = cos(envelopePhase);
    float envelope = 1.0 - _OceanGroup.w + _OceanGroup.w * envelopeCos;
    float3 displacement = 0.0;
    float3 derivativeX = 0.0;
    float3 derivativeZ = 0.0;
    [loop]
    for (int wave = 0; wave < (int)_OceanWaveCount; wave++)
    {
        float4 shape = _OceanWaveX[wave];
        float4 amplitudeAndVector = _OceanWaveZ[wave];
        float2 amplitude = amplitudeAndVector.xy;
        float2 waveVector = amplitudeAndVector.zw;
        float phase = dot(waveVector, oceanXZ) + shape.w;
        float waveSin, waveCos;
        sincos(phase, waveSin, waveCos);
        float horizontal = amplitude.y * waveCos;
        displacement += float3(shape.x * horizontal, amplitude.x * waveSin, shape.y * horizontal);
        if (calculateTangents)
        {
            float horizontalDerivative = -amplitude.y * waveSin;
            float3 derivative = float3(shape.x * horizontalDerivative, amplitude.x * waveCos, shape.y * horizontalDerivative);
            derivativeX += derivative * waveVector.x;
            derivativeZ += derivative * waveVector.y;
        }
    }
    tangentX = float3(1, 0, 0);
    tangentZ = float3(0, 0, 1);
    if (calculateTangents)
    {
        float2 envelopeGradient = -_OceanGroup.w * envelopeSin * _OceanGroup.xy;
        tangentX = tangentX + derivativeX * envelope + displacement * envelopeGradient.x;
        tangentZ = tangentZ + derivativeZ * envelope + displacement * envelopeGradient.y;
    }
    return displacement * envelope;
}

#endif
