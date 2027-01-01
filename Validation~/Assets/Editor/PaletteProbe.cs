using System;
using System.Collections.Generic;
using System.Linq;
using K13A.TSMP;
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

    public static void Run()
    {
        foreach (string shader in new[] { "Hidden/TSMP/ANDC Validate Pose", "Hidden/TSMP/ANDC Pose Palette" })
        {
            var s = Shader.Find(shader);
            Require(s && s.isSupported && !ShaderUtil.ShaderHasError(s), shader);
        }
        var rig = PoseLoopback.Rig();
        var profile = Profile();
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
        HumanoidSkinBaker.Bake(rig.animator, renderer, 0, 1, 3, Asset, null, null, 0, profile, HumanoidRootSyncSpace.Local);
        Object.DestroyImmediate(rig.gameObject);
        Object.DestroyImmediate(profile);
        AssetDatabase.ImportAsset(Asset);
        PoseLoopback.Enter("GPU");
    }

    private static Vector4[] Read(RenderTexture texture)
    {
        var read = AsyncGPUReadback.Request(texture, 0);
        read.WaitForCompletion();
        Require(!read.hasError, "GPU read");
        return read.GetData<Vector4>().ToArray();
    }

    private static Quaternion Rotation(Vector4 v) => new Quaternion(v.x, v.y, v.z, v.w);

    public static IEnumerator<int> Check()
    {
        using var loop = new PoseLoopback();
        loop.Decoder.shaderChannel = ShaderReceiveChannel.Channel0;
        var a = PoseLoopback.Rig();
        var b = PoseLoopback.Rig();
        var profile = Profile();
        a.compression = b.compression = profile;
        loop.Bind(new TSMPNetworkBehaviour[] { a }, new TSMPNetworkBehaviour[] { b });
        var textures = AssetDatabase.LoadAllAssetsAtPath(Asset).OfType<CustomRenderTexture>().ToArray();
        var gate = textures.Single(t => t.name == "Validated Pose");
        var pose = textures.Single(t => t.name == "Pose");
        var skin = textures.Single(t => t.name == "Skin Matrices");
        var hand = b.animator.GetBoneTransform(Joint);
        var bind = hand.worldToLocalMatrix * b.transform.localToWorldMatrix;
        var point = b.transform.InverseTransformPoint(hand.position);
        Vector4[] previous = null;
        for (int step = 0; step < 4; step++)
        {
            if (step == 2)
            {
                profile.maxDegrees = 0.5f;
                profile.Invalidate();
            }
            if (step == 3) a.compression = null;
            a.animator.GetBoneTransform(Joint).localRotation *= Quaternion.Euler(7, 9, 5);
            a.animator.GetBoneTransform(HumanBodyBones.LeftUpperArm).localRotation *= Quaternion.Euler(15, 9, 2);
            a.animator.GetBoneTransform(HumanBodyBones.Hips).position += new Vector3(0.01f, 0.02f, 0);
            var pass = loop.Roundtrip();
            while (pass.MoveNext()) yield return 0;
            for (int i = 0; i < 6; i++)
            {
                gate.Update();
                pose.Update();
                skin.Update();
                yield return 0;
            }
            var status = Read(gate)[0];
            var rotations = Read(pose);
            var matrices = Read(skin);
            Debug.Log($"ANDC GPU step={step} status={status} hand={rotations[(int)Joint]} skin={matrices[0]}");
            if (step == 2)
            {
                Require(status.w < 0 && previous.SequenceEqual(rotations), "invalid schema was not held");
                continue;
            }
            previous = rotations;
            Require(status.w == (step == 3 ? 4 : 1) && matrices[0].w == 6, "palette");
            float worst = 0;
            if (step < 2)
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
