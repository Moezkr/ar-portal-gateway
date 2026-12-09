// Seen from INSIDE a virtual world: draws the real room inside the doorway.
// Rendered AFTER the opaque world (queue 2440) with a normal depth test, so a wall standing
// between you and the door now hides the door (the old stencil mask punched through walls).
Shader "ARPortal/PortalRealityWindow"
{
    SubShader
    {
        Tags { "Queue" = "Geometry+440" "RenderType" = "Opaque" "IgnoreProjector" = "True" }

        Pass
        {
            ZWrite On
            ZTest LEqual
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _PortalRealWorldTex;

            struct appdata { float4 vertex : POSITION; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 grabPos : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.grabPos = ComputeGrabScreenPos(o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 c = tex2Dproj(_PortalRealWorldTex, UNITY_PROJ_COORD(i.grabPos));
                c.a = 1;
                return c;
            }
            ENDCG
        }
    }
    FallBack Off
}
