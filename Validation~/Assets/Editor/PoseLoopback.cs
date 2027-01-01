using System;
using System.Collections.Generic;
using System.Linq;
using K13A.TSMP;
using K13A.TSMP.Udon;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using static IntegrationProbe;

public sealed class PoseLoopback : IDisposable
{
    private readonly GameObject _controller;
    public readonly TSMPEncoder Encoder;
    public readonly TSMPDecoder Decoder;

    public PoseLoopback()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.kibalab.tsmp.core/Samples/TSMPController.prefab");
        _controller = Object.Instantiate(prefab);
        var setup = _controller.GetComponentInChildren<TSMPSetup>(true);
        setup.applyOnValidate = setup.driveEncoderInEditor = false;
        setup.width = 640;
        setup.height = 360;
        setup.blockSize = 8;
        setup.encoderOutput = RenderTarget(640, 360);
        setup.payloadByteTexture = RenderTarget(1024, 1);
        setup.ApplyNow();
        Encoder = _controller.GetComponentInChildren<TSMPEncoder>(true);
        Decoder = _controller.GetComponentInChildren<TSMPDecoder>(true);
        Require(Encoder && Decoder, "setup creation");
        setup.enabled = false;
        Encoder.autoEncode = Decoder.applyEveryFrame = false;
        Decoder.sourceTexture = Encoder.output;
        Require(Encoder.selectedCodec && Decoder.codecHandlers.Length != 0, "Luma4");
    }

    private static RenderTexture RenderTarget(int width, int height)
    {
        var target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        target.filterMode = FilterMode.Point;
        target.Create();
        return target;
    }

    public void Bind(TSMPNetworkBehaviour[] senders, TSMPNetworkBehaviour[] receivers)
    {
        Encoder.bindingTargets = Array.Empty<Component>();
        Encoder.networkBehaviours = senders;
        var cache = new Dictionary<Type, TransSyncMetadata.Cache>();
        var bindings = senders.SelectMany((sender, i) =>
        {
            sender.networkId = (ushort)(i + 1);
            sender.sendMode = SendMode.Always;
            return TransSyncMetadata.GetOrCreate(cache, sender.GetType()).Fields
                .Select(field => (sender.networkId, receiver: receivers[i], field));
        }).ToArray();
        Decoder.bindingTargets = bindings.Select(b => (Component)b.receiver).ToArray();
        Decoder.bindingNetworkIds = bindings.Select(b => b.networkId).ToArray();
        Decoder.bindingVariableHashes = bindings.Select(b => b.field.VariableHash).ToArray();
        Decoder.bindingValueTypes = bindings.Select(b => (byte)b.field.ValueType).ToArray();
        Decoder.bindingFieldNames = bindings.Select(b => b.field.FieldInfo.Name).ToArray();
        Decoder.bindingDirections = new int[bindings.Length];
        Decoder.bindingPriorities = new int[bindings.Length];
    }

    public IEnumerator<int> Roundtrip()
    {
        uint previous = Encoder.frameIndex;
        Encoder.EncodeNow();
        Require(previous != Encoder.frameIndex && Encoder.payloadBytes > 0, "encode " + Encoder.lastError);
        yield return 0;
        Decoder.DecodeNow();
        double end = EditorApplication.timeSinceStartup + 8;
        while (Decoder.pendingDecodeCount != 0 && EditorApplication.timeSinceStartup < end)
            yield return 0;
        Require(Decoder.pendingDecodeCount == 0 && Decoder.lastFrameValid,
            $"decode pending={Decoder.pendingDecodeCount} {Decoder.lastError}");
    }

    public static TSMPNetworkHumanoidPoseSync Rig()
    {
        var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Fixtures/Rig.fbx"));
        var sync = go.AddComponent<TSMPNetworkHumanoidPoseSync>();
        sync.animator = go.GetComponent<Animator>();
        sync.animator.Rebind();
        sync.ResolveBones();
        return sync;
    }

    public void Dispose()
    {
        var output = Encoder.output;
        var bytes = Decoder.payloadByteTexture;
        Object.DestroyImmediate(_controller);
        if (!EditorUtility.IsPersistent(output)) Object.DestroyImmediate(output);
        if (!EditorUtility.IsPersistent(bytes)) Object.DestroyImmediate(bytes);
    }

    public static void Run() => Enter("Pose");

    public static void Enter(string test)
    {
        SessionState.SetString("CompressionProbe", test);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void Initialize()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            string test = SessionState.GetString("CompressionProbe", "");
            SessionState.EraseString("CompressionProbe");
            if (test == "Pose") Start(Check());
            if (test == "GPU") Start(PaletteProbe.Check());
            if (test == "Arrays") Start(ArrayProbe.Check());
            if (test == "Fields") Start(FieldProbe.Check());
        };
    }

    public static void Start(IEnumerator<int> test)
    {
        EditorApplication.update += Next;
        void Next()
        {
            int result = 0;
            try
            {
                if (test.MoveNext()) return;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                result = 1;
            }
            EditorApplication.update -= Next;
            test.Dispose();
            EditorApplication.Exit(result);
        }
    }

    private static IEnumerator<int> Check()
    {
        using var loop = new PoseLoopback();
        var a = Rig();
        var b = Rig();
        var second = new GameObject("Other field").AddComponent<TSMPNetworkTransformSync>();
        var other = new GameObject("Other target").AddComponent<TSMPNetworkTransformSync>();
        second.target = second.transform;
        other.target = other.transform;
        loop.Bind(new TSMPNetworkBehaviour[] { a, second }, new TSMPNetworkBehaviour[] { b, other });
        var profile = Profile();
        var hips = a.animator.GetBoneTransform(HumanBodyBones.Hips);
        var received = b.animator.GetBoneTransform(HumanBodyBones.Hips);
        var arm = a.animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        var target = b.animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        a.transform.SetPositionAndRotation(Vector3.up, Quaternion.Euler(0, 35, 0));
        b.transform.SetPositionAndRotation(Vector3.right, Quaternion.Euler(0, -5, 0));
        int legacy = 0;
        for (int i = 0; i < 5; i++)
        {
            if (i == 1) a.compression = b.compression = profile;
            if (i == 2) a.rootSyncSpace = b.rootSyncSpace = HumanoidRootSyncSpace.World;
            if (i == 3) a.packetByteLimit = 24;
            if (i == 4)
            {
                a.packetByteLimit = 0;
                a.includeFingerBones = false;
                a.InvalidateReceiveRig();
            }
            hips.position += new Vector3(0.03f, 0, 0);
            arm.localRotation = Quaternion.Euler(3, 6 + i * 7, 9);
            second.transform.position = new Vector3(i, i + 1, i);
            var previous = target.localRotation;
            var pass = loop.Roundtrip();
            while (pass.MoveNext()) yield return 0;
            Debug.Log($"ANDC loop {i}: pose={a.encodedPoseBytes} rig={a.validBoneCount} total={loop.Encoder.payloadBytes} B rx={b.poseBytes?.Length} {a.lastCompressionError} {b.lastCompressionError}");
            Require(Vector3.Distance(other.transform.position, second.transform.position) < 0.001f, "independent field");
            if (i == 3)
            {
                Require(a.encodedPoseBytes < 0 && Angle(previous, target.localRotation) < 0.001f, "skip only pose");
                continue;
            }
            if (i == 0) legacy = a.encodedPoseBytes;
            Require(a.encodedPoseBytes == b.poseBytes.Length && b.poseBytes[0] == (i == 0 || i == 4 ? 4 : 128), "prefix");
            Require(string.IsNullOrEmpty(b.lastCompressionError), "stale error");
            Require(Angle(arm.localRotation, target.localRotation) < 0.251f, "joint application");
            Vector3 expected = i == 0 || i == 1 ? b.transform.position + b.transform.rotation *
                (Quaternion.Inverse(a.transform.rotation) * (hips.position - a.transform.position)) : hips.position;
            Require(Vector3.Distance(expected, received.position) < 0.001f, "hips space");
            if (i != 2) continue;
            Require(a.encodedPoseBytes < legacy, "compression");
            target.localRotation = Quaternion.identity;
            b.poseBytes[20] ^= 1;
            b.OnTSMPVariableReceived();
            Require(Angle(Quaternion.identity, target.localRotation) < 0.001f, "rejected body");
            b.poseBytes[20] ^= 1;
            b.receiveInterpolation = ReceiveInterpolationMode.None;
            b.OnTSMPVariableReceived();
            Require(Angle(Quaternion.identity, target.localRotation) < 0.001f, "None");
            b.receiveInterpolation = ReceiveInterpolationMode.Continuous;
            b.continuousInterpolationRate = 0;
            b.OnTSMPVariableReceived();
            Require(Angle(Quaternion.identity, target.localRotation) < 0.001f, "continuous queued");
            b.SendMessage("LateUpdate");
            Require(Angle(arm.localRotation, target.localRotation) < 0.251f, "continuous applied");
            b.receiveInterpolation = ReceiveInterpolationMode.Discrete;
        }
        Debug.Log("ANDC native loopback passed " + SystemInfo.graphicsDeviceName);
        foreach (var component in new TSMPNetworkBehaviour[] { a, b, second, other })
            Object.DestroyImmediate(component.gameObject);
        Object.DestroyImmediate(profile);
    }
}
