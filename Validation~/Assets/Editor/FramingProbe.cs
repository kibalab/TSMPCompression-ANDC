using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using K13A.ANDC;
using K13A.ANDC.Editor;
using K13A.TSMP.Compression;
using UnityEditor;
using UnityEngine;
using static IntegrationProbe;

public static class FramingProbe
{
    public static void Run()
    {
        var type = typeof(ProfileAnalyzer).Assembly.GetType("K13A.ANDC.Editor.ProfileAnalyzerWindow", true);
        var window = ScriptableObject.CreateInstance(type);
        var formats = (ProfileFraming[])type.GetField("_formats", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(window);
        var format = formats.Single(f => f.label.StartsWith("TSMP"));
        UnityEngine.Object.DestroyImmediate(window);
        var samples = new float[128];
        string path = "Temp/controls.csv";
        using (var writer = new StreamWriter(path))
            for (int i = 0; i < 1200; i++)
            {
                NumericBenchmark.Fill(samples, i);
                writer.WriteLine(string.Join(",", samples.Select(v => v.ToString("G9", CultureInfo.InvariantCulture))));
            }
        var profile = ScriptableObject.CreateInstance<ANDCFieldCompression>();
        profile.range = Vector2.up;
        profile.maxError = .002f;
        profile.model = AssetDatabase.LoadAssetAtPath<ANDCVectorModel>("Assets/Fixtures/Lights.andc");
        profile.layout = ANDCFieldLayout.BoundedCompact;
        var settings = new ProfileAnalysisSettings { framing = format, quantizeCorrections = profile.model.QuantizeCorrections };
        var result = ProfileAnalyzer.Controls(path, new[] { profile.model }, settings)[0];
        var actual = NumericBenchmark.Compare("framed", profile);
        Require(result.BaselineBytes == 537 && Math.Abs(result.MeanFramedBytes - actual.Average()) < .0001 &&
            result.PeakBytes + result.FramingBytes == actual.Last() &&
            result.P99Bytes + result.FramingBytes == actual[1187], "Control framing");
        UnityEngine.Object.DestroyImmediate(profile);

        settings.packetLimit = 160;
        var group = ModelSelectionProbe.Group(false);
        var pose = ProfileAnalyzer.Poses("Assets/Fixtures/generalization.andcposes",
            new[] { group.model }.Concat(group.alternatives).ToArray(), settings)[0];
        Require(pose.Accepted == 6179 && pose.BaselineBytes == 358 && pose.PeakBytes + pose.FramingBytes == 190, "Pose framing");
        UnityEngine.Object.DestroyImmediate(group);
        Debug.Log($"ANDC framing controls mean={result.MeanFramedBytes:F2} peak={actual.Last()} pose mean={pose.MeanFramedBytes:F2} peak=190");
    }
}
