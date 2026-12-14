// The highlight over a part of the creature (the part being tagged in the skeleton step):
// a glowing rim and a soft fill where the part can be seen, and a faint fill where it is hidden.
Shader "Critter Crafter/Glow"
{
    Properties
    {
        _Color ("Color", Color) = (0.85, 0.45, 0.3, 0.5)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+10" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back

        CGINCLUDE
        #include "UnityCG.cginc"
        fixed4 _Color;
        struct v2f { float4 pos : SV_POSITION; float rim : TEXCOORD0; };
        v2f vert (appdata_base v)
        {
            v2f o;
            o.pos = UnityObjectToClipPos(v.vertex);
            float3 n = normalize(UnityObjectToWorldNormal(v.normal));
            float3 view = normalize(WorldSpaceViewDir(v.vertex));
            o.rim = 1.0 - saturate(abs(dot(n, view)));
            return o;
        }
        ENDCG

        // seen: soft fill, bright rim
        Pass
        {
            ZTest LEqual
            Offset -2, -2
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            fixed4 frag (v2f i) : SV_Target
            {
                float a = _Color.a * (0.45 + 0.9 * i.rim * i.rim);
                return fixed4(lerp(_Color.rgb, 1.0.xxx, 0.35 * i.rim), saturate(a));
            }
            ENDCG
        }

        // hidden behind other parts: a faint ghost, so it can still be found
        Pass
        {
            ZTest Greater
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            fixed4 frag (v2f i) : SV_Target
            {
                return fixed4(_Color.rgb, _Color.a * 0.3 * (0.4 + i.rim));
            }
            ENDCG
        }
    }
    Fallback Off
}
