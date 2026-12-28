Shader "FirstCrew/Orbit"
{
 SubShader {
 Tags { "Queue"="Background" "RenderPipeline"="UniversalPipeline" }
 Pass {
 Cull Off ZWrite Off
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 struct V {float4 pos:SV_POSITION; float2 uv:TEXCOORD0;};
 V vert(float4 p:POSITION,float2 uv:TEXCOORD0){
    V o;o.pos=TransformObjectToHClip(p.xyz);o.uv=uv;return o;
 }
 float hash(float2 p){float3 q=frac(p.xyx*float3(.1031,.103,.0973)); q+=dot(q,q.yzx+33.33); return frac((q.x+q.y)*q.z);}
 float noise(float2 p){
    float2 f=frac(p);p=floor(p);f=f*f*(3-2*f);
    return lerp(lerp(hash(p),hash(p+float2(1,0)),f.x),lerp(hash(p+float2(0,1)),hash(p+1),f.x),f.y);
 }
 float stars(float2 uv,float freq){
    float2 g=uv*freq;
    float h=hash(floor(g));
    return step(.917,h)*smoothstep(.067,.0,length(frac(g)-.5))*h;
 }
 half4 frag(V i):SV_Target {
    float2 p=(i.uv-.5)*float2(_ScreenParams.x/_ScreenParams.y,1);
    float2 q=p-float2(.36,-1.24);
    float d=length(q)-1.04;
    float glow=exp(-abs(d)*19);
    float3 c=lerp(float3(.028,.052,.13),float3(.075,.17,.31),saturate(.58-p.y));
    c+=float3(.08,.15,.23)*exp(-length(p-float2(.08,.02))*6);
    c+=stars(p,91)*.54+stars(p,43)*.74;
    if(d<0){
       float2 uv=float2(atan2(q.x,q.y)*11+_Time.y*.012,sqrt(-d)*7);
       float n=noise(uv*5)*.24+noise(uv*14)*.13+noise(uv*35)*.09;
       c=lerp(float3(.03,.16,.34),float3(.25,.58,.8),smoothstep(.18,.4,n));
       c*=.29+.7*exp(d*15);
    }
    c+=float3(.06,.32,.5)*glow+float3(.37,.68,.78)*exp(-abs(d)*250);
    #if !defined(UNITY_COLORSPACE_GAMMA)
    c*=c;
    #endif
    return half4(c,1);
 }
 ENDHLSL
 }
 }
}
