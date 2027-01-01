# TSMP Compression: ANDC

Optional compression providers for TSMP. Only this package references both projects.
Use a TSMP Core checkout with the compression API and ANDC 0.2.0-preview.1.
Neither the video codec nor the scene encoder needs to be replaced.

## Pose contract

Use the same imported ANDC v2 humanoid model, joint set, root space and angular
tolerance at both ends. The six-byte TSMP envelope begins with `80 01 41 4E 44 43`.
The remaining bytes are one ANDC bounded Compact/2 frame including its schema
fingerprint and CRC. Local Hips are relative to the Animator, world Hips are
absolute. Joints are local to their actual Transform parent, in model order.
Use matching rest poses and parent hierarchies. This is not a retargeter.

## Use

1. In a Unity sender without UdonSharp, open **Humanoid Pose Sync > Compression > New**.
   Create an ANDC pose profile, assign the model and select all model joints.
   Edits affect every component sharing the profile. Call `Invalidate()` after changing a profile from code.
2. Leave Automatic Budget enabled unless you have a strict per-field cap. A failed
   encode sends a standard pose only if enabled and it fits; otherwise the field is
   deferred. The rest of the TSMP frame is unaffected. Default always selects v4.
3. For CPU reception in Unity, assign the same profile and root space. For GPU
   reception, enable a decoder Shader Channel and use the TSMP GPU Skin bake window.
   Select the profile, root space, sender ID and matching channel. Re-bake when
   changing the model, tolerance or root space. A VRChat client uses the GPU path,
   not an ANDC C# model on the Udon heap. Udon pose senders still emit standard v4.
4. The baked assets include a one-pixel validation pass, joint map, schema,
   double-buffered pose and skin matrices. A bad compressed frame holds the previous
   pose. A valid v4 fallback uses the stock pose reader. Target: desktop SM 4.5.

For custom shaders, include
`Packages/com.kibalab.tsmp.compression.andc/Shaders/TSMPANDC.cginc` before any
ANDC includes and bind `_ANDCSchema` to `ANDCShaderLayout.Create(schema)`.
`TSMPTryGetANDC(channel, networkId, fieldHash, frame)` validates the envelope,
fingerprint and CRC. Use `ANDCTryField` then `ANDCTryRead` on success. The
lower-level `TSMPANDCTryOpen` does not check CRC. Validate once per packet, not
per vertex. Channel numbers start at zero. Do not combine the standalone
`_ANDCPacket` reader and this atlas reader in the same shader pass.

## Arrays

In Unity without UdonSharp, choose an **ANDC Array Compression** profile on
Blend Shapes Sync or Transform Array Sync. Use the same settings at both ends.
The encoder prefers the standard format when it is smaller and fallback is
enabled. For strict precision or a consumer that only reads ANDC, disable fallback.
A failed encode then defers only this field. The stock GPU BlendShape baker
expects v1; leave that sender on Default. Compressed arrays are not decoded by
the Udon CPU. Custom GPU consumers can use the shader bridge above.

| Component | Uncompressed body | ANDC columns in order |
| --- | --- | --- |
| Blend Shapes | `01 count:u8 (index:u16 weight:u8)*` | `blendshapes.packed`: int index, float weight (0..100), capacity 255 |
| Transform Array | `01 count:u16 (position:f32x3 rotation:f32x4 scale:f32x3)*` | `transforms.local`: Vector3, Quaternion xyzw, Vector3; capacity = target count |

Integers and floats are little-endian. The compressed representation replaces
the whole body with the same six-byte envelope as poses followed by an ANDC
GPU-target frame with keys `<field key>.0`, `.1` and so on. The receiver filters
BlendShape indices locally. Transform arrays use matching ordered target lists
and local space. Keep a single array within the TSMP field and codec byte limits.

For custom fields create a separate `ArrayStream(profile, key, columns)` per
component. Supply one-dimensional columns of equal nonzero capacity (bool, byte,
int, float, Vector2, Vector3 or Quaternion arrays). `Encode(count, limit, out buffer)`
returns the active prefix or -1. Use `LengthBy` with that length. `Decode(packet,
length)` returns the validated row count or -1; only read that prefix. Dispose
when replacing the columns or profile. `ANDCArrayCompression.CreateSchema` accepts
the same key and columns for baking a GPU schema. Scalar and vector tolerances
are per component; rotation tolerances are in degrees. Lossless preserves the
array elements exactly.

## Validation

The local Unity 2022.3.22f1 project resolves sibling checkouts via
`Validation~/Packages/manifest.json`. Adjust paths for your workspace. Run
`Validation~/Prepare.ps1` with the path to an ANDC checkout containing generated
models, holdout poses and the source rig, then run Unity with
`-batchmode -quit -force-d3d11 -projectPath <absolute Validation~ path> -executeMethod IntegrationProbe.Run`.
No training data or third-party rig is distributed here.

For the native and baked GPU tests replace `IntegrationProbe.Run` with
`PoseLoopback.Run` or `PaletteProbe.Run` respectively and **omit** `-quit`.
Use `ArrayProbe.Run` the same way to exercise arrays.
These probes exit Unity after Play Mode and require a graphics device. The test
manifest uses Luma4 1.1.0. Do not substitute the old 0.0.3 Unity support fixture.

### VRChat validation

1. Run `PaletteProbe.Run` first. This generates a rig-independent skin test mesh,
   two Luma4 frames and references from the native receiver under `Assets/Fixtures`.
2. Run `Validation~/PrepareVrc.ps1 -Project <new directory> -Template <SDK project>`.
   The template must have the VRChat Worlds SDK installed under Packages. This
   creates a separate project with a copy of its settings and local package references.
3. Import that project once. Run the following Unity `-executeMethod` entries in
   separate graphics-enabled batch invocations **without** `-quit`:
   `PaletteWorld.Build` compiles Udon programs, builds a local world and reopens
   the bundle to verify it contains a scene;
   `PaletteWorld.Simulate` runs the saved world in ClientSim;
   `PaletteWorld.Test` launches one desktop client via the SDK's Build & Test.
   Nothing is uploaded. Sign into VRChat yourself for the last test.
4. Look for `[CompressionProbe] PASS two GPU poses` in the **client** log, not
   just the Unity log. The test compares Hips position X and left hand quaternion X
   with the two native references. The extra palette readback belongs to this
   test only. It is not part of the shipped renderer.

To check a previously generated local world independently, run the same editor
with `-batchmode -quit -executeMethod PaletteWorld.VerifyBundle -probeWorld <absolute .vrcw path>`.
This checks readability, not client execution. See [validation results](Validation~/Results.md)
for the scope of the measurements.
