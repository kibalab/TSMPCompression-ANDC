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
        [Tooltip("Up to three extra v2 models with the same joint order. Include all candidates on receivers and re-bake GPU palettes.")]
        public ANDCModel[] alternatives = Array.Empty<ANDCModel>();
        [Min(1), Tooltip("Encodes between searches. A packet that does not fit triggers an immediate search.")]
        public int selectionInterval = 30;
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

#if UNITY_EDITOR
        public override void ConfigurePalette(CustomRenderTexture palette, HumanoidRootSyncSpace space,
            System.Collections.Generic.List<UnityEngine.Object> assets)
        {
            var check = Shader.Find("Hidden/TSMP/ANDC Validate Pose");
            var decode = Shader.Find("Hidden/TSMP/ANDC Pose Palette");
            if (!check || !decode || !check.isSupported || !decode.isSupported)
                throw new NotSupportedException("ANDC pose shaders require Shader Model 4.5.");
            var schema = ANDCShaderLayout.Create(CreateSchema(space));
            assets.Add(schema);
            schema.name = "ANDC Pose Schema";
            var indices = new Texture2D((int)HumanBodyBones.LastBone, 1, TextureFormat.RFloat, false, true)
                { name = "ANDC Joint Map", filterMode = FilterMode.Point };
            assets.Add(indices);
            var values = new float[indices.width];
            for (int i = 0; i < model.JointCount; i++) values[(int)model.Joint(i)] = i + 1;
            indices.SetPixelData(values, 0);
            indices.Apply(false, false);
            var material = palette.material;
            var validate = new Material(check) { name = "Check ANDC Pose" };
            assets.Add(validate);
            validate.SetVector("_Field", material.GetVector("_Field"));
            validate.SetTexture("_ANDCSchema", schema);
            var gate = new CustomRenderTexture(1, 1, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
            {
                name = "Validated Pose", material = validate, filterMode = FilterMode.Point,
                updateMode = CustomRenderTextureUpdateMode.Realtime, initializationColor = Color.clear
            };
            assets.Add(gate);
            palette.doubleBuffered = true;
            material.shader = decode;
            material.SetTexture("_Validated", gate);
            material.SetTexture("_ANDCSchema", schema);
            material.SetTexture("_Joints", indices);
            material.SetFloat("_RootFlags", space == HumanoidRootSyncSpace.World ? 13 : 5);
        }
#endif

        public ANDCSchema CreateSchema(HumanoidRootSyncSpace space)
        {
            if (!model || !model.VectorModel)
                throw new ArgumentException("Assign an ANDC v2 rotation model.");
            var schema = ANDCSchema.BoundedPose(model.VectorModel, maxDegrees);
            if (space == HumanoidRootSyncSpace.World)
            {
                var position = schema[0];
                position.key = "hips.world";
                schema = ANDCSchema.BoundedCompact(schema.Target, position, schema[1], schema[2]);
            }
            if (alternatives == null || alternatives.Length == 0) return schema;
            if (alternatives.Length > 3) throw new ArgumentException("Choose at most three alternative pose models.");
            var vectors = new ANDCVectorModel[alternatives.Length];
            for (int i = 0; i < alternatives.Length; i++)
            {
                var other = alternatives[i];
                if (!other || !other.VectorModel || other.JointCount != model.JointCount)
                    throw new ArgumentException($"Alternative {i + 1} needs a v2 model with {model.JointCount} joints.");
                for (int j = 0; j < model.JointCount; j++)
                    if (other.Joint(j) != model.Joint(j))
                        throw new ArgumentException($"Alternative {i + 1}: expected {model.Joint(j)} at joint {j}.");
                vectors[i] = other.VectorModel;
            }
            return schema.WithAlternatives(vectors);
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
                context = new PoseContext(schema, indices, search, Math.Max(1, selectionInterval));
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
