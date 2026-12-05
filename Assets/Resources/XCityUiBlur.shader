// Dual-filter blur (Bjørge, SIGGRAPH 2015) for the UI glass backdrop: pass 0 halves the image, pass 1 doubles it.
Shader "Hidden/XCity/UiBlur"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }
    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex;
        float4 _MainTex_TexelSize;

        struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

        v2f vert(appdata_img v)
        {
            v2f o;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.uv = v.texcoord;
            return o;
        }

        half4 down(v2f i) : SV_Target
        {
            float2 h = _MainTex_TexelSize.xy * 0.5;
            half4 sum = tex2D(_MainTex, i.uv) * 4.0;
            sum += tex2D(_MainTex, i.uv - h);
            sum += tex2D(_MainTex, i.uv + h);
            sum += tex2D(_MainTex, i.uv + float2(h.x, -h.y));
            sum += tex2D(_MainTex, i.uv - float2(h.x, -h.y));
            return sum * 0.125;
        }

        half4 up(v2f i) : SV_Target
        {
            float2 h = _MainTex_TexelSize.xy * 0.5;
            half4 sum = tex2D(_MainTex, i.uv + float2(-h.x * 2.0, 0.0));
            sum += tex2D(_MainTex, i.uv + float2(-h.x, h.y)) * 2.0;
            sum += tex2D(_MainTex, i.uv + float2(0.0, h.y * 2.0));
            sum += tex2D(_MainTex, i.uv + float2(h.x, h.y)) * 2.0;
            sum += tex2D(_MainTex, i.uv + float2(h.x * 2.0, 0.0));
            sum += tex2D(_MainTex, i.uv + float2(h.x, -h.y)) * 2.0;
            sum += tex2D(_MainTex, i.uv + float2(0.0, -h.y * 2.0));
            sum += tex2D(_MainTex, i.uv + float2(-h.x, -h.y)) * 2.0;
            return sum / 12.0;
        }
        ENDCG

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment down
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment up
            ENDCG
        }
    }
}
