using K13A.TSMP;
using K13A.TSMP.Udon;

public sealed class NumericSource : TSMPNetworkBehaviour
{
    [TransSync("values"), Compressable(MaxError = .002f, Capacity = 128)]
    public float[] values = new float[128];
}
