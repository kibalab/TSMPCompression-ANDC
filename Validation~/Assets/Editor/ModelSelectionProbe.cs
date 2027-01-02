using System;
using System.Diagnostics;
using System.IO;
using K13A.ANDC;
using K13A.TSMP;
using K13A.TSMP.Compression;
using K13A.TSMP.Udon;
using UnityEditor;
using UnityEngine;
using static IntegrationProbe;
using Debug = UnityEngine.Debug;

public static class ModelSelectionProbe
{
    public static ANDCPoseCompression Group(bool reverse)
    {
        var profile = Profile();
        var extended = AssetDatabase.LoadAssetAtPath<ANDCModel>("Assets/Fixtures/Extended128.andc");
        var calibrated = AssetDatabase.LoadAssetAtPath<ANDCModel>("Assets/Fixtures/Calibrated128.andc");
        Require(extended && calibrated, "Prepare the two additional pose models");
        profile.alternatives = new[] { extended, calibrated };
        if (reverse) (profile.model, profile.alternatives[1]) = (calibrated, profile.model);
        return profile;
    }

    public static void Run()
    {
        var receiver = Group(true);
        var sender = Group(false);
        var layout = sender.GetReceiveLayout(HumanoidRootSyncSpace.Local);
        var world = sender.CreateSchema(HumanoidRootSyncSpace.World);
        Require(world.CandidateCount == 3 && world[0].key == "hips.world", "world space");
        sender.alternatives[0] = sender.model;
        Require(!sender.TryCreateContext(layout, out _, out _), "duplicate predictor accepted");
        sender.alternatives[0] = null;
        Require(!sender.TryCreateContext(layout, out _, out _), "missing predictor accepted");
        sender = Group(false);
        var extended = Profile();
        extended.model = sender.alternatives[0];
        Require(receiver.TryCreateContext(layout, out var rx, out string error), error);
        using (rx)
        {
            foreach (int limit in new[] { 0, 160 })
            {
                Measure(Profile(), rx, layout, limit);
                Measure(extended, rx, layout, limit);
                sender.selectionInterval = 30;
                Measure(sender, rx, layout, limit);
                sender.selectionInterval = 1;
                Measure(sender, rx, layout, limit);
            }
        }
    }

    private static void Measure(ANDCPoseCompression profile, PoseCompressionContext receiver,
        PoseLayout layout, int limit)
    {
        var schema = profile.CreateSchema(layout.RootSpace);
        Require(profile.TryCreateContext(layout, out var encoder, out string error), error);
        using var tx = encoder;
        using var reader = new BinaryReader(File.OpenRead("Assets/Fixtures/generalization.andcposes"));
        Require(reader.ReadUInt32() == 0x50444e41 && reader.ReadInt32() == layout.Count, "capture");
        for (int j = 0; j < layout.Count; j++) Require(reader.ReadByte() == (byte)profile.model.Joint(j), "joint order");
        long start = reader.BaseStream.Position;
        int frames = checked((int)((reader.BaseStream.Length - start) / (16 * layout.Count)));
        Require(frames >= 64, "empty capture");
        int budget = limit == 0 ? tx.MaxPacketSize : limit;
        var bytes = new byte[budget + 8];
        var pose = new PoseData(layout) { RootPosition = Vector3.up, RootRotation = Quaternion.identity };
        var decoded = new PoseData(layout);
        long ticks = 0;
        int accepted = 0, peak = 0, total = 0;
        var wins = new int[schema.CandidateCount];
        float worst = 0;
        for (int i = -64; i < frames; i++)
        {
            if (i == 0) reader.BaseStream.Position = start;
            for (int j = 0; j < layout.Count; j++)
                pose.LocalRotations[j] = new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            bytes[5] = bytes[budget + 6] = 0xa5;
            long before = Stopwatch.GetTimestamp();
            bool ok = tx.TryCompress(pose, bytes, 6, budget, out int size);
            long elapsed = Stopwatch.GetTimestamp() - before;
            if (i < 0) continue;
            ticks += elapsed;
            Require(bytes[5] == 0xa5 && bytes[budget + 6] == 0xa5 && size <= budget, "slice");
            if (!ok) { Require(size == 0, "failed write"); continue; }
            int selected = 0;
            while (schema.Candidate(selected).Fingerprint != BitConverter.ToUInt64(bytes, 6)) selected++;
            wins[selected]++;
            Require(receiver.TryDecompress(bytes, 6, size, decoded), "reordered receiver");
            for (int j = 0; j < layout.Count; j++)
                worst = Mathf.Max(worst, Angle(decoded.LocalRotations[j], pose.LocalRotations[j]));
            total += size;
            peak = Math.Max(peak, size);
            accepted++;
        }
        Require(accepted > 0 && worst < .2501f && (limit != 0 || accepted == frames), "bounds");
        if (wins.Length > 1) Require(accepted == frames && wins[1] > 0, "alternative not used or rejected");
        Debug.Log($"ANDC selection {profile.model.name} models={wins.Length} interval={profile.selectionInterval} cap={limit} " +
                  $"accepted={accepted}/{frames} mean={total / (double)accepted:F2} peak={peak} " +
                  $"us={ticks * 1e6 / Stopwatch.Frequency / frames:F2} worst={worst:F6} wins={string.Join("/", wins)}");
    }
}
