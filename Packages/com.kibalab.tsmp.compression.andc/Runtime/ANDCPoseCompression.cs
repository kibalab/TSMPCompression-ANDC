using System;
using K13A.ANDC;
using K13A.TSMP.Udon;
using UnityEngine;

namespace K13A.TSMP.Compression
{
    [CreateAssetMenu(menuName = "TSMP/Compression/ANDC Pose")]
    public sealed class ANDCPoseCompression : TSMPPoseCompression
    {
        public ANDCModel model;
        [Range(0.01f, 5f)] public float maxDegrees = 0.25f;
        public PoseSearch search = PoseSearch.Adaptive;
        public override uint FormatId => 0x43444E41;

        public override PoseLayout GetReceiveLayout(HumanoidRootSyncSpace space)
        {
            if (!model || !model.VectorModel) return null;
            var joints = new HumanBodyBones[model.JointCount];
            for (int i = 0; i < joints.Length; i++) joints[i] = model.Joint(i);
            return new PoseLayout(joints, space);
        }

        public ANDCSchema CreateSchema(HumanoidRootSyncSpace space)
        {
            if (!model || !model.VectorModel)
                throw new ArgumentException("Assign an ANDC v2 rotation model.");
            var schema = ANDCSchema.BoundedPose(model.VectorModel, maxDegrees);
            if (space == HumanoidRootSyncSpace.Local) return schema;
            var position = schema[0];
            position.key = "hips.world";
            return ANDCSchema.BoundedCompact(schema.Target, position, schema[1], schema[2]);
        }

        public override bool TryCreateContext(PoseLayout layout, out PoseCompressionContext context, out string error)
        {
            context = null;
            try
            {
                if (layout == null) throw new ArgumentNullException(nameof(layout));
                var schema = CreateSchema(layout.RootSpace);
                if (layout.Count != model.JointCount)
                    throw new ArgumentException($"Model needs {model.JointCount} non-Hips bones; rig selects {layout.Count}.");
                var indices = new int[layout.Count];
                ulong matched = 0;
                for (int i = 0; i < indices.Length; i++)
                {
                    var joint = model.Joint(i);
                    int index = 0;
                    while (index < layout.Count && layout[index] != joint) index++;
                    if (index == layout.Count || (matched & (1UL << index)) != 0)
                        throw new ArgumentException($"Missing or duplicate model joint: {joint}.");
                    matched |= 1UL << index;
                    indices[i] = index;
                }
                context = new PoseContext(schema, indices, search);
                error = null;
                return true;
            }
            catch (ArgumentException e)
            {
                error = e.Message;
                return false;
            }
        }
    }
}
