using System;
using K13A.TSMP.Udon;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Rendering;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class PaletteClientProbe : UdonSharpBehaviour
{
    public TSMPDecoder decoder;
    public Texture2D second;
    public CustomRenderTexture pose;
    public CustomRenderTexture skin;
    public Vector2 firstReference;
    public Vector2 secondReference;
    private byte[] _pixels = new byte[912];
    private int _phase;
    private int _attempts;

    private void Start()
    {
        Debug.Log("[CompressionProbe] started");
        SendCustomEventDelayedSeconds(nameof(Probe), 2f);
    }

    public void Probe()
    {
        if (_phase == 2) return;
        _attempts++;
        if (_attempts > 12)
        {
            Debug.LogError("[CompressionProbe] timeout " + decoder.lastError);
            return;
        }
        VRCAsyncGPUReadback.Request(pose, 0, this);
    }

    public override void OnAsyncGpuReadbackComplete(VRCAsyncGPUReadbackRequest request)
    {
        if (!request.hasError && request.TryGetData(_pixels))
        {
            float x = BitConverter.ToSingle(_pixels, 16 * (int)HumanBodyBones.LeftHand);
            float root = BitConverter.ToSingle(_pixels, 16 * 55);
            Vector2 expected = _phase == 0 ? firstReference : secondReference;
            Debug.Log("[CompressionProbe] phase=" + _phase + " root=" + root + " hand=" + x);
            if (Mathf.Abs(root - expected.x) < 0.0005f && Mathf.Abs(x - expected.y) < 0.0005f)
            {
                _phase++;
                if (_phase == 2)
                {
                    Debug.Log("[CompressionProbe] PASS two GPU poses");
                    return;
                }
                decoder.sourceTexture = second;
            }
        }
        SendCustomEventDelayedSeconds(nameof(Probe), 1f);
    }
}
