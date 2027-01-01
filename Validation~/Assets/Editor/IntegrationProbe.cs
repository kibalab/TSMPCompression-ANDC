using System;
using System.IO;
using System.Linq;
using K13A.ANDC;
using K13A.TSMP;
using K13A.TSMP.Compression;
using K13A.TSMP.Udon;
using UnityEditor;
using UnityEngine;

public static class IntegrationProbe
{
    public static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public static ANDCPoseCompression Profile()
    {
        var profile = ScriptableObject.CreateInstance<ANDCPoseCompression>();
        profile.model = AssetDatabase.LoadAssetAtPath<ANDCModel>("Assets/Fixtures/Linear128.andc");
        Require(profile.model, "ANDC model");
        return profile;
    }

    public static float Angle(Quaternion a, Quaternion b)
    {
        var q = Quaternion.Inverse(a) * b;
        return 2 * Mathf.Atan2(new Vector3(q.x, q.y, q.z).magnitude, Mathf.Abs(q.w)) * Mathf.Rad2Deg;
    }

    public static void Run()
    {
        CheckInspector();
        var profile = Profile();
        var model = profile.model;
        int n = model.JointCount;
        var bones = Enumerable.Range(0, n).Select(model.Joint).ToArray();
        var layout = new PoseLayout(bones, HumanoidRootSyncSpace.Local);
        var reversed = new PoseLayout(bones.Reverse().ToArray(), HumanoidRootSyncSpace.Local);
        var wrong = new PoseLayout(bones, HumanoidRootSyncSpace.World);
        Require(!profile.TryCreateContext(new PoseLayout(bones.Skip(1).ToArray(), layout.RootSpace),
            out _, out _), "mismatched rig");
        Require(profile.TryCreateContext(layout, out var tx, out var error), error);
        Require(profile.TryCreateContext(reversed, out var rx, out error), error);
        Require(profile.TryCreateContext(wrong, out var mismatch, out error), error);
        var pose = new PoseData(layout);
        var decoded = new PoseData(reversed);
        var bytes = new byte[tx.MaxPacketSize + 9];
        using var reader = new BinaryReader(File.OpenRead("Assets/Fixtures/holdout.andcposes"));
        Require(reader.ReadUInt32() == 0x50444e41 && reader.ReadInt32() == n, "fixture");
        for (int j = 0; j < n; j++) Require(reader.ReadByte() == (byte)bones[j], "joint mapping");
        int min = int.MaxValue, max = 0, sum = 0, size = 0;
        float worst = 0;
        const int frames = 180;
        for (int i = 0; i < frames; i++)
        {
            pose.RootPosition = new Vector3(4, i * 0.01f, -3);
            pose.RootRotation = Quaternion.Euler(2, i, 8);
            for (int j = 0; j < n; j++)
                pose.LocalRotations[j] = new Quaternion(reader.ReadSingle(), reader.ReadSingle(),
                    reader.ReadSingle(), reader.ReadSingle());
            Array.Fill(bytes, (byte)0xA5);
            Require(tx.TryCompress(pose, bytes, 6, tx.MaxPacketSize, out size), "encode");
            Require(bytes[5] == 0xA5 && bytes[size + 6] == 0xA5, "guard");
            Require(rx.TryDecompress(bytes, 6, size, decoded), "decode");
            Require(decoded.RootPosition.Equals(pose.RootPosition), "root");
            worst = Mathf.Max(worst, Angle(pose.RootRotation, decoded.RootRotation));
            for (int j = 0; j < n; j++)
                worst = Mathf.Max(worst, Angle(pose.LocalRotations[j], decoded.LocalRotations[n - 1 - j]));
            min = Math.Min(min, size + 6);
            max = Math.Max(max, size + 6);
            sum += size + 6;
        }
        Require(worst <= profile.maxDegrees + 0.0001f, $"angle {worst}");
        decoded.RootPosition = Vector3.zero;
        Require(!mismatch.TryDecompress(bytes, 6, size, decoded), "space");
        Require(!rx.TryDecompress(bytes, 6, size - 1, decoded), "truncated");
        foreach (int index in new[] { 10, 6 + size / 2, 6 + size - 1 })
        {
            bytes[index] ^= 1;
            Require(!rx.TryDecompress(bytes, 6, size, decoded) && decoded.RootPosition == Vector3.zero, "corrupt");
            bytes[index] ^= 1;
        }
        Array.Fill(bytes, (byte)0xA5);
        Require(!tx.TryCompress(pose, bytes, 6, 10, out size) && size == 0 && bytes.All(b => b == 0xA5), "budget");
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 32; i++)
        {
            Require(tx.TryCompress(pose, bytes, 6, tx.MaxPacketSize, out size), "warm encode");
            Require(rx.TryDecompress(bytes, 6, size, decoded), "warm decode");
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Debug.Log($"ANDC provider: {frames} frames {n} joints {min}/{(float)sum / frames:F2}/{max} B including envelope, max {worst:F5} deg, GC {allocated} B/32 roundtrips");
        Require(allocated == 0, "warm managed allocation");
        tx.Dispose();
        rx.Dispose();
        mismatch.Dispose();
        UnityEngine.Object.DestroyImmediate(profile);
    }

    private static void CheckInspector()
    {
        Require(TypeCache.GetTypesDerivedFrom<TSMPPoseCompression>().Contains(typeof(ANDCPoseCompression)), "discovery");
        var go = new GameObject("Profile selection");
        string path = AssetDatabase.GenerateUniqueAssetPath("Assets/Fixtures/Profile.asset");
        try
        {
            var sync = go.AddComponent<TSMPNetworkHumanoidPoseSync>();
            Require(!sync.compression && sync.packetByteLimit == 0 && sync.fallbackToStandard, "legacy defaults");
            var profile = Profile();
            AssetDatabase.CreateAsset(profile, path);
            Require(AssetDatabase.FindAssets("t:TSMPPoseCompression").Contains(AssetDatabase.AssetPathToGUID(path)), "dropdown");
            using var owner = new SerializedObject(sync);
            owner.FindProperty("compression").objectReferenceValue = profile;
            owner.ApplyModifiedPropertiesWithoutUndo();
            Require(sync.compression == profile, "assignment");
            int revision = profile.Revision;
            using var props = new SerializedObject(profile);
            props.FindProperty("maxDegrees").floatValue = 0.5f;
            props.ApplyModifiedPropertiesWithoutUndo();
            Require(profile.Revision != revision, "invalidate");
            Debug.Log("ANDC Inspector: discovery, asset lookup, assignment and invalidation passed");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            AssetDatabase.DeleteAsset(path);
        }
    }
}
