Shader "SpaceMission/PlaneGrid"
{
    Properties
    {
        _GhostColor ("Module Preview", Color) = (0,0,0,0)
        _FillColor ("Fill Color", Color) = (0.20, 0.62, 0.92, 0.03)
        _LineColor ("Line Color", Color) = (0.42, 0.86, 1.0, 0.30)
        _GridSize ("Grid Size (m)", Float) = 0.25
        _LineSharpness ("Line Sharpness", Range(1, 8)) = 2.2
        _FadeStart ("Fade Start (m)", Float) = 3.5
        _FadeEnd ("Fade End (m)", Float) = 7.0
        _MinNormalY ("Minimum Up Facing", Range(0, 1)) = 0.8
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 tint : COLOR;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float2 local : TEXCOORD2;
                fixed4 tint : COLOR;
            };

            float4x4 _MissionWorldToGrid;
            float4 _MissionTarget;
            fixed4 _GhostColor;
            fixed4 _FillColor;
            fixed4 _LineColor;
            float _GridSize;
            float _LineSharpness;
            float _FadeStart;
            float _FadeEnd;
            float _MinNormalY;

            v2f vert (appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.local = v.vertex.xz;
                o.tint = v.tint;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                if (_GhostColor.a > 0.0)
                {
                    float light = 0.56 + 0.44 * saturate(dot(normalize(i.worldNormal), float3(0.36, 0.8, 0.48)));
                    return fixed4(_GhostColor.rgb * light, _GhostColor.a);
                }
                float up = step(_MinNormalY, normalize(i.worldNormal).y);
                float dist = distance(i.worldPos, _WorldSpaceCameraPos);
                float fade = (1.0 - smoothstep(_FadeStart, _FadeEnd, dist)) * up;
                clip(fade - 0.001);

                float2 coord = i.local / max(_GridSize, 0.01) + 0.5;
                float2 deriv = max(fwidth(coord), float2(1e-4, 1e-4));
                float2 cell = abs(frac(coord - 0.5) - 0.5) / deriv;
                float gridLine = 1.0 - saturate(min(cell.x, cell.y) * 0.55);
                gridLine = pow(gridLine, _LineSharpness);

                fixed4 col = lerp(i.tint, fixed4(_LineColor.rgb,0.83), gridLine);
                float3 delta = i.worldPos - _MissionTarget.xyz;
                float r = length(delta.xz);
                float aa = max(fwidth(r), 0.001);
                float ring = 1.0 - smoothstep(0.004, 0.004 + aa, abs(r - _MissionTarget.w));
                float disk = 1.0 - smoothstep(_MissionTarget.w, _MissionTarget.w + aa, r);
                float active = step(0.01, _MissionTarget.w) * (1.0 - smoothstep(0.02, 0.08, abs(delta.y)));
                col = lerp(col, fixed4(0.15, 1, 0.65, 0.95), active * max(ring, disk * 0.18));
                col.a *= fade;
                return col;
            }
            ENDCG
        }
    }
    Fallback Off
}
