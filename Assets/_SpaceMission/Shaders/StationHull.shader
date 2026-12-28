Shader "FirstCrew/Hull"
{
 Properties { _Tint("Tint",Color)=(1,1,1,1) }
 SubShader {
 Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
 Pass {
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 CBUFFER_START(UnityPerMaterial)
 half4 _Tint;
 CBUFFER_END
 struct Input { float4 pos:POSITION; float3 normal:NORMAL; half4 color:COLOR; };
 struct Output { float4 pos:SV_POSITION; half4 color:COLOR; };
 Output vert(Input v) {
    Output o;
    float3 world=TransformObjectToWorld(v.pos.xyz);
    o.pos=TransformWorldToHClip(world);
    float3 n=TransformObjectToWorldNormal(v.normal);
    float3 eye=GetWorldSpaceNormalizeViewDir(world);
    half diff=saturate(dot(n,normalize(float3(-.6,.9,-.35))));
    half edge=pow(1-saturate(dot(n,eye)),3);
    half spec=pow(saturate(dot(n,normalize(eye+float3(-.5,.75,-.3)))),20);
    half3 base=v.color.rgb;
    #if !defined(UNITY_COLORSPACE_GAMMA)
    base=base*base;
    #endif
    half3 c=base*(half3(.33,.42,.59)+diff*half3(.85,.76,.61))+half3(.12,.22,.33)*edge+.15*spec;
    o.color=half4(lerp(base*1.35,c,v.color.a)*_Tint.rgb,1);
    return o;
 }
 half4 frag(Output i):SV_Target {return i.color;}
 ENDHLSL
 }
 }
}
