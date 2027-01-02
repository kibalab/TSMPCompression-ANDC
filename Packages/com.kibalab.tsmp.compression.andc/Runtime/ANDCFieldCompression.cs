using System;
using K13A.ANDC;
using UnityEngine;
using UnityEngine.Scripting;

namespace K13A.TSMP.Compression
{
    public enum ANDCFieldLayout { Standard, BoundedCompact }

    [Preserve, TSMPCompressionProvider("com.kibalab.andc", "ANDC")]
    [CreateAssetMenu(menuName = "TSMP/Compression/ANDC Fields")]
    public sealed class ANDCFieldCompression : TSMPFieldCompression
    {
        public bool lossless;
        [Tooltip("Optional predictor for matching numeric arrays. Use the same model on both peers.")]
        public ANDCVectorModel model;
        [Tooltip("Bounded Compact/2 requires a model and exactly one full-length numeric array.")]
        public ANDCFieldLayout layout;
        [Tooltip("Bounded Compact only. Add up to three models with identical channel order on both peers.")]
        public ANDCVectorModel[] alternatives = Array.Empty<ANDCVectorModel>();
        [Min(1), Tooltip("Encodes between searches. Set to 1 to compare all predictors on every encode.")]
        public int selectionInterval = 30;
        [Min(1)] public int arrayCapacity = 256;
        [Min(2)] public int stringBytes = 1024;
        public Vector2 range = new Vector2(-64, 64);
        [Min(0.000001f)] public float maxError = 0.001f;
        [Range(0.01f, 5f)] public float maxDegrees = 0.25f;
        public override uint FormatId => 0x43444E41;

        public override bool Supports(NetworkValueType type) =>
            type >= NetworkValueType.Bool && type <= NetworkValueType.UTF8StringArray;

        public ANDCSchema CreateSchema(CompressionFieldDescriptor descriptor)
        {
            if (!Supports(descriptor.Type)) throw new ArgumentException("Unsupported field type.");
            var type = (FieldType)descriptor.Type;
            var scalar = type >= FieldType.BoolArray ? type - 8 : type;
            int capacity = descriptor.Capacity;
            if (capacity == 0) capacity = scalar == FieldType.UTF8String ? stringBytes : arrayCapacity;
            var field = new ANDCField(descriptor.Key, type, capacity);
            if (!lossless && !descriptor.Lossless && scalar >= FieldType.Float32 && scalar <= FieldType.Quaternion)
            {
                field.policy = CompressionPolicy.ErrorBounded;
                field.minimum = range.x;
                field.maximum = range.y;
                field.tolerance = scalar == FieldType.Quaternion ? maxDegrees : maxError;
                if (descriptor.MaxError > 0) field.tolerance = Math.Min(field.tolerance, descriptor.MaxError);
                bool multiple = alternatives != null && alternatives.Length > 0;
                if (type != scalar && multiple && layout != ANDCFieldLayout.BoundedCompact)
                    throw new ArgumentException("Alternative models require Bounded Compact: " + descriptor.Key);
                if (type != scalar && layout == ANDCFieldLayout.BoundedCompact && !model)
                    throw new ArgumentException("Bounded Compact/2 needs a vector model: " + descriptor.Key);
                if (model && type != scalar)
                {
                    int stride = scalar switch
                    {
                        FieldType.Float32 => 4,
                        FieldType.Vector2 => 8,
                        FieldType.Vector3 => 12,
                        _ => 16
                    };
                    if (descriptor.Capacity == 0) field.capacity = model.InputBytes / stride;
                    if (model.Rotations != (scalar == FieldType.Quaternion) ||
                        field.capacity != model.InputBytes / stride || model.InputBytes % stride != 0)
                        throw new ArgumentException("The ANDC model does not match the array type or capacity: " + descriptor.Key);
                    field.model = model;
                    if (layout == ANDCFieldLayout.BoundedCompact)
                    {
                        var schema = ANDCSchema.BoundedCompact(DecoderTarget.Gpu, field);
                        if (!multiple) return schema;
                        foreach (var candidate in alternatives)
                            if (!candidate) throw new ArgumentException("Assign all alternative models: " + descriptor.Key);
                        return schema.WithAlternatives(alternatives);
                    }
                }
            }
            return new ANDCSchema(DecoderTarget.Gpu, field);
        }

        public Texture2D CreateShaderLayout(CompressionFieldDescriptor field) =>
            ANDCShaderLayout.Create(CreateSchema(field));

        public override bool TryCreateContext(CompressionFieldDescriptor field,
            out FieldCompressionContext context, out string error)
        {
            try
            {
                context = new FieldContext(CreateSchema(field), Math.Max(1, selectionInterval));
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
