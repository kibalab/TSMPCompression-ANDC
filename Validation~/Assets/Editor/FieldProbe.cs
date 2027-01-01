using System;
using System.Collections.Generic;
using System.Linq;
using K13A.TSMP;
using K13A.TSMP.Compression;
using K13A.TSMP.Udon;
using UnityEngine;
using static IntegrationProbe;

public static class FieldProbe
{
    public static void Run() => PoseLoopback.Enter("Fields");

    private static void Types()
    {
        var profile = CompressionProviders.FindDefault<TSMPFieldCompression>("com.kibalab.andc");
        Require(profile is ANDCFieldCompression, "ANDC provider");
        object[] values =
        {
            true, int.MinValue, 1.5f, Vector2.down, Vector3.left, Quaternion.Euler(1, 2, 3),
            "Test\uD83D\uDC41", new byte[] { 0, 255 }, new[] { true, false },
            new[] { int.MaxValue, -1 }, new[] { .25f, -1f }, new[] { Vector2.right },
            new[] { Vector3.one }, new[] { Quaternion.identity }, new[] { "a", "", "\uAC00" }
        };
        for (int i = 0; i < values.Length; i++)
        {
            var field = new CompressionFieldDescriptor("exact", (NetworkValueType)(i + 1),
                new CompressableAttribute { Lossless = true });
            Require(profile.TryCreateContext(field, out var tx, out string error), error);
            Require(profile.TryCreateContext(field, out var rx, out error), error);
            using (tx)
            using (rx)
            {
                var packet = new byte[tx.MaxPacketSize + 7];
                object input = values[i];
                Require(tx.TryCompress(input, input is Array a ? a.Length : 1, packet, 7, tx.MaxPacketSize,
                    out int length), "encode " + field.Type);
                Require(rx.TryDecompress(packet, 7, length, out object result), "decode " + field.Type);
                Require(result.GetType() == input.GetType() && (input is Array array ?
                    array.Cast<object>().SequenceEqual(((Array)result).Cast<object>()) : input.Equals(result)),
                    "lossless " + field.Type);
                packet[6 + length] ^= 1;
                Require(!rx.TryDecompress(packet, 7, length, out _), "CRC " + field.Type);
            }
        }
        Debug.Log("ANDC 15 field types passed lossless roundtrip and corruption rejection");
    }

    public static IEnumerator<int> Check()
    {
        Types();
        using var loop = new PoseLoopback();
        var a = new GameObject("source").AddComponent<FieldSource>();
        var b = new GameObject("target").AddComponent<FieldSource>();
        loop.Bind(new TSMPNetworkBehaviour[] { a }, new TSMPNetworkBehaviour[] { b });
        var options = new FieldCompressionOverride { key = "positions" };
        a.fieldCompression.fields = new[] { options };
        a.flags = Enumerable.Range(0, 128).Select(i => i % 3 == 0).ToArray();
        int standard = 0;
        for (int step = 0; step < 8; step++)
        {
            a.positions = Enumerable.Range(0, step == 7 ? 12 : 32)
                .Select(i => new Vector3(i * .12f, step + .001f, -1.33f)).ToArray();
            a.cue = step + 100;
            a.fieldCompression.mode = step == 0 ? FieldCompressionMode.None : FieldCompressionMode.Default;
            options.mode = step == 2 ? FieldCompressionMode.None : FieldCompressionMode.Default;
            options.maxBytes = step == 3 ? 30 : 0;
            b.fieldCompression.mode = step == 4 ? FieldCompressionMode.None : FieldCompressionMode.Default;
            b.receiveInterpolation = step == 5 ? ReceiveInterpolationMode.None : ReceiveInterpolationMode.Discrete;
            if (step == 6) loop.Decoder._InvalidateBindingCache();
            int previous = b.callbacks;
            var old = b.first;
            var pass = loop.Roundtrip();
            while (pass.MoveNext()) yield return 0;
            Debug.Log($"ANDC fields step={step} bytes={loop.Encoder.payloadBytes} applied={loop.Decoder.lastAppliedVariableCount} callbacks={b.callbacks}");
            if (step == 0) standard = loop.Encoder.payloadBytes;
            if (step == 1) Require(loop.Encoder.payloadBytes < standard, "no compression");
            Require(b.cue == (step == 5 ? 104 : a.cue), "unmarked " + step);
            Require(a.flags.SequenceEqual(b.flags), "flags");
            if (step >= 3 && step <= 5)
            {
                Require(b.callbacks == previous && b.first == old && b.positions[0] == old, "skip " + step);
                continue;
            }
            Require(b.callbacks == previous + 1 && b.first == b.positions[0] &&
                b.positions.Length == a.positions.Length, "restoration " + step);
            for (int i = 0; i < a.positions.Length; i++)
            {
                Vector3 delta = b.positions[i] - a.positions[i];
                Require(Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y), Mathf.Abs(delta.z)) <= 0.0005f, "max error");
            }
        }
        Debug.Log("ANDC typed TransSync loopback passed");
    }
}
