Shader "XCity/Overlay"
{
    // Info-view tiles: drawn on the ground but over buildings, so the status shows through the city.
    Properties
    {
        _UseVertexAlpha ("District opacity", Float) = 0
        _OverlayZTest ("Overlay depth test", Float) = 8
        [HideInInspector] _OverlayDepthWrite ("Depth write", Float) = 0
        [HideInInspector] _OverlayColorMask ("Color write channels", Float) = 15
        [HideInInspector] _OverlayCull ("Cull mode", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite [_OverlayDepthWrite]
        ZTest [_OverlayZTest]
        Cull [_OverlayCull]
        ColorMask [_OverlayColorMask]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; };
            v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color; return o; }
            fixed _UseVertexAlpha;
            fixed4 frag(v2f i) : SV_Target { return fixed4(i.color.rgb, lerp(0.72, i.color.a, _UseVertexAlpha)); }
            ENDCG
        }
    }
}
