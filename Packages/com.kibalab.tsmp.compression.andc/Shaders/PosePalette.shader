Shader "Hidden/TSMP/ANDC Pose Palette"
{
    Properties
    {
        _Validated ("Validated pose", 2D) = "black" {}
        _ANDCSchema ("Schema", 2D) = "black" {}
        _Joints ("Joint indices", 2D) = "black" {}
        _RootFlags ("Root flags", Float) = 5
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
            #include "Packages/com.kibalab.tsmp.core/Shaders/TSMPHumanoidPose.cginc"
            Texture2D<float4> _Validated, _Joints;
            float _RootFlags;

            float4 frag(v2f_customrendertexture i) : SV_Target
            {
                uint id = (uint)i.vertex.x;
                float4 check = _Validated.Load(int3(0,0,0));
                if (check.w == 0) return 0;
                float4 previous = tex2Dlod(_SelfTexture2D, float4(i.localTexcoord.xy, 0, 0));
                if (check.w < 0) return previous;
                TSMPByteView v;
                v.channel = (uint)check.x;
                v.offset = (uint)check.y;
                v.length = (uint)check.z;
                v.valueType = TSMP_TYPE_BYTES;
                if (check.w == 4) return TSMPReadStandardPose(v, id);
                ANDCView frame;
                if (!TSMPANDCTryOpen(v, frame)) return previous;
                uint field = id == 55u ? 0u : (id == 56u || id == 0u ? 1u : 2u);
                uint joint = 0u;
                if (field == 2u)
                {
                    uint code = (uint)_Joints.Load(int3(id, 0, 0)).x;
                    if (code == 0u) return 0;
                    joint = code - 1u;
                }
                ANDCFieldView f;
                float4 value;
                if (!ANDCTryField(frame, field, f) || !ANDCTryRead(f, joint, value)) return previous;
                if (!all(isfinite(value))) return previous;
                return field == 0u ? float4(value.xyz, _RootFlags) : value;
            }
            ENDCG
        }
    }
}
