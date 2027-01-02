Shader "Hidden/TSMP/Numeric Probe"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Packages/com.kibalab.tsmp.compression.andc/Shaders/TSMPANDC.cginc"
            float2 _Hash;

            float frag(v2f_img input) : SV_Target
            {
                ANDCFieldView field;
                float4 value;
                uint hash = (uint)_Hash.x | ((uint)_Hash.y << 16);
                if (!TSMPTryGetANDCField(0u, 1u, hash, TSMP_TYPE_FLOAT32_ARRAY, field) ||
                    !ANDCTryRead(field, (uint)input.pos.x, value)) return -1;
                return value.x;
            }
            ENDCG
        }
    }
}
