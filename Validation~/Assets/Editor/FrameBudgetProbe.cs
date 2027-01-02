using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using K13A.ANDC;
using K13A.TSMP;
using K13A.TSMP.Udon;
using UnityEngine;
using static IntegrationProbe;
using Object = UnityEngine.Object;

public static class FrameBudgetProbe
{
    public static void Run()
    {
        var profile = Profile();
        var model = profile.model;
        var layout = profile.GetReceiveLayout(HumanoidRootSyncSpace.Local);
        Require(profile.TryCreateContext(layout, out var decoder, out var error), error);
        var rigs = new List<TSMPNetworkBehaviour>();
        var transforms = new Transform[4, model.JointCount];
        for (int i = 0; i < 4; i++)
        {
            var rig = PoseLoopback.Rig();
            rig.compression = profile;
            rig.networkId = (ushort)(i + 1);
            rig.sendMode = SendMode.Always;
            rig.rootSyncSpace = HumanoidRootSyncSpace.Local;
            rig.fallbackToStandard = false;
            rigs.Add(rig);
            for (int j = 0; j < model.JointCount; j++)
                transforms[i, j] = rig.animator.GetBoneTransform(model.Joint(j));
        }
        var pose = new PoseData(layout);
        using var reader = new BinaryReader(File.OpenRead("Assets/Fixtures/holdout.andcposes"));
        Require(reader.ReadUInt32() == 0x50444e41 && reader.ReadInt32() == model.JointCount, "fixture");
        for (int j = 0; j < model.JointCount; j++) Require(reader.ReadByte() == (byte)model.Joint(j), "layout");
        long first = reader.BaseStream.Position;
        var setting = typeof(EncoderNativeSendState).GetProperty("FitRemainingPayload");
        Require(setting != null, "Update TSMP Core to a version with Fit Remaining Payload");
        foreach (int budget in new[] { 1024, 600, 560 })
        foreach (bool fit in new[] { false, true })
        {
            reader.BaseStream.Position = first;
            const int samples = 1200;
            var state = new EncoderNativeSendState();
            setting.SetValue(state, fit);
            var cache = new Dictionary<Type, TransSyncMetadata.Cache>();
            byte[] payload = new byte[2048], encoded = null;
            int offset = 0, start = -1, count = 0, sent = 0, full = 0, peak = 0;
            long ticks = 0;
            float worst = 0;
            for (int step = -64; step < samples; step++)
            {
                for (int j = 0; j < model.JointCount; j++)
                {
                    var rotation = new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    for (int k = 0; k < rigs.Count; k++) transforms[k, j].localRotation = rotation;
                }
                long before = Stopwatch.GetTimestamp();
                bool ok = EncoderNativeFrameBuilder.BuildNetworkPayload(rigs, null, cache, ref payload, ref encoded,
                    ref offset, ref start, ref count, (uint)(step + 64), budget, out int messages, out _, out _,
                    out int bytes, out error, state, (step + 64) / 60d);
                state.Commit(payload, (step + 64) / 60d);
                long elapsed = Stopwatch.GetTimestamp() - before;
                Require(ok && bytes <= budget && messages + state.DeferredCount == rigs.Count, error);
                int cursor = NetworkFrameProtocol.NetworkHeaderBytes;
                for (int m = 0; m < messages; m++)
                {
                    cursor += NetworkFrameProtocol.MessageHeaderBytes + NetworkFrameProtocol.VariableStateBodyHeaderBytes
                        + NetworkFrameProtocol.VariableValueHeaderBytes;
                    int size = payload[cursor - 2] | (payload[cursor - 1] << 8);
                    Require(size > 6 && decoder.TryDecompress(payload, cursor + 6, size - 6, pose), "decode");
                    for (int j = 0; j < model.JointCount; j++)
                        worst = Mathf.Max(worst, Angle(transforms[0, j].localRotation, pose.LocalRotations[j]));
                    cursor += size;
                }
                Require(cursor == bytes && worst <= profile.maxDegrees + .0001f, "bounds");
                if (step < 0) continue;
                sent += messages;
                if (messages == rigs.Count) full++;
                peak = Math.Max(peak, bytes);
                ticks += elapsed;
            }
            UnityEngine.Debug.Log($"ANDC budget cap={budget} fit={fit} sent={sent}/{samples * rigs.Count} full={full} " +
                $"peak={peak} txUs={ticks * 1e6 / Stopwatch.Frequency / samples:F2} maxDeg={worst:F6}");
            state.Reset();
            Require(sent > 0 && (budget != 1024 || full == samples), "unexpected skips");
        }
        decoder.Dispose();
        foreach (var rig in rigs) Object.DestroyImmediate(rig.gameObject);
        Object.DestroyImmediate(profile);
    }
}
