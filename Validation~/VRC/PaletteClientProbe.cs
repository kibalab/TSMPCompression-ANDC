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
    public CustomRenderTexture positions;
    public Vector2 firstReference;
    public Vector2 secondReference;
    private byte[] _pixels = new byte[912];
    private byte[] _skinPixels = new byte[80];
    private byte[] _positionPixels = new byte[16];
    private Vector3 _firstRow;
    private bool _readingSkin;
    private bool _readingPositions;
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
        if (_readingPositions) VRCAsyncGPUReadback.Request(positions, 0, this);
        else VRCAsyncGPUReadback.Request(_readingSkin ? skin : pose, 0, this);
    }

    public override void OnAsyncGpuReadbackComplete(VRCAsyncGPUReadbackRequest request)
    {
        Vector2 expected = _phase == 0 ? firstReference : secondReference;
        if (_readingPositions)
        {
            if (!request.hasError && request.TryGetData(_positionPixels))
            {
                float y = BitConverter.ToSingle(_positionPixels, 4);
                float tag = BitConverter.ToSingle(_positionPixels, 12);
                Debug.Log("[CompressionProbe] fields=" + _phase + " y=" + y + " type=" + tag);
                if (tag == 16f && Mathf.Abs(y - (_phase + .25f)) < .001f)
                {
                    _readingPositions = false;
                    _phase++;
                    if (_phase == 2)
                    {
                        Debug.Log("[CompressionProbe] PASS two GPU poses and typed fields");
                        return;
                    }
                    decoder.sourceTexture = second;
                }
            }
        }
        else if (_readingSkin)
        {
            if (!request.hasError && request.TryGetData(_skinPixels))
            {
                float root = BitConverter.ToSingle(_skinPixels, 0);
                float flags = BitConverter.ToSingle(_skinPixels, 12);
                Vector3 row = new Vector3(BitConverter.ToSingle(_skinPixels, 32),
                    BitConverter.ToSingle(_skinPixels, 36), BitConverter.ToSingle(_skinPixels, 40));
                Debug.Log("[CompressionProbe] skin=" + _phase + " root=" + root + " row=" + row);
                if (flags == 6f && Mathf.Abs(root - expected.x) < 0.0005f && row.sqrMagnitude > 0f &&
                    (_phase == 0 || (row - _firstRow).sqrMagnitude > 0.000001f))
                {
                    _readingSkin = false;
                    _readingPositions = true;
                    _firstRow = row;
                }
            }
        }
        else if (!request.hasError && request.TryGetData(_pixels))
        {
            float x = BitConverter.ToSingle(_pixels, 16 * (int)HumanBodyBones.LeftHand);
            float root = BitConverter.ToSingle(_pixels, 16 * 55);
            Debug.Log("[CompressionProbe] phase=" + _phase + " root=" + root + " hand=" + x);
            if (Mathf.Abs(root - expected.x) < 0.0005f && Mathf.Abs(x - expected.y) < 0.0005f)
                _readingSkin = true;
        }
        SendCustomEventDelayedSeconds(nameof(Probe), 1f);
    }
}
