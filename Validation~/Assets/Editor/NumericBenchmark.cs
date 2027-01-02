using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using K13A.ANDC;
using K13A.TSMP;
using K13A.TSMP.Compression;
using K13A.TSMP.Udon;
using UnityEditor;
using UnityEngine;
using static IntegrationProbe;
using Debug = UnityEngine.Debug;

public static class NumericBenchmark
{
    private const int Samples = 1200;
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    public static void Run()
    {
        Compare("raw", null);
        var profile = ScriptableObject.CreateInstance<ANDCFieldCompression>();
        Compare("default", profile);
        profile.range = Vector2.up;
        profile.maxError = .002f;
        Compare("packed", profile);
        profile.model = AssetDatabase.LoadAssetAtPath<ANDCVectorModel>("Assets/Fixtures/Lights.andc");
        Require(profile.model, "Run Prepare.ps1 with a generated Lights.andc fixture");
        CheckSchema(profile);
        Compare("model", profile);
        profile.layout = ANDCFieldLayout.BoundedCompact;
        CheckCompact(profile);
        Compare("compact", profile);
        UnityEngine.Object.DestroyImmediate(profile);
    }

    private static void CheckCompact(ANDCFieldCompression profile)
    {
        var field = new CompressionFieldDescriptor("values", NetworkValueType.Float32Array,
            new CompressableAttribute { Capacity = 128 });
        var model = profile.model;
        profile.model = null;
        Require(!profile.TryCreateContext(field, out _, out _), "missing model");
        profile.model = model;
        Require(profile.TryCreateContext(field, out var compact, out string error), error);
        using (compact)
        {
            var input = new float[128];
            Fill(input, 100);
            var packet = new byte[compact.MaxPacketSize + 7];
            Require(!compact.TryCompress(new float[127], 127, packet, 7, 141, out _), "partial input");
            Require(!compact.TryCompress(input, 128, packet, 7, 140, out _), "too small budget");
            Require(compact.TryCompress(input, 128, packet, 7, 141, out int n) && n == 141, "packed budget");
            profile.layout = ANDCFieldLayout.Standard;
            Require(profile.TryCreateContext(field, out var standard, out error), error);
            using (standard) Require(!standard.TryDecompress(packet, 7, n, out _), "wrong schema");
            profile.layout = ANDCFieldLayout.BoundedCompact;
            packet[8] ^= 1;
            Require(!compact.TryDecompress(packet, 7, n, out _), "corrupt packet");
        }
    }

    private static void CheckSchema(ANDCFieldCompression profile)
    {
        ANDCSchema Schema(NetworkValueType type, int capacity, bool exact = false) =>
            profile.CreateSchema(new CompressionFieldDescriptor("values", type,
                new CompressableAttribute { Capacity = capacity, Lossless = exact }));
        Require(Schema(NetworkValueType.Float32Array, 0)[0].capacity == 128, "automatic capacity");
        Require(Schema(NetworkValueType.Vector2Array, 64)[0].model == profile.model, "vector capacity");
        Require(!Schema(NetworkValueType.Float32Array, 128, true)[0].model, "lossless policy");
        Require(!Schema(NetworkValueType.Float32, 1)[0].model, "scalar policy");
        var bad = new CompressionFieldDescriptor("values", NetworkValueType.Float32Array,
            new CompressableAttribute { Capacity = 129 });
        Require(!profile.TryCreateContext(bad, out _, out string error) && !string.IsNullOrEmpty(error),
            "wrong model shape");
    }

    public static void Fill(float[] values, int frame)
    {
        double time = (4000 + frame) / 60.0;
        for (int i = 0; i < values.Length; i++)
        {
            double x = i * Math.PI / 64;
            values[i] = (float)(0.5 + 0.22 * Math.Sin(x - time) + 0.13 * Math.Cos(3 * x + 1.7 * time)
                + 0.07 * Math.Sin(5 * x - .6 * time) + .05 * Math.Cos(.4 * time));
        }
        if (frame % 25 == 0) values[4] += .04f;
        if (frame % 100 == 0)
            for (int i = 0; i < values.Length; i++) values[i] = (float)(.5 + .49 * Math.Sin(i * i + time));
    }

    internal static int[] Compare(string label, ANDCFieldCompression profile)
    {
        using var loop = new PoseLoopback();
        var tx = new GameObject("TX").AddComponent<NumericSource>();
        var rx = new GameObject("RX").AddComponent<NumericSource>();
        tx.fieldCompression.profile = rx.fieldCompression.profile = profile;
        tx.fieldCompression.mode = rx.fieldCompression.mode =
            profile ? FieldCompressionMode.Profile : FieldCompressionMode.None;
        loop.Bind(new TSMPNetworkBehaviour[] { tx }, new TSMPNetworkBehaviour[] { rx });
        var senders = new List<TSMPNetworkBehaviour> { tx };
        var rpcs = new List<EncoderNativeFrameBuilder.QueuedRpc>();
        var metadata = new Dictionary<Type, TransSyncMetadata.Cache>();
        var state = new EncoderNativeSendState();
        var payload = new byte[4096];
        byte[] encoded = null;
        int offset = 0, start = -1, fields = 0;
        var type = typeof(TSMPDecoder);
        var apply = (Func<bool>)type.GetMethod("ApplyNetworkFrame", Private)
            .CreateDelegate(typeof(Func<bool>), loop.Decoder);
        type.GetField("_payloadBytes", Private).SetValue(loop.Decoder, payload);
        var size = type.GetField("_payloadDataBytes", Private);
        long send = 0, receive = 0;
        float worst = 0;
        int sum = 0;
        var sizes = new int[Samples];
        for (int step = 0; step < 128 + Samples; step++)
        {
            int frame = step - 128;
            Fill(tx.values, frame);
            double now = step / 60d;
            long before = Stopwatch.GetTimestamp();
            bool built = EncoderNativeFrameBuilder.BuildNetworkPayload(senders, rpcs, metadata, ref payload,
                ref encoded, ref offset, ref start, ref fields, (uint)step, payload.Length, out _, out _,
                out _, out int length, out string error, state, now);
            state.Commit(payload, now);
            long sent = Stopwatch.GetTimestamp();
            Require(built && state.WrittenCount == 1 && state.DeferredCount == 0, error);
            Require(payload[1] == (profile ? 1 : 0), "Unexpected standard fallback");
            size.SetValue(loop.Decoder, length);
            long receiving = Stopwatch.GetTimestamp();
            bool valid = apply();
            long received = Stopwatch.GetTimestamp();
            Require(valid && loop.Decoder.lastAppliedVariableCount == 1 && rx.values.Length == 128, "apply");
            if (frame < 0) continue;
            send += sent - before;
            receive += received - receiving;
            sizes[frame] = length;
            sum += length;
            for (int i = 0; i < tx.values.Length; i++)
                worst = Mathf.Max(worst, Mathf.Abs(tx.values[i] - rx.values[i]));
        }
        state.Reset();
        UnityEngine.Object.DestroyImmediate(tx.gameObject);
        UnityEngine.Object.DestroyImmediate(rx.gameObject);
        Array.Sort(sizes);
        double us = 1e6 / Stopwatch.Frequency / Samples;
        Debug.Log($"ANDC numeric {label} frames={Samples} min/mean/p95/p99/max={sizes[0]}/{(double)sum/Samples:F2}/" +
            $"{sizes[1139]}/{sizes[1187]}/{sizes[1199]} worst={worst:F7} txUs={send*us:F2} rxUs={receive*us:F2}");
        Require(worst <= (profile ? profile.maxError : 0), "Error bound exceeded");
        return sizes;
    }
}
