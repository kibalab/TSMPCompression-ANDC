using K13A.ANDC;
using UnityEngine;

namespace K13A.TSMP.Compression
{
    internal sealed class PoseContext : PoseCompressionContext
    {
        private readonly ANDCStream _stream;
        private readonly ANDCFrame _frame;
        private readonly int[] _indices;
        private readonly Quaternion[] _joints;

        public override int MaxPacketSize => _frame.Schema.MaxPacketSize;

        internal PoseContext(ANDCSchema schema, int[] indices, PoseSearch search, int selectionInterval)
        {
            _frame = new ANDCFrame(schema);
            _stream = new ANDCStream(schema) { Search = search, SelectionInterval = selectionInterval };
            _indices = indices;
            _joints = new Quaternion[indices.Length];
        }

        public override bool TryCompress(PoseData source, byte[] destination, int offset, int capacity, out int written)
        {
            written = 0;
            if (source == null || source.LocalRotations.Length != _indices.Length ||
                !Valid(source.RootPosition) || !Valid(source.RootRotation)) return false;
            for (int i = 0; i < _indices.Length; i++)
            {
                var q = source.LocalRotations[_indices[i]];
                if (!Valid(q)) return false;
                _joints[i] = q;
            }
            if (!_frame.TrySet(0, source.RootPosition) || !_frame.TrySet(1, source.RootRotation) ||
                !_frame.TrySetArray(2, _joints)) return false;
            if (_stream.TryEncode(_frame, destination, offset, capacity, out written)) return true;
            if (_stream.Search != PoseSearch.Adaptive || capacity >= MaxPacketSize ||
                capacity < _frame.Schema.MinPacketSize) return false;
            _stream.Search = PoseSearch.FitBudget;
            try { return _stream.TryEncode(_frame, destination, offset, capacity, out written); }
            finally { _stream.Search = PoseSearch.Adaptive; }
        }

        public override bool TryDecompress(byte[] source, int offset, int length, PoseData destination)
        {
            if (destination == null || destination.LocalRotations.Length != _indices.Length ||
                !_stream.TryDecode(source, offset, length, _frame) ||
                !_frame.TryGet(0, out Vector3 position) || !Valid(position) ||
                !_frame.TryGet(1, out Quaternion rotation) || !Valid(rotation) ||
                !_frame.TryGetArray<Quaternion>(2, out var joints) || joints.Length != _indices.Length)
                return false;
            for (int i = 0; i < joints.Length; i++)
                if (!Valid(joints[i])) return false;
            destination.RootPosition = position;
            destination.RootRotation = rotation;
            for (int i = 0; i < joints.Length; i++)
                destination.LocalRotations[_indices[i]] = joints[i];
            return true;
        }

        private static bool Valid(Quaternion value) => Mathf.Abs(Quaternion.Dot(value, value) - 1f) < 0.001f;
        private static bool Valid(Vector3 value) =>
            float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}
