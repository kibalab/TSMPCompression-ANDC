using System;
using System.Collections.Generic;
using System.Linq;
using K13A.TSMP;
using K13A.TSMP.Compression;
using K13A.TSMP.Editor;
using K13A.TSMP.Udon;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using static IntegrationProbe;

public static class PaletteProbe
{
    private const string Asset = "Assets/Fixtures/ProbeSkin.asset";
    private const HumanBodyBones Joint = HumanBodyBones.LeftHand;

    private sealed class CorruptProfile : TSMPPoseCompression
    {
        public TSMPPoseCompression source;
        public override uint FormatId => source.FormatId;

        public override bool TryCreateContext(PoseLayout layout, out PoseCompressionContext context, out string error)
        {
            if (!source.TryCreateContext(layout, out context, out error)) return false;
            context = new CorruptContext(context);
            return true;
        }
    }

    private sealed class CorruptContext : PoseCompressionContext
    {
        private readonly PoseCompressionContext _inner;
        public CorruptContext(PoseCompressionContext inner) => _inner = inner;
        public override int MaxPacketSize => _inner.MaxPacketSize;
        public override void Dispose() => _inner.Dispose();

        public override bool TryCompress(PoseData source, byte[] bytes, int offset, int capacity, out int written)
        {
            if (!_inner.TryCompress(source, bytes, offset, capacity, out written)) return false;
            bytes[offset + written - 1] ^= 1;
            return true;
        }

        public override bool TryDecompress(byte[] source, int offset, int length, PoseData destination) =>
            throw new NotSupportedException();
    }

    public static void Run() => Bake(false);
    public static void Multi() => Bake(true);

    private static void Bake(bool multi)
    {
        foreach (string shader in new[] { "Hidden/TSMP/ANDC Validate Pose", "Hidden/TSMP/ANDC Pose Palette" })
        {
            var s = Shader.Find(shader);
            Require(s && s.isSupported && !ShaderUtil.ShaderHasError(s), shader);
        }
        var rig = PoseLoopback.Rig();
        var profile = multi ? ModelSelectionProbe.Group(true) : Profile();
        var renderer = new GameObject("Weighted hand").AddComponent<SkinnedMeshRenderer>();
        renderer.transform.SetParent(rig.transform, false);
        var hand = rig.animator.GetBoneTransform(Joint);
        renderer.bones = new[] { hand };
        var weight = new BoneWeight { weight0 = 1 };
        renderer.sharedMesh = new Mesh
        {
            vertices = new[] { Vector3.zero, Vector3.right, Vector3.up },
            triangles = new[] { 0, 1, 2 },
            normals = Enumerable.Repeat(Vector3.forward, 3).ToArray(),
            tangents = Enumerable.Repeat(new Vector4(1,0,0,1), 3).ToArray(),
            uv = new[] { Vector2.zero, Vector2.right, Vector2.up },
            bindposes = new[] { hand.worldToLocalMatrix * rig.transform.localToWorldMatrix },
            boneWeights = new[] { weight, weight, weight }
        };
        renderer.sharedMaterial = new Material(Shader.Find("Standard"));
        AssetDatabase.DeleteAsset(Asset);
        AssetDatabase.DeleteAsset("Assets/Fixtures/ProbeSkin Pose.asset");
        HumanoidSkinBaker.Bake(rig.animator, renderer, 0, 1, 3, Asset, null, null, 0, profile, HumanoidRootSyncSpace.Local);
        Object.DestroyImmediate(rig.gameObject);
        Object.DestroyImmediate(profile);
        CreateFieldProbe();
        AssetDatabase.ImportAsset(Asset);
        PoseLoopback.Enter(multi ? "MultiGPU" : "GPU");
    }

