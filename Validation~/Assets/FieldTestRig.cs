using System;
using System.Collections.Generic;
using System.Linq;
using K13A.TSMP;
using K13A.TSMP.Udon;
using UnityEngine;
using Object = UnityEngine.Object;

public class FieldTestRig
{
    protected readonly GameObject Controller;
    public readonly TSMPEncoder Encoder;
    public readonly TSMPDecoder Decoder;

    public FieldTestRig(GameObject prefab)
    {
        Controller = Object.Instantiate(prefab);
        var setup = Controller.GetComponentInChildren<TSMPSetup>(true);
        setup.applyOnValidate = setup.driveEncoderInEditor = false;
        setup.width = 640;
        setup.height = 360;
        setup.blockSize = 8;
        setup.encoderOutput = RenderTarget(640, 360);
        setup.payloadByteTexture = RenderTarget(1024, 1);
        setup.ApplyNow();
        Encoder = Controller.GetComponentInChildren<TSMPEncoder>(true);
        Decoder = Controller.GetComponentInChildren<TSMPDecoder>(true);
        if (!Encoder || !Decoder) throw new InvalidOperationException("setup creation");
        setup.enabled = false;
        Encoder.autoEncode = Decoder.applyEveryFrame = false;
        Decoder.sourceTexture = Encoder.output;
        if (!Encoder.selectedCodec || Decoder.codecHandlers.Length == 0) throw new InvalidOperationException("Luma4");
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
}
