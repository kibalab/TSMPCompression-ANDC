using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using K13A.TSMP;
using K13A.TSMP.Udon;
using Unity.Profiling;
using UnityEngine;
using static IntegrationProbe;
using Debug = UnityEngine.Debug;

public static class FieldBenchmark
{
    private const int Warmup = 128;
    private const int Samples = 4096;
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    public static void Run()
    {
        using var monitor = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Alloc", 2048,
            ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.WrapAroundWhenCapacityReached);
        monitor.Stop();
        monitor.Reset();
        monitor.Start();
        for (int i = 0; i < 8; i++) GC.KeepAlive(new byte[65536]);
        monitor.Stop();
        Debug.Log($"ANDC allocation calibration events={monitor.Count} units={monitor.UnitType}");
        Require(monitor.Count == 8, "GC.Alloc calibration");
        using var loop = new PoseLoopback();
        var tx = new GameObject("TX").AddComponent<FieldSource>();
        var rx = new GameObject("RX").AddComponent<FieldSource>();
        loop.Bind(new TSMPNetworkBehaviour[] { tx }, new TSMPNetworkBehaviour[] { rx });
        tx.flags = new bool[128];
        for (int i = 0; i < tx.flags.Length; i++) tx.flags[i] = i % 3 == 0;
        foreach (int count in new[] { 4, 32, 128 })
        {
            tx.positions = new Vector3[count];
            Compare(tx, rx, loop.Decoder, FieldCompressionMode.None, monitor);
            Compare(tx, rx, loop.Decoder, FieldCompressionMode.Default, monitor);
        }
    }

    private static void Compare(FieldSource tx, FieldSource rx, TSMPDecoder decoder, FieldCompressionMode mode, ProfilerRecorder monitor)
    {
        tx.fieldCompression.mode = mode;
        var senders = new List<TSMPNetworkBehaviour> { tx };
        var rpcs = new List<EncoderNativeFrameBuilder.QueuedRpc>();
        var metadata = new Dictionary<Type, TransSyncMetadata.Cache>();
        var state = new EncoderNativeSendState();
        var payload = new byte[4096];
        byte[] encoded = null;
        int offset = 0, start = -1, fields = 0;
        var type = typeof(TSMPDecoder);
        var apply = (Func<bool>)type.GetMethod("ApplyNetworkFrame", Private).CreateDelegate(typeof(Func<bool>), decoder);
        type.GetField("_payloadBytes", Private).SetValue(decoder, payload);
        var size = type.GetField("_payloadDataBytes", Private);
        long txTicks = 0, rxTicks = 0, txEvents = 0, rxEvents = 0;
        int bytes = 0, misses = 0, previousSize = 0;
        float worst = 0;
        for (int frame = 0; frame < Warmup + Samples; frame++)
        {
            tx.cue = frame;
            for (int i = 0; i < tx.positions.Length; i++)
            {
                float t = .01f * frame + i;
                tx.positions[i] = new Vector3(Mathf.Sin(t), Mathf.Cos(t), i * .125f);
            }
            monitor.Reset();
            monitor.Start();
            long before = Stopwatch.GetTimestamp();
            bool ok = EncoderNativeFrameBuilder.BuildNetworkPayload(senders, rpcs, metadata, ref payload,
                ref encoded, ref offset, ref start, ref fields, (uint)frame, 4096, out _, out _, out _,
                out int length, out string error, state, frame / 60d);
            state.Commit(payload, frame / 60d);
            long sent = Stopwatch.GetTimestamp();
            monitor.Stop();
            int allocatedTx = monitor.Count;
            Require(ok, error);
            if (previousSize != length)
            {
                size.SetValue(decoder, length);
                previousSize = length;
            }
            if (payload[1] != (mode == FieldCompressionMode.None ? 0 : 1)) throw new Exception("network minor");
            int previous = rx.callbacks;
            monitor.Reset();
            monitor.Start();
            long receiving = Stopwatch.GetTimestamp();
            bool valid = apply();
            long received = Stopwatch.GetTimestamp();
            monitor.Stop();
            int allocatedRx = monitor.Count;
            if (frame < Warmup) continue;
            txTicks += sent - before;
            rxTicks += received - receiving;
            txEvents += allocatedTx;
            rxEvents += allocatedRx;
            bytes += length;
            if (!valid || state.WrittenCount != 3 || decoder.lastAppliedVariableCount != 3 ||
                rx.cue != frame || rx.callbacks != previous + 1 || rx.positions.Length != tx.positions.Length)
            {
                misses++;
                continue;
            }
            for (int i = 0; i < tx.positions.Length; i++)
            {
                Vector3 error3 = tx.positions[i] - rx.positions[i];
                worst = Mathf.Max(worst, Mathf.Abs(error3.x));
                worst = Mathf.Max(worst, Mathf.Abs(error3.y));
                worst = Mathf.Max(worst, Mathf.Abs(error3.z));
            }
        }
        state.Reset();
        double us = 1000000d / Stopwatch.Frequency / Samples;
        Debug.Log($"ANDC benchmark mode={mode} n={tx.positions.Length} samples={Samples} bytes={bytes/(double)Samples:F2} " +
            $"txUs={txTicks*us:F2} rxUs={rxTicks*us:F2} txEvents={txEvents/(double)Samples:F2} " +
            $"rxEvents={rxEvents/(double)Samples:F2} misses={misses} maxError={worst:F8}");
        Require(misses == 0 && worst <= .0005f, "field benchmark");
    }
}
