Shader "Hidden/TSMP/ANDC Validate Pose"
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
            #include "TSMPANDC.cginc"
            float4 _Field;

            float4 frag(v2f_customrendertexture i) : SV_Target
            {
                TSMPByteView v;
                uint hash = (uint)_Field.z | ((uint)_Field.w << 16);
                if (!TSMPTryGetBytes((uint)_Field.x, (uint)_Field.y, hash, v)) return 0;
                if (TSMPReadByte(v, 0u) == 4u) return float4(v.channel, v.offset, v.length, 4);
                ANDCView frame;
                if (!TSMPANDCTryOpen(v, frame)) return -1;
                if (!ANDCCheckCrc(frame)) return -1;
                return float4(v.channel, v.offset, v.length, 1);
            }
            ENDCG
        }
    }
}
