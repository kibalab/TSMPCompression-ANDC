Shader "Hidden/TSMP/ANDC Field Probe"
{
    Properties
    {
        _Field ("Channel, ID, hash", Vector) = (0,0,0,0)
        _ANDCSchema ("Schema", 2D) = "black" {}
    }
    SubShader
    {
        Cull Off ZTest Always ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex CustomRenderTextureVertexShader
            #pragma fragment frag
            #include "UnityCustomRenderTexture.cginc"
            #include "Packages/com.kibalab.tsmp.compression.andc/Shaders/TSMPANDC.cginc"
            float4 _Field;

            float4 frag(v2f_customrendertexture i) : SV_Target
            {
                uint hash = (uint)_Field.z | ((uint)_Field.w << 16);
                ANDCFieldView field;
                float4 v;
                if (TSMPTryGetANDCField(_Field.x, _Field.y, hash, TSMP_TYPE_VECTOR3_ARRAY, field) &&
                    ANDCTryRead(field, 7u, v)) return float4(v.xyz, 16);
                TSMPArrayView raw;
                float3 p;
                if (TSMPTryGetVector3Array(_Field.x, _Field.y, hash, raw) &&
                    TSMPTryReadVector3At(raw, 7u, p)) return float4(p, 13);
                return -1;
            }
            ENDCG
        }
    }
}
