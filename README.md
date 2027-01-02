# TSMP Compression ANDC

[English](README.md) · [한국어](README.ko.md) · [日本語](README.ja.md)

Use [ANDC](https://github.com/kibalab/ANDC) to compress selected fields, transform arrays and humanoid poses **before TSMP turns them into a texture**. Keep the same scene encoder and video codec. Compression is opt-in, and ordinary fields can travel alongside compressed ones.

[Installation](https://kibalab.github.io/TSMP-Core/getting-started/installation/?platform=unity) · [Profile guide](https://kibalab.github.io/TSMP-Core/guides/compression/?platform=unity) · [ANDC manual](https://kibalab.github.io/ANDC/) · [Releases](https://github.com/kibalab/TSMPCompression-ANDC/releases) · [Issues](https://github.com/kibalab/TSMPCompression-ANDC/issues)

## Install

Start with **Unity 2022.3**, [TSMP Core 1.3.0](https://github.com/kibalab/TSMP-Core/releases/tag/v1.3.0) and a codec such as [Luma4](https://github.com/kibalab/TSMPCodec-Luma4). The adapter is not a standalone codec.

- **[VPM](https://vpm.kiba.red/) or UPM registry:** Install Core 1.3.0 and a codec. Core requests adapter 0.2.0, which requests ANDC 0.3.0. These are minimum versions in VPM and exact dependencies in UPM. Remove older direct pins or update them together.
- **Local UPM packages:** Add [all four package paths](https://kibalab.github.io/TSMP-Core/getting-started/installation/?platform=unity#package-installation) to the project's `Packages/manifest.json` together.

**Update receivers first.** Older decoders can reject an entire frame containing a compressed field. Rebuild receiving shaders before sending new pose formats.

## Try a field without training a model

In a native Unity project, add `StageLightSync.cs` to both endpoints. The component only needs a reference to `K13A.TSMP.Core`. The provider ID selects ANDC without importing the adapter's assembly.

```csharp
using K13A.TSMP;
using K13A.TSMP.Udon;
using UnityEngine;

[TSMPCompression("com.kibalab.andc")]
public sealed class StageLightSync : TSMPNetworkBehaviour
{
    [TransSync("positions"), Compressable(MaxError = 0.0005f, Capacity = 32)]
    public Vector3[] positions = new Vector3[32];

    [TransSync("flags"), Compressable(Lossless = true, Capacity = 128)]
    public bool[] flags = new bool[128];

    [TransSync("cue")] public int cue;

    public bool sendDemo;
    public Transform preview;

    public override void TSMPBeforeEncode()
    {
        if (!sendDemo) return;
        for (int i = 0; i < positions.Length; i++)
        {
            float t = 0.01f * cue + i;
            positions[i] = new Vector3(Mathf.Sin(t), Mathf.Cos(t), i * 0.125f);
        }
        for (int i = 0; i < flags.Length; i++)
            flags[i] = i % 3 == 0;
        cue++;
    }

    public override void OnTSMPVariableReceived()
    {
        base.OnTSMPVariableReceived();
        if (!sendDemo && preview && positions != null && positions.Length > 0)
            preview.localPosition = positions[0];
    }
}
```

1. Start with a working native TSMP link. Add this component to the sender and receiver. Match **Network ID**, leave **Compression** at **Default (ANDC)** and run **Apply Setup** on both ends.
2. Enable **Send Demo** on the sender only. Select **Send Mode > Always** for the comparison. On the receiver choose **Discrete** and assign an empty child transform to **Preview**.
3. In Play Mode the child should trace a unit circle. Check the received `cue` and `flags` too. Each position component has a 0.0005 error limit. Flags are exact and `cue` uses standard encoding.
4. Compare **Payload Bytes** with **Compression > None** on the sender, keeping send mode and inputs fixed. The receiver restores each field before its `OnTSMPVariableReceived` callback. This is not a whole-frame callback.

To change one field, use **Field Compression**. **Inherit** follows the component setting. Select **None** to opt out or **New > ANDC** to create a profile. Match field keys, types, capacities and profile settings on the receiver.

## Pick a profile

For correlated numeric arrays, create an **ANDC Fields** asset and assign the imported vector **Model** to that field's profile on both peers. Match the training order, range and error limit. Without an explicit field capacity the model sets the element count. A conflicting capacity or rotation type is rejected. Standard layout uses the predictor only on full arrays; shorter arrays can still use ordinary packing. Scalars and lossless fields bypass the model. Regenerate the shader layout after changing settings.

Choose **Compression > New** on the component. Share the profile asset between endpoints or match its settings. Changes affect every component using that asset. Call `Invalidate()` after changing a profile from code.

| Data | Profile | What must match |
| --- | --- | --- |
| `[TransSync]` fields marked `[Compressable]` | [ANDC](Packages/com.kibalab.tsmp.compression.andc/Runtime/ANDCFieldCompression.cs) | Field key, type, capacity and precision. Supports all 15 original value types. |
| Selected blend shapes | [ANDC Array Compression](Packages/com.kibalab.tsmp.compression.andc/Runtime/ANDCArrayCompression.cs) | Shape indices and weight range. The receiver still applies its own selection. |
| Local transform arrays | ANDC Array Compression | Target order, parent spaces and precision for position, rotation and scale. |
| Humanoid poses | [ANDC Pose Compression](Packages/com.kibalab.tsmp.compression.andc/Runtime/ANDCPoseCompression.cs) | Same [AND2 model](https://kibalab.github.io/ANDC/training/), joint set, rig hierarchy, rest pose, root space and angular limit. No retargeting. |

Start with **Automatic Budget** for poses and arrays, or **Byte Limit** set to zero for typed fields. The limit includes the compression prefix. **Fallback to Standard** has different triggers:

- **Typed fields and arrays** use standard encoding when compression fails or saves no bytes.
- **Humanoid Pose** keeps a successful compressed packet even if standard v4 would be smaller. It tries v4 only on failure, including a missed byte limit.

When fallback is disabled or the standard value also exceeds the active limit, no new value is sent for that field. Other fields can still be sent. A shader that expects only compressed packets must disable fallback at the sender or read both representations.

For fixed-length arrays choose **Layout → Bounded Compact** on both sides. This uses ANDC Compact/2 and saves 12 bytes per update on the [128-channel fixture](Validation~/Results.md#numeric-field-measurements). With that model, range 0–1 and error .002, a 148 B field budget covers the 141 B packed packet plus the 7 B prefix. It cannot fit a full raw fallback. Use Standard (the default) for changing lengths. Receivers reject a different schema.

**Optional 8-bit corrections.** Update CPU receivers and rebuild receiving shaders with ANDC 0.3.0 first. Enable **Quantize Corrections** on the sender's numeric ANDV importer, not the field profile. The default is off. This permits [control 28](https://kibalab.github.io/ANDC/packets/#numeric-corrections) for eligible Bounded Compact arrays, not rotations. On the same fixture the mean NetworkFrame shrank from 61.64 to 59.47 B, but the peak remained 173 B (148 B value + 25 B framing).

**Multiple predictors.** Set a primary Model and up to three distinct **Alternatives** on a bounded pose profile or a Bounded Compact array. Use the same joint order or array dimensions, range and field settings. Install the same set on receivers and rebuild shader layouts before sending. **Selection Interval** defaults to 30 encoding attempts. The encoder also searches when its preferred model cannot fit. Set 1 to compare every time. A longer interval saves CPU but does not bound peak bytes: set a byte limit separately. See the [dance comparison](Validation~/Results.md#model-selection).

An Adaptive pose that misses a constrained packet budget tries FitBudget before giving up. This costs additional CPU only on failure. In TSMP Core 1.3.0 on native Unity, **Network → Fit Remaining Payload** also offers one oversized field the remaining frame space. It is off by default. See [measured tradeoffs](Validation~/Results.md#shared-payload-retry).

With **ANDC > Profile Analyzer** available, select **TSMP NetworkFrame (one field)**. Use a 160 B packet limit for a 166 B pose value or a 141 B limit for a 148 B numeric value. The comparison includes 25 B of single-field framing plus 6 B (pose) or 7 B (numeric). The reference pose assumes one extra Hips rotation and full root motion. This is not a whole video frame or a shared-traffic simulation. Set the Q8 switch to match the primary importer. The preset enables the adapter's FitBudget retry.

## Receiver compatibility

These are read paths for **compressed** data sent by native Unity.

| Payload | Unity CPU | Udon CPU | GPU |
| --- | --- | --- | --- |
| TransSync | Yes | No | `TSMPTryGetANDCField` |
| Humanoid Pose | Yes | No | TSMP GPU Skin |
| Transform Array | Yes | No | Custom shader |
| Blend Shapes | Yes | No | Custom shader |

Native Unity can encode and decode on the CPU. For shader-based playback, enable a decoder **Shader Channel** and use a matching GPU reader. The Udon CPU does not decompress ANDC. Keep fields read by Udon scripts on **None**. The stock GPU blend shape reader also requires standard encoding.

For GPU skinning, select the pose profile, root space, sender ID and channel in the TSMP GPU Skin bake window. Re-bake after changing the model, tolerance or root space. The desktop pose shaders require Shader Model 4.5. Invalid compressed poses leave the previous pose in place.

## Size and CPU cost

In a [4,096-frame Unity Editor test](Validation~/Results.md#cpu-and-payload-measurements), each update carried 32 animated positions, 128 flags and a cue. The [benchmark](Validation~/Assets/Editor/FieldBenchmark.cs) uses **Always**, 128 warm-up frames, sinusoidal positions, every third flag set, and a new cue each frame. The test fields have different capacities from the example; do not mix their schemas. The byte counts cover the complete TSMP NetworkFrame, not the video stream.

| Mode | Bytes per frame | Mean build and commit | Mean parse and apply |
| --- | ---: | ---: | ---: |
| Standard | 555 | 7.01 µs | 29.25 µs |
| ANDC | 327 | 15.59 µs | 34.66 µs |

Run `FieldBenchmark.Run` below for the timed comparison, not the preview script. That workload used **41% fewer payload bytes** at a higher CPU cost. Timings exclude input generation, texture rendering, GPU readback and network delay. A smaller payload leaves room for more messages but does not set the video bitrate.

<details>
<summary>Field limits, byte layouts and custom shaders</summary>

Provider ID: `com.kibalab.andc`. Format ID: `0x43444E41`. Multi-byte values are little-endian.

- **Typed fields:** NetworkFrame 1.1 type 16 carries `originalType:u8 | 80 01 41 4E 44 43 | ANDC frame`. `MaxBytes` includes the seven-byte prefix, not the outer variable entry. Each ANDC frame has one column. Defaults are 256 array elements or 1,024 UTF-8 bytes including string-array framing. Booleans, integers, bytes and text are lossless. Numeric tolerances use the smaller of the profile and positive field limit, in degrees for rotations. `MaxError = 0` or `Lossless = true` forces exact storage.
- **Poses:** The six-byte prefix `80 01 41 4E 44 43` precedes one Bounded Compact/2 packet. Local Hips are relative to the Animator; world Hips are absolute. Other rotations are relative to each joint's actual parent in model order. A standard fallback uses pose v4.
- **Arrays:** The same six-byte prefix precedes a GPU-target ANDC frame with keys `<field key>.0`, `.1` and so on. `blendshapes.packed` stores index and weight (0–100) with capacity 255. `transforms.local` stores position, rotation and scale in target order. For custom columns use one `ArrayStream` per component and dispose it when replacing the profile or columns.

Include [TSMPANDC.cginc](Packages/com.kibalab.tsmp.compression.andc/Shaders/TSMPANDC.cginc) before any ANDC includes. Bind `_ANDCSchema` with `profile.CreateShaderLayout(descriptor)` for a typed field or `ANDCShaderLayout.Create(schema)` for a pose or array. Channel indices start at zero.

- `TSMPTryGetANDCField(channel, id, hash, expectedType, field)` validates a typed field. Read elements with `ANDCTryRead` or `ANDCTryReadBits`. Handle standard fallback separately.
- `TSMPTryGetANDC(channel, id, hash, frame)` validates a pose or array including CRC. Use `ANDCTryField` to select a column. The lower-level `TSMPANDCTryOpen` does not verify CRC.
- Validate once per packet, not once per vertex. Do not combine the standalone `_ANDCPacket` reader and the TSMP atlas reader in one shader pass. See the [field shader](Validation~/Assets/FieldProbe.shader) and [layout setup](Validation~/Assets/Editor/PaletteProbe.cs).

</details>

## Development

Only [the adapter assembly](Packages/com.kibalab.tsmp.compression.andc/Runtime/K13A.TSMP.Compression.ANDC.asmdef) references both libraries. To run the Unity tests, adjust the local checkout paths in [the validation manifest](Validation~/Packages/manifest.json). The reference environment is Unity 2022.3.22f1 on Windows with Direct3D 11.

<details>
<summary>Run the Unity probes</summary>

From the repository root in PowerShell, set `$unity` to the Editor executable and run:

```powershell
$project = (Resolve-Path './Validation~').Path
& $unity -batchmode -force-d3d11 -projectPath $project -executeMethod FieldProbe.Run -logFile "$project/fields.log"
```

The field probe exercises all 15 value types and a Luma4 loopback. A graphics device is required. Do not use `-nographics`. The Play Mode probes exit Unity themselves.

| Entry point | Coverage | Add `-quit` |
| --- | --- | --- |
| `FieldProbe.Run`, `ArrayProbe.Run` | Typed fields and packed arrays | No |
| `PoseLoopback.Run`, `PaletteProbe.Run` | Native pose playback and baked GPU output | No |
| `IntegrationProbe.Run` | Profile discovery and held-out motion | Yes |
| `FieldBenchmark.Run` | CPU timing and packet sizes | Yes |
| `NumericBenchmark.Run` | 128 correlated values with and without a predictor; prepare `Lights.andc` first | Yes |
| `NumericGpuProbe.Run` | Numeric field playback through Luma4 and the shader channel; same fixture | No |
| `FieldBuild.Run` | Windows Player build | Yes |

For motion tests, run `Validation~/Prepare.ps1 -Andc <checkout>` with a local ANDC checkout containing the [required fixtures](Validation~/Prepare.ps1). Trained weights, captures and third-party rigs are not distributed here.

Run the built `Validation~/Logs/FieldPlayer/Probe.exe` with `-batchmode -force-d3d11 -logFile <absolute player log>`. Check exit code 0 and `ANDC Player passed` in the log.

</details>

<details>
<summary>Optional ClientSim and local SDK checks</summary>

1. Run `PaletteProbe.Run` first. This generates a rig-independent skin test mesh,
   two Luma4 frames and references from the native receiver under `Assets/Fixtures`.
2. Run `Validation~/PrepareVrc.ps1 -Project <new directory> -Template <SDK project>`.
   The template must have the VRChat Worlds SDK installed under Packages. This
   creates a separate project with a copy of its settings and local package references.
3. Import the project once. Keep ClientSim enabled. Run Unity with
   `-batchmode -force-d3d11 -projectPath <new directory> -executeMethod PaletteWorld.Simulate -logFile <log path>`.
   Omit `-quit` and `-nographics`. The test compiles Udon programs, prepares a fresh
   scene in this dedicated project and exits after Play Mode. No world build,
   VRChat client or sign-in is required.
4. Check for exit code 0 and `ANDC ClientSim passed=True active=True errors=False`
   in the Unity log. The Udon probe compares Hips position X and left hand
   quaternion X to each native reference, then checks the root and a changing
   skin matrix row and a compressed position from another component. The
   extra GPU readbacks are only used by the probe.

**Optional local SDK checks**

`PaletteWorld.Build` builds a local world and reopens the bundle. `PaletteWorld.Test`
launches a desktop client via Build & Test and requires sign-in. Neither uploads
a world. These are independent of the ClientSim check.

To check a previously generated local world independently, run the same editor
with `-batchmode -quit -executeMethod PaletteWorld.VerifyBundle -probeWorld <absolute .vrcw path>`.
This checks readability, not client execution. See [validation results](Validation~/Results.md)
for the scope of the measurements.

</details>

For a bug report, include the Unity and package versions, sender and receiver paths, profile settings and a minimal reproduction. For compression changes, include before-and-after sizes, timing and reconstruction errors on the same inputs. See the [validation results](Validation~/Results.md).


## License

[MIT](LICENSE.md) © 2026 KIBA_Labs.
