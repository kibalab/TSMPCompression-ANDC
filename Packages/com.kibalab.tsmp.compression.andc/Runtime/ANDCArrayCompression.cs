using System;
using K13A.ANDC;
using UnityEngine;

namespace K13A.TSMP.Compression
{
    [CreateAssetMenu(menuName = "TSMP/Compression/ANDC Arrays")]
    public sealed class ANDCArrayCompression : TSMPArrayCompression
    {
        public bool lossless;
        public Vector2 scalarRange = new Vector2(0, 100);
        [Min(0.000001f)] public float scalarError = 0.1f;
        public Vector2 vectorRange = new Vector2(-64, 64);
        [Min(0.000001f)] public float vectorError = 0.001f;
        [Range(0.01f, 5f)] public float maxDegrees = 0.25f;
        public override uint FormatId => 0x43444E41;

        public ANDCSchema CreateSchema(string key, params Array[] columns)
        {
            var fields = new ANDCField[columns.Length];
            for (int i = 0; i < columns.Length; i++)
            {
                var type = columns[i] switch
                {
                    int[] => FieldType.Int32Array,
                    bool[] => FieldType.BoolArray,
                    byte[] => FieldType.RawBytes,
                    float[] => FieldType.Float32Array,
                    Vector2[] => FieldType.Vector2Array,
                    Vector3[] => FieldType.Vector3Array,
                    Quaternion[] => FieldType.QuaternionArray,
                    _ => throw new ArgumentException("Unsupported array column: " + i)
                };
                var field = new ANDCField(key + "." + i, type, columns[i].Length);
                if (!lossless && type >= FieldType.Float32Array && type <= FieldType.QuaternionArray)
                {
                    bool scalar = type == FieldType.Float32Array;
                    var range = scalar ? scalarRange : vectorRange;
                    field.minimum = range.x;
                    field.maximum = range.y;
                    field.tolerance = scalar ? scalarError : type == FieldType.QuaternionArray ? maxDegrees : vectorError;
                    field.policy = CompressionPolicy.ErrorBounded;
                }
                fields[i] = field;
            }
            return new ANDCSchema(DecoderTarget.Gpu, fields);
        }

        public override bool TryCreateContext(string key, Array[] columns, out ArrayCompressionContext context,
            out string error)
        {
            try
            {
                context = new ArrayContext(CreateSchema(key, columns), columns);
                error = null;
                return true;
            }
            catch (ArgumentException e)
            {
                context = null;
                error = e.Message;
                return false;
            }
        }
    }
}
