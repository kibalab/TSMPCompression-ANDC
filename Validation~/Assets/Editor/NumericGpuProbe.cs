using System.Collections.Generic;
using K13A.ANDC;
using K13A.TSMP;
using K13A.TSMP.Compression;
using K13A.TSMP.Udon;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static IntegrationProbe;

public static class NumericGpuProbe
{
    public static void Run() => PoseLoopback.Enter("Numeric");
    public static void Multi() => PoseLoopback.Enter("MultiNumeric");

    public static IEnumerator<int> Check(bool multi = false)
    {
        using var loop = new PoseLoopback();
        loop.Decoder.shaderChannel = ShaderReceiveChannel.Channel0;
        var tx = new GameObject("TX").AddComponent<NumericSource>();
        var rx = new GameObject("RX").AddComponent<NumericSource>();
        var profile = ScriptableObject.CreateInstance<ANDCFieldCompression>();
        profile.range = Vector2.up;
        profile.maxError = .002f;
        profile.model = AssetDatabase.LoadAssetAtPath<ANDCVectorModel>("Assets/Fixtures/Lights.andc");
        Require(profile.model, "Missing Lights.andc");
        var receiver = Object.Instantiate(profile);
        if (multi)
        {
            receiver.model = AssetDatabase.LoadAssetAtPath<ANDCVectorModel>("Assets/Fixtures/ChannelLights.andc");
            Require(receiver.model, "Missing ChannelLights.andc");
            receiver.alternatives = new[] { profile.model };
            profile.alternatives = new[] { receiver.model };
        }
        tx.fieldCompression.profile = profile;
        rx.fieldCompression.profile = receiver;
        tx.fieldCompression.mode = rx.fieldCompression.mode = FieldCompressionMode.Profile;
        loop.Bind(new TSMPNetworkBehaviour[] { tx }, new TSMPNetworkBehaviour[] { rx });
        var field = TransSyncMetadata.GetOrCreate(null, typeof(NumericSource)).Fields[0];
        var shader = Shader.Find("Hidden/TSMP/Numeric Probe");
        Require(shader && shader.isSupported && !ShaderUtil.ShaderHasError(shader), "numeric shader");
        var material = new Material(shader);
        material.SetVector("_Hash", new Vector4(field.VariableHash & 65535, field.VariableHash >> 16, 0, 0));
        var target = RenderTexture.GetTemporary(128, 1, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear);
        try
        {
            foreach (var layout in new[] { ANDCFieldLayout.Standard, ANDCFieldLayout.BoundedCompact })
            {
                if (multi && layout != ANDCFieldLayout.BoundedCompact) continue;
                profile.layout = receiver.layout = layout;
                profile.Invalidate();
                receiver.Invalidate();
                var schema = receiver.CreateShaderLayout(
                    new CompressionFieldDescriptor(field.Key, field.ValueType, field.Compression));
                material.SetTexture("_ANDCSchema", schema);
                foreach (int frame in new[] { 1, 25, 100, 101 })
                {
                    NumericBenchmark.Fill(tx.values, frame);
                    var pass = loop.Roundtrip();
                    while (pass.MoveNext()) yield return 0;
                    yield return 0;
                    Graphics.Blit(null, target, material);
                    var read = AsyncGPUReadback.Request(target);
                    read.WaitForCompletion();
                    Require(!read.hasError && loop.Decoder.lastAppliedVariableCount == 1, "readback");
                    var gpu = read.GetData<float>();
                    float worst = 0;
                    for (int i = 0; i < 128; i++)
                    {
                        float error = Mathf.Abs(gpu[i] - tx.values[i]);
                        Require(error <= .002f && Mathf.Abs(gpu[i] - rx.values[i]) < .00001f,
                            $"GPU mismatch {layout} frame={frame} index={i} tx={tx.values[i]} rx={rx.values[i]} gpu={gpu[i]}");
                        worst = Mathf.Max(worst, error);
                    }
                    Debug.Log($"ANDC numeric GPU {layout} frame={frame} bytes={loop.Encoder.payloadBytes} worst={worst:F7}");
                }
                Object.DestroyImmediate(schema);
            }
        }
        finally
        {
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(material);
            Object.DestroyImmediate(profile);
            Object.DestroyImmediate(receiver);
            Object.DestroyImmediate(tx.gameObject);
            Object.DestroyImmediate(rx.gameObject);
        }
    }
}
