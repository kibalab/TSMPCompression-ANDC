using System;
using System.Collections.Generic;
using System.Linq;
using K13A.TSMP;
using K13A.TSMP.Compression;
using K13A.TSMP.Udon;
using UnityEngine;
using static IntegrationProbe;

public static class ArrayProbe
{
    public static void Run() => PoseLoopback.Enter("Arrays");

    private static TSMPNetworkBlendShapesSync Face(int count)
    {
        var go = new GameObject("Face");
        var renderer = go.AddComponent<SkinnedMeshRenderer>();
        var mesh = new Mesh { vertices = new[] { Vector3.zero } };
        for (int i = 0; i < 64; i++)
            mesh.AddBlendShapeFrame("Shape" + i, 100, new[] { Vector3.one }, null, null);
        renderer.sharedMesh = mesh;
        var sync = go.AddComponent<TSMPNetworkBlendShapesSync>();
        sync.targetRenderer = renderer;
        sync.blendShapeIndices = Enumerable.Range(0, count).ToArray();
        return sync;
    }

    private static TSMPNetworkTransformArraySync Objects(int count)
    {
        var sync = new GameObject("Array").AddComponent<TSMPNetworkTransformArraySync>();
        sync.targets = Enumerable.Range(0, count).Select(i => new GameObject("Object" + i).transform).ToArray();
        return sync;
    }

    public static IEnumerator<int> Check()
    {
        using var loop = new PoseLoopback();
        var a = Face(64);
        var b = Face(63);
        b.targetRenderer.SetBlendShapeWeight(63, 97);
        var x = Objects(16);
        var y = Objects(16);
        var profile = ScriptableObject.CreateInstance<ANDCArrayCompression>();
        loop.Bind(new TSMPNetworkBehaviour[] { a, x }, new TSMPNetworkBehaviour[] { b, y });
        for (int step = 0; step < 3; step++)
        {
            if (step == 1)
            {
                a.compression = b.compression = x.compression = y.compression = profile;
                foreach (var target in y.targets)
                {
                    target.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    target.localScale = Vector3.one;
                }
            }
            if (step == 2)
            {
                a.blendShapeIndices = new[] { 0 };
                x.packetByteLimit = 20;
            }
            int sample = step == 0 ? 1 : step;
            for (int i = 0; i < 64; i++)
                a.targetRenderer.SetBlendShapeWeight(i, i + sample + 0.25f);
            for (int i = 0; i < x.targets.Length; i++)
            {
                var item = x.targets[i];
                item.localPosition = new Vector3(0.003f + i, -1, sample);
                item.localRotation = Quaternion.Euler(i, 5, sample);
                item.localScale = Vector3.one * (1 + 0.01f * i);
            }
            var pass = loop.Roundtrip();
            while (pass.MoveNext()) yield return 0;
            Debug.Log($"ANDC arrays step={step} blend={a.encodedBlendShapeBytes} transforms={x.encodedBytes} total={loop.Encoder.payloadBytes} {a.lastCompressionError} {x.lastCompressionError}");
            Require(b.targetRenderer.GetBlendShapeWeight(63) == 97, "unselected key changed");
            Require(b.blendShapeBytes[0] == (step == 1 ? 128 : 1), "shape format");
            Require(Mathf.Abs(b.targetRenderer.GetBlendShapeWeight(0) - (step == 1 ? 1.25f : sample)) < 0.101f, "weight");
            if (step == 2)
            {
                Require(x.encodedBytes == -1 && Mathf.Abs(y.targets[0].localPosition.z - 1) < 0.002f, "budget");
                continue;
            }
            Require(y.transformBytes[0] == (step == 1 ? 128 : 1), "transform format");
            for (int i = 0; i < x.targets.Length; i++)
            {
                Require(Vector3.Distance(x.targets[i].localPosition, y.targets[i].localPosition) < 0.002f, "position");
                Require(Vector3.Distance(x.targets[i].localScale, y.targets[i].localScale) < 0.002f, "scale");
                Require(Angle(x.targets[i].localRotation, y.targets[i].localRotation) < 0.251f, "angle");
            }
            if (step == 0) continue;
            b.targetRenderer.SetBlendShapeWeight(0, 90);
            b.blendShapeBytes[20] ^= 1;
            b.OnTSMPVariableReceived();
            Require(b.targetRenderer.GetBlendShapeWeight(0) == 90 && b.lastCompressionError != null, "blend CRC");
            b.blendShapeBytes[20] ^= 1;
            b.OnTSMPVariableReceived();
            Require(Mathf.Abs(b.targetRenderer.GetBlendShapeWeight(0) - 1.25f) < 0.101f &&
                b.lastCompressionError == null, "blend recovery");
            y.targets[0].localPosition = Vector3.zero;
            var targets = y.targets;
            y.targets = targets.Take(15).ToArray();
            y.OnTSMPVariableReceived();
            Require(y.targets[0].localPosition == Vector3.zero, "mismatched length");
            y.targets = targets;
            y.transformBytes[20] ^= 1;
            y.OnTSMPVariableReceived();
            Require(y.targets[0].localPosition == Vector3.zero, "CRC");
            y.transformBytes[20] ^= 1;
            y.OnTSMPVariableReceived();
        }
        CheckLossless(profile);
        Debug.Log("ANDC array loopback passed");
    }

    private static void CheckLossless(ANDCArrayCompression profile)
    {
        profile.lossless = true;
        profile.Invalidate();
        var input = new Array[]
        {
            new[] { 123, 456 }, new[] { true, false }, new byte[] { 255, 10 },
            new[] { 250.5f, 0.123f }, new[] { Vector2.up, Vector2.left },
            new[] { Vector3.down, Vector3.one }, new[] { Quaternion.Euler(11, 60, 9), Quaternion.identity }
        };
        var output = input.Select(a => Array.CreateInstance(a.GetType().GetElementType(), 2)).ToArray();
        using var tx = new ArrayStream(profile, "custom", input);
        using var rx = new ArrayStream(profile, "custom", output);
        int length = tx.Encode(2, 0, out var packet);
        Require(length > 0 && rx.Decode(packet, length) == 2, "lossless packet " + tx.Error + rx.Error);
        for (int i = 0; i < input.Length; i++)
            Require(input[i].Cast<object>().SequenceEqual(output[i].Cast<object>()), "lossless column " + i);
    }
}
