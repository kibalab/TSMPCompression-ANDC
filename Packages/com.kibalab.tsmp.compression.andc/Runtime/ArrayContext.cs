using System;
using System.Runtime.InteropServices;
using K13A.ANDC;
using UnityEngine;

namespace K13A.TSMP.Compression
{
    internal sealed class ArrayContext : ArrayCompressionContext
    {
        private readonly ANDCFrame _frame;
        private readonly ANDCStream _stream;
        private readonly Array[] _columns;
        private readonly int[] _strides;
        public override int MaxPacketSize => _frame.Schema.MaxPacketSize;

        public ArrayContext(ANDCSchema schema, Array[] columns)
        {
            _frame = new ANDCFrame(schema);
            _stream = new ANDCStream(schema);
            _columns = (Array[])columns.Clone();
            _strides = new int[columns.Length];
            for (int i = 0; i < columns.Length; i++)
                _strides[i] = Bytes(_columns[i]).Length / columns[i].Length;
        }

        private static Span<byte> Bytes(Array column) => column switch
        {
            byte[] a => a.AsSpan(),
            bool[] a => MemoryMarshal.AsBytes(a.AsSpan()),
            int[] a => MemoryMarshal.AsBytes(a.AsSpan()),
            float[] a => MemoryMarshal.AsBytes(a.AsSpan()),
            Vector2[] a => MemoryMarshal.AsBytes(a.AsSpan()),
            Vector3[] a => MemoryMarshal.AsBytes(a.AsSpan()),
            Quaternion[] a => MemoryMarshal.AsBytes(a.AsSpan()),
            _ => throw new ArgumentException("Unsupported column type.")
        };

        public override bool TryCompress(int count, byte[] destination, int offset, int capacity, out int written)
        {
            written = 0;
            for (int i = 0; i < _columns.Length; i++)
                if (count < 0 || count > _columns[i].Length ||
                    !_frame.TrySetBytes(i, Bytes(_columns[i]).Slice(0, count * _strides[i]))) return false;
            return _stream.TryEncode(_frame, destination, offset, capacity, out written);
        }

        public override bool TryDecompress(byte[] source, int offset, int length, out int count)
        {
            count = 0;
            if (!_stream.TryDecode(source, offset, length, _frame)) return false;
            int rows = _frame.Bytes(0).Length / _strides[0];
            for (int i = 0; i < _columns.Length; i++)
                if (!_frame.Has(i) || rows > _columns[i].Length || _frame.Bytes(i).Length != rows * _strides[i])
                    return false;
            for (int i = 0; i < _columns.Length; i++) _frame.Bytes(i).CopyTo(Bytes(_columns[i]));
            count = rows;
            return true;
        }
    }
}
