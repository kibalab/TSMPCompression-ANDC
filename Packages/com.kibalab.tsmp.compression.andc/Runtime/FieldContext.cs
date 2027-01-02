using System;
using K13A.ANDC;
using UnityEngine;

namespace K13A.TSMP.Compression
{
    internal sealed class FieldContext : FieldCompressionContext
    {
        private readonly ANDCFrame _frame;
        private readonly ANDCStream _stream;
        private Array _array;
        public override int MaxPacketSize => _frame.Schema.MaxPacketSize;
        public override bool IsLossless => _frame.Schema[0].policy == CompressionPolicy.Lossless;
        public override float MaxError => IsLossless ? 0 : _frame.Schema[0].tolerance;

        public FieldContext(ANDCSchema schema, int selectionInterval)
        {
            _frame = new ANDCFrame(schema);
            _stream = new ANDCStream(schema) { SelectionInterval = selectionInterval };
        }

        public override bool TryCompress(object value, int count, byte[] destination, int offset,
            int capacity, out int written)
        {
            written = 0;
            if (count < 0 || value is Array a && a.Length < count) return false;
            bool valid = value switch
            {
                bool v => _frame.TrySet(0, v),
                int v => _frame.TrySet(0, v),
                float v => _frame.TrySet(0, v),
                Vector2 v => _frame.TrySet(0, v),
                Vector3 v => _frame.TrySet(0, v),
                Quaternion v => _frame.TrySet(0, v),
                string v => _frame.TrySetString(0, v),
                byte[] v => _frame.TrySetArray<byte>(0, v.AsSpan(0, count)),
                bool[] v => _frame.TrySetArray(0, v),
                int[] v => _frame.TrySetArray(0, v),
                float[] v => _frame.TrySetArray(0, v),
                Vector2[] v => _frame.TrySetArray(0, v),
                Vector3[] v => _frame.TrySetArray(0, v),
                Quaternion[] v => _frame.TrySetArray(0, v),
                string[] v => _frame.TrySetStrings(0, v),
                _ => false
            };
            return valid && _stream.TryEncode(_frame, destination, offset, capacity, out written);
        }

        public override bool TryDecompress(byte[] source, int offset, int length, out object value)
        {
            value = null;
            if (!_stream.TryDecode(source, offset, length, _frame) || !_frame.Has(0)) return false;
            value = _frame.Schema[0].type switch
            {
                FieldType.Bool => Scalar<bool>(),
                FieldType.Int32 => Scalar<int>(),
                FieldType.Float32 => Scalar<float>(),
                FieldType.Vector2 => Scalar<Vector2>(),
                FieldType.Vector3 => Scalar<Vector3>(),
                FieldType.Quaternion => Scalar<Quaternion>(),
                FieldType.UTF8String => _frame.GetString(0),
                FieldType.RawBytes => Column<byte>(),
                FieldType.BoolArray => Column<bool>(),
                FieldType.Int32Array => Column<int>(),
                FieldType.Float32Array => Column<float>(),
                FieldType.Vector2Array => Column<Vector2>(),
                FieldType.Vector3Array => Column<Vector3>(),
                FieldType.QuaternionArray => Column<Quaternion>(),
                FieldType.UTF8StringArray => _frame.GetStrings(0),
                _ => null
            };
            return value != null;
        }

        private object Scalar<T>() where T : unmanaged =>
            _frame.TryGet(0, out T value) ? (object)value : null;

        private T[] Column<T>() where T : unmanaged
        {
            if (!_frame.TryGetArray(0, out ReadOnlySpan<T> values)) return null;
            if (!(_array is T[] buffer) || buffer.Length != values.Length)
                _array = buffer = new T[values.Length];
            values.CopyTo(buffer);
            return buffer;
        }
    }
}
