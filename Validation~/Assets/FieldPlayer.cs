using System.Collections;
using K13A.TSMP;
using K13A.TSMP.Udon;
using UnityEngine;

public sealed class FieldPlayer : MonoBehaviour
{
    public GameObject prefab;
    private float _timeout;

    private void Update()
    {
        _timeout += Time.unscaledDeltaTime;
        if (_timeout > 20) Application.Quit(2);
    }

    private IEnumerator Start()
    {
        var loop = new FieldTestRig(prefab);
        var tx = new GameObject("Source").AddComponent<FieldSource>();
        var rx = new GameObject("Receiver").AddComponent<FieldSource>();
        loop.Bind(new TSMPNetworkBehaviour[] { tx }, new TSMPNetworkBehaviour[] { rx });
        tx.positions = new Vector3[32];
        tx.flags = new bool[128];
        for (int i = 0; i < tx.flags.Length; i++) tx.flags[i] = i % 3 == 0;
        yield return null;
        for (int j = 0; j < 3; j++)
        {
            tx.fieldCompression.mode = j == 1 ? FieldCompressionMode.None : FieldCompressionMode.Default;
            tx.cue = j + 1;
            for (int i = 0; i < tx.positions.Length; i++) tx.positions[i] = new Vector3(i, j + .23f, -1);
            loop.Encoder.EncodeNow();
            yield return null;
            loop.Decoder.DecodeNow();
            while (loop.Decoder.pendingDecodeCount != 0) yield return null;
            Debug.Log($"ANDC Player frame={j} bytes={loop.Encoder.payloadBytes} callbacks={rx.callbacks} " +
                $"applied={loop.Decoder.lastAppliedVariableCount} {loop.Encoder.lastError} {loop.Decoder.lastError}");
            if (rx.cue != j + 1 || rx.callbacks != j + 1 || !rx.flags[0] || rx.flags[1] ||
                (tx.positions[0] - rx.first).magnitude > .001f || (loop.Encoder.payloadBytes < 555) != (j != 1))
            {
                Application.Quit(1);
                yield break;
            }
        }
        Debug.Log("ANDC Player passed " + SystemInfo.graphicsDeviceName);
        Application.Quit(0);
    }
}
