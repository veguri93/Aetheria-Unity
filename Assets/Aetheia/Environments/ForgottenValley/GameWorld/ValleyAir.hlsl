#ifndef AETHEIA_VALLEY_AIR
#define AETHEIA_VALLEY_AIR
float _ValleySurfaceDetail, _ValleyWetness;
// A thin layer of damp air settles on the basin floor. Keep the near combat view clear.
half3 ValleyAir(half3 color, float3 world, half3 sunDirection)
{
    float3 ray = world - _WorldSpaceCameraPos;
    float distance2 = dot(ray,ray);
    half basin = saturate((9-world.y)/14);
    half distant = smoothstep(32*32,160*160,distance2);
    half forward = pow(saturate(dot(ray*rsqrt(max(1,distance2)),sunDirection)),5);
    half depth = basin*distant*_ValleySurfaceDetail;
    half3 air = unity_FogColor.rgb + half3(.16,.085,.025)*forward*(1-_ValleyWetness);
    return lerp(color,air,depth*lerp(.10,.23,_ValleyWetness));
}
#endif
