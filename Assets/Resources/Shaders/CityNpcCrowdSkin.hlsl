#ifndef CITY_NPC_CROWD_SKIN_INCLUDED
#define CITY_NPC_CROWD_SKIN_INCLUDED

// The instance transform travels every frame with its owner. The palette
// in owner space changes only at a visual pose sample. See CityNpcCrowdSkin.
struct StreetVertex
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv : TEXCOORD0;
    float4 joint : TEXCOORD1;
    float4 influence : TEXCOORD2;
    float2 morph : TEXCOORD3;
    float4 tint : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct StreetMorph
{
    float4 offset;
    float4 normal;
    float4 tangent;
};

StructuredBuffer<float4> _StreetFrames;
StructuredBuffer<StreetMorph> _StreetMorphs;
float4 _StreetOffset[32];
float _StreetWeights;

Attributes StreetSkin(StreetVertex input)
{
    UNITY_SETUP_INSTANCE_ID(input);
    uint frame = 0;
#if defined(UNITY_INSTANCING_ENABLED)
    frame = (uint)_StreetOffset[unity_InstanceID].x;
#endif

    float3 position = input.positionOS.xyz;
    float3 normal = input.normalOS;
    float3 tangent = input.tangentOS.xyz;
    uint start = (uint)input.morph.x;
    uint end = start + (uint)input.morph.y;
    [loop] for (uint d = start; d < end; ++d)
    {
        StreetMorph delta = _StreetMorphs[d];
        uint channel = (uint)delta.offset.w;
        float amount = _StreetFrames[frame + (uint)_StreetWeights + channel / 4][channel % 4];
        position += amount * delta.offset.xyz;
        normal += amount * delta.normal.xyz;
        tangent += amount * delta.tangent.xyz;
    }

    float4 x = 0, y = 0, z = 0;
    [unroll] for (uint j = 0; j < 4; ++j)
    {
        float weight = input.influence[j];
        [branch] if (weight > 0)
        {
            uint row = frame + (uint)input.joint[j];
            x += weight * _StreetFrames[row];
            y += weight * _StreetFrames[row + 1];
            z += weight * _StreetFrames[row + 2];
        }
    }

    float4 pointOS = float4(position, 1);
    float4 posed = float4(dot(x, pointOS), dot(y, pointOS), dot(z, pointOS), 1);
    Attributes output = (Attributes)0;
    UNITY_TRANSFER_INSTANCE_ID(input, output);
#if !defined(STREET_MOTION)
    float4 tile = _StreetFrames[frame];
    output.texcoord = input.uv * tile.xy + tile.zw;
#endif
#if defined(STREET_MOTION)
    output.position = posed;
#elif defined(STREET_DEPTH_ONLY)
    output.position = posed;
#else
    output.positionOS = posed;
    float3 n = float3(dot(x.xyz, normal), dot(y.xyz, normal), dot(z.xyz, normal));
    #if defined(STREET_DEPTH_NORMALS)
        output.normal = n;
    #else
        output.normalOS = n;
    #endif
    #if !defined(STREET_SHADOW)
        output.tangentOS = float4(dot(x.xyz, tangent), dot(y.xyz, tangent), dot(z.xyz, tangent), input.tangentOS.w);
    #endif
#endif
    return output;
}
#endif
