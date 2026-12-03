// Shader panah rute unlit dengan bias kedalaman ke arah kamera untuk uji kedalaman saja.
// Posisi layar (xy) tidak berubah, tetapi lantai berisik di bawah panah tidak menutup panah.
Shader "Eutopos/RouteArrow"
{
    Properties
    {
        _Color ("Color", Color) = (0.18, 0.44, 0.87, 0.9)
        _DepthBiasM ("Depth Bias (m)", Float) = 0.20
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _DepthBiasM;

            float4 vert(float4 vertex : POSITION) : SV_POSITION
            {
                float4 clip = UnityObjectToClipPos(vertex);
                float3 viewPos = UnityObjectToViewPos(vertex);
                float minDepth = _ProjectionParams.y + 0.01;
                float dist = length(viewPos);
                float3 biasedView = viewPos;
                if (dist > 1e-4)
                {
                    float shifted = max(dist - _DepthBiasM, minDepth);
                    biasedView = viewPos * (shifted / dist);
                }
                // Pastikan titik bias tetap berada di depan bidang near kamera.
                if (-biasedView.z < minDepth)
                {
                    biasedView.z = -minDepth;
                }
                float4 biased = mul(UNITY_MATRIX_P, float4(biasedView, 1.0));
                clip.z = (biased.z / biased.w) * clip.w;
                return clip;
            }

            fixed4 frag() : SV_Target
            {
                return _Color;
            }
            ENDCG
        }
    }
}
