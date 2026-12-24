Shader "SpaceMission/PlaneGrid"
{
    Properties
    {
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
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
            };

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
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float up = step(_MinNormalY, normalize(i.worldNormal).y);
                float dist = distance(i.worldPos, _WorldSpaceCameraPos);
                float fade = (1.0 - smoothstep(_FadeStart, _FadeEnd, dist)) * up;
                clip(fade - 0.001);

                float2 coord = i.worldPos.xz / max(_GridSize, 0.01);
                float2 deriv = max(fwidth(coord), float2(1e-4, 1e-4));
                float2 cell = abs(frac(coord - 0.5) - 0.5) / deriv;
                float gridLine = 1.0 - saturate(min(cell.x, cell.y));
                gridLine = pow(gridLine, _LineSharpness);

                fixed4 col = lerp(_FillColor, _LineColor, gridLine);
                col.a *= fade;
                return col;
            }
            ENDCG
        }
    }
    Fallback Off
}
