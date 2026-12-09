// Copies the real-world camera image (AR background or gyro webcam) into _PortalRealWorldTex
// BEFORE any virtual world geometry is drawn. Queue 1998 = before the world (2000+).
// A named GrabPass runs only once per frame, for the first object that uses the name.
Shader "ARPortal/PortalRealityGrab"
{
    SubShader
    {
        Tags { "Queue" = "Geometry-2" "RenderType" = "Opaque" "IgnoreProjector" = "True" }

        GrabPass { "_PortalRealWorldTex" }

        // No-op pass (writes nothing) so the shader always has a regular pass.
        Pass
        {
            ColorMask 0
            ZWrite Off
            ZTest Always
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; };
            v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); return o; }
            fixed4 frag(v2f i) : SV_Target { return 0; }
            ENDCG
        }
    }
}