    private static void CreateFieldProbe()
    {
        var profile = (ANDCFieldCompression)CompressionProviders.FindDefault<TSMPFieldCompression>("com.kibalab.andc");
        var field = TransSyncMetadata.GetOrCreate(null, typeof(FieldSource)).Fields.Single(f => f.Key == "positions");
        var layout = profile.CreateShaderLayout(new CompressionFieldDescriptor(field.Key, field.ValueType, field.Compression));
        var shader = Shader.Find("Hidden/TSMP/ANDC Field Probe");
        Require(shader && shader.isSupported && !ShaderUtil.ShaderHasError(shader), "field shader");
        var material = new Material(shader) { name = "Field Probe" };
        material.SetTexture("_ANDCSchema", layout);
        material.SetVector("_Field", new Vector4(0, 2, field.VariableHash & 65535, field.VariableHash >> 16));
        var texture = new CustomRenderTexture(1, 1, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
        {
            material = material, name = "Positions", updateMode = CustomRenderTextureUpdateMode.Realtime
        };
        AssetDatabase.AddObjectToAsset(layout, Asset);
        AssetDatabase.AddObjectToAsset(material, Asset);
        AssetDatabase.AddObjectToAsset(texture, Asset);
        AssetDatabase.SaveAssets();
    }

    private static Vector4[] Read(RenderTexture texture)
    {
        var read = AsyncGPUReadback.Request(texture, 0);
        read.WaitForCompletion();
        Require(!read.hasError, "GPU read");
        return read.GetData<Vector4>().ToArray();
    }

    private static Quaternion Rotation(Vector4 v) => new Quaternion(v.x, v.y, v.z, v.w);

    public static IEnumerator<int> Check(bool multi = false)
    {
        using var loop = new PoseLoopback();
        loop.Decoder.shaderChannel = ShaderReceiveChannel.Channel0;
        var a = PoseLoopback.Rig();
        var b = PoseLoopback.Rig();
        var profile = multi ? ModelSelectionProbe.Group(false) : Profile();
        var corrupt = ScriptableObject.CreateInstance<CorruptProfile>();
        corrupt.source = profile;
        b.compression = multi ? ModelSelectionProbe.Group(true) : Profile();
        var source = new GameObject("Fields").AddComponent<FieldSource>();
        var target = new GameObject("Received").AddComponent<FieldSource>();
        loop.Bind(new TSMPNetworkBehaviour[] { a, source }, new TSMPNetworkBehaviour[] { b, target });
        var textures = AssetDatabase.LoadAllAssetsAtPath(Asset).OfType<CustomRenderTexture>().ToArray();
        var skin = textures.Single(t => t.name == "Skin Matrices");
        var pose = (CustomRenderTexture)skin.material.GetTexture("_Pose");
        var gate = (CustomRenderTexture)pose.material.GetTexture("_Validated");
        var positions = textures.Single(t => t.name == "Positions");
        var hand = b.animator.GetBoneTransform(Joint);
        var bind = hand.worldToLocalMatrix * b.transform.localToWorldMatrix;
        var point = b.transform.InverseTransformPoint(hand.position);
        Vector4[] previous = null;
        for (int step = 0; step < 6; step++)
        {
            a.compression = step == 2 ? corrupt : profile;
            source.fieldCompression.mode = step == 2 ? FieldCompressionMode.None : FieldCompressionMode.Default;
            source.positions = Enumerable.Range(0, 16).Select(i => new Vector3(i, step + .25f, -2)).ToArray();
            if (step == 3 || step == 4)
            {
                profile.maxDegrees = step == 3 ? 0.5f : 0.25f;
                profile.Invalidate();
            }
            if (step == 5) a.compression = null;
            var previousHand = hand.localRotation;
            a.animator.GetBoneTransform(Joint).localRotation *= Quaternion.Euler(7, 9, 5);
            a.animator.GetBoneTransform(HumanBodyBones.LeftUpperArm).localRotation *= Quaternion.Euler(15, 9, 2);
            a.animator.GetBoneTransform(HumanBodyBones.Hips).position += new Vector3(0.01f, 0.02f, 0);
            var pass = loop.Roundtrip();
            while (pass.MoveNext()) yield return 0;
            Require(b.poseBytes != null && b.poseBytes.Length == a.encodedPoseBytes &&
                b.poseBytes.SequenceEqual(a.poseBytes.Take(a.encodedPoseBytes)), "stale or altered pose at step " + step);
            Require(b.poseBytes[0] == (step == 5 ? 4 : CompressionPacket.Marker), "unexpected pose format");
            for (int i = 0; i < 6; i++)
            {
                gate.Update();
                positions.Update();
                pose.Update();
                skin.Update();
                yield return 0;
            }
            var status = Read(gate)[0];
            var received = Read(positions)[0];
            Debug.Log($"ANDC GPU positions step={step} received={received}");
            Require(received.w == (step == 2 ? 13 : 16) &&
                Vector3.Distance(received, source.positions[7]) < .001f, "GPU typed field " + step);
            var rotations = Read(pose);
            var matrices = Read(skin);
            Debug.Log($"ANDC GPU step={step} status={status} hand={rotations[(int)Joint]} skin={matrices[0]}");
            if (step == 2 || step == 3)
            {
                string cause = step == 2 ? "CRC" : "schema";
                Require(b.lastCompressionError != null && Angle(previousHand, hand.localRotation) < 0.001f,
                    "CPU accepted invalid " + cause);
                Require(status.w < 0 && previous.SequenceEqual(rotations), "GPU did not hold pose on invalid " + cause);
                continue;
            }
            Require(b.lastCompressionError == null, "receiver error: " + b.lastCompressionError);
            if (step == 4) Require(!previous.SequenceEqual(rotations), "GPU did not recover");
            previous = rotations;
            Require(status.w == (step == 5 ? 4 : 1) && matrices[0].w == 6, "palette");
            float worst = 0;
            if (step < 5)
            {
                for (int i = 0; i < profile.model.JointCount; i++)
                {
                    var id = profile.model.Joint(i);
                    var q = Rotation(rotations[(int)id]);
                    Require(Quaternion.Dot(q,q) > 0.99f, "joint " + id);
                    worst = Mathf.Max(worst, Angle(q, b.animator.GetBoneTransform(id).localRotation));
                }
            }
            var v = new Vector4(point.x, point.y, point.z, 1);
            var relative = new Vector3(Vector4.Dot(matrices[2], v), Vector4.Dot(matrices[3], v), Vector4.Dot(matrices[4], v));
            var actual = (Vector3)matrices[0] + Rotation(matrices[1]) * relative * b.transform.lossyScale.x;
            var expected = hand.TransformPoint(bind.MultiplyPoint3x4(point)) - b.transform.position;
            float distance = Vector3.Distance(actual, expected);
            Debug.Log($"ANDC GPU max joint delta={worst:F6} deg, skinned hand delta={distance:F6} m");
            Require(worst < 0.03f && distance < 0.002f, "GPU parity");
            if (step < 2)
            {
                var hips = b.animator.GetBoneTransform(HumanBodyBones.Hips);
                var offset = Quaternion.Inverse(b.transform.rotation) * (hips.position - b.transform.position);
                var reference = new Vector2(offset.x, hand.localRotation.x);
                System.IO.File.WriteAllText($"Assets/Fixtures/Frame{step}.json", JsonUtility.ToJson(reference));
                ExportFixture(loop.Encoder.output, step);
            }
        }
        Debug.Log("ANDC GPU pose palette and skinning passed");
    }

    private static void ExportFixture(RenderTexture input, int step)
    {
        var saved = RenderTexture.active;
        var frame = new Texture2D(input.width, input.height, TextureFormat.RGBA32, false, true)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        RenderTexture.active = input;
        frame.ReadPixels(new Rect(0, 0, input.width, input.height), 0, 0);
        frame.Apply(false);
        RenderTexture.active = saved;
        string path = "Assets/Fixtures/Frame" + step + ".asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(frame, path);
        AssetDatabase.SaveAssets();
    }
}
