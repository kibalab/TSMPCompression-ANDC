using K13A.TSMP;
using K13A.TSMP.Udon;
using UnityEngine;

[TSMPCompression("com.kibalab.andc")]
public sealed class FieldSource : TSMPNetworkBehaviour
{
    private static readonly uint PositionsHash = StableHash.VariableHash(typeof(FieldSource), nameof(positions), "positions");
    [TransSync("positions"), Compressable(MaxError = 0.0005f)] public Vector3[] positions;
    [TransSync("flags"), Compressable(Lossless = true, Capacity = 256)] public bool[] flags;
    [TransSync("cue")] public int cue;
    public int callbacks;
    public Vector3 first;

    public override void OnTSMPVariableReceived()
    {
        if (lastVariableHash == PositionsHash)
        {
            first = positions[0];
            callbacks++;
        }
    }
}
