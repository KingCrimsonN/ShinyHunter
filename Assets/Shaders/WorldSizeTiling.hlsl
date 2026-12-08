#ifndef WORLD_SIZE_TILING_INCLUDED
#define WORLD_SIZE_TILING_INCLUDED

// Used by WorldSizeTiling.shadergraph (Custom Function node).
//
// Keeps a tiling texture the same real size however the object is scaled. The
// mesh's UVs are ignored: the texture is projected straight onto each face,
// measured in metres.
//   Object mode: measured from the object's pivot, along its own axes, with its
//                scale multiplied in - the texture moves and turns with it.
//   World mode:  measured along the world axes - neighbouring pieces line up
//                seamlessly, but the texture stays put when an object moves.
//
// The normal is returned in world space, so meshes need no tangents.

// One projection. T / B = the directions the texture's U / V run in on this face.
void WorldSizeTiling_Plane(UnityTexture2D baseMap, UnityTexture2D normalMap, float3 p, float3 n, float3 T, float3 B,
    float2 tileSize, float2 offset, float2 rotation, float normalStrength, float weight,
    inout float4 color, inout float3 normal)
{
    // Rotate the directions instead of the UVs, so the normal map turns with the texture.
    float3 t = rotation.x * T + rotation.y * B;
    float3 b = rotation.x * B - rotation.y * T;
    float2 uv = float2(dot(p, t), dot(p, b)) / tileSize + offset;

    color += weight * SAMPLE_TEXTURE2D(baseMap.tex, baseMap.samplerstate, uv);

    float3 bump = UnpackNormal(SAMPLE_TEXTURE2D(normalMap.tex, normalMap.samplerstate, uv));
    bump.xy *= normalStrength;
    normal += weight * (t * bump.x + b * bump.y + n * bump.z);
}

void WorldSizeTiling_float(UnityTexture2D BaseMap, UnityTexture2D NormalMap,
    float3 PositionOS, float3 NormalOS, float3 PositionWS, float3 NormalWS,
    float2 TileSize, float2 Offset, float Rotation, float WorldAligned, float BlendSharpness, float NormalStrength,
    out float3 Color, out float3 Normal)
{
    float3 scale = max(1e-5, float3(
        length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x)),
        length(float3(UNITY_MATRIX_M[0].y, UNITY_MATRIX_M[1].y, UNITY_MATRIX_M[2].y)),
        length(float3(UNITY_MATRIX_M[0].z, UNITY_MATRIX_M[1].z, UNITY_MATRIX_M[2].z))));

    bool world = WorldAligned > 0.5;
    float3 p = world ? PositionWS : PositionOS * scale;
    float3 n = normalize(world ? NormalWS : NormalOS / scale);

    // How much each axis' projection counts. Flat faces use just one; rounded ones blend.
    float3 w = pow(abs(n), max(1.0, BlendSharpness));
    w /= max(1e-5, w.x + w.y + w.z);

    float2 size = max(0.001, TileSize);
    float2 rotation;
    sincos(radians(Rotation), rotation.y, rotation.x);

    // Flipped per side, so the texture is never mirrored.
    float3 s = float3(n.x >= 0 ? 1 : -1, n.y >= 0 ? 1 : -1, n.z >= 0 ? 1 : -1);

    float4 color = 0;
    float3 normal = 0;
    WorldSizeTiling_Plane(BaseMap, NormalMap, p, n, float3(0, 0, s.x),  float3(0, 1, 0), size, Offset, rotation, NormalStrength, w.x, color, normal);
    WorldSizeTiling_Plane(BaseMap, NormalMap, p, n, float3(s.y, 0, 0),  float3(0, 0, 1), size, Offset, rotation, NormalStrength, w.y, color, normal);
    WorldSizeTiling_Plane(BaseMap, NormalMap, p, n, float3(-s.z, 0, 0), float3(0, 1, 0), size, Offset, rotation, NormalStrength, w.z, color, normal);

    Color = color.rgb;
    Normal = normalize(world ? normal : mul((float3x3)UNITY_MATRIX_M, normal / scale));
}

void WorldSizeTiling_half(UnityTexture2D BaseMap, UnityTexture2D NormalMap,
    half3 PositionOS, half3 NormalOS, half3 PositionWS, half3 NormalWS,
    half2 TileSize, half2 Offset, half Rotation, half WorldAligned, half BlendSharpness, half NormalStrength,
    out half3 Color, out half3 Normal)
{
    float3 color, normal;
    WorldSizeTiling_float(BaseMap, NormalMap, PositionOS, NormalOS, PositionWS, NormalWS,
        TileSize, Offset, Rotation, WorldAligned, BlendSharpness, NormalStrength, color, normal);
    Color = color;
    Normal = normal;
}

#endif
