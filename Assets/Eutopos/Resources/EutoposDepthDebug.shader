// Tampilan debug kedalaman lingkungan ARCore (tombol "Lihat depth" di panel debug).
// Biru = tidak ada data (0), putih = dekat, hitam = 8 m atau lebih.
Shader "Eutopos/DepthDebug"
{
    Properties
    {
        _MainTex ("Depth", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "Queue" = "Overlay" "RenderType" = "Transparent" }
        Pass
        {
            ZWrite Off
            ZTest Always
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float d = tex2D(_MainTex, i.uv).r;
                if (d <= 0.0) return fixed4(0, 0, 1, 1);
                float g = 1.0 - saturate(d / 8.0);
                return fixed4(g, g, g, 1);
            }
            ENDCG
        }
    }
}
