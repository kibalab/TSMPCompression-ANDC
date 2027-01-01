# Integration checks

Local development snapshot, Unity 2022.3.22f1, Windows x64, Direct3D 11,
GeForce RTX 4090. Core `8116cd6`, ANDC `1b691ad`, adapter `3c20cd8`,
Luma4 1.1.0 for all adapter loopbacks. Use the local checkouts, not just the
version strings in the manifests. These tests do not establish frame rate,
end-to-end latency or compression ratios for other data sets.

| Phase | Check | Result and follow-up |
| --- | --- | --- |
| 1. Optional contract | Core TransSync without the adapter, plus SDK VM | 16 native and 9 VM checks passed. The active byte length drives capacity, snapshots and retries. An over-budget field does not block other fields or RPCs. |
| 2. Pose provider | `IntegrationProbe.Run`, 180 holdout poses, 51 joints plus Hips | Min/mean/max 124/129.05/134 bytes including the six-byte header. Maximum rotation error 0.24932 degrees at 0.25 degrees requested. Zero managed bytes on the measured thread for 32 warm provider round trips, not the entire Unity pipeline. Corrupt packets and insufficient space were rejected. |
| 3. Selection | `IntegrationProbe.Run`, editor | Profile discovery, lookup, assignment and cache invalidation passed. Default does not require a provider. |
| 4. Native loopback | `PoseLoopback.Run`, native encoder, texture, decoder and rig | Standard 333 bytes, two compressed poses 218 and 221 bytes on the animated fixture. These are different poses, not a matched ratio. Tiny budget skipped only pose; a selection mismatch used the standard packet. |
| 5. GPU | `PaletteProbe.Run` | Maximum GPU vs. CPU joint difference 0.000017 degrees across three valid compressed samples. Skinned hand error below 0.002 m. Held the previous pose on a single-bit CRC change and on an incompatible schema, then applied a new compressed frame and standard v4. The probe checks the received field against the sent bytes on each step. A reload issue in derived model weights was fixed in ANDC and retested. |
| 6. VRChat | Worlds SDK 3.10.4-beta.2, Unity Editor ClientSim | Passed in a fresh project using `PaletteWorld.Simulate`. Compiled and checked 21 Udon programs. Both reference poses matched and the skin matrix changed. ClientSim is the acceptance target; no desktop login is required. |
| 7. Arrays | `ArrayProbe.Run`, identical inputs with and without compression | 64 blend shapes: 194 to 161 bytes. 16 local transforms: 643 to 303 bytes. TSMP payload: 879 to 506 bytes including messages. Checked 7 lossless column types, receiver selection, mismatched count, corruption, recovery, small-packet fallback and field deferral. Native and SDK VM receive-policy suites passed 51 and 53 checks respectively. |

## ClientSim acceptance

The scene used the two Luma4 frames exported by the native test. The Udon probe
read the pose and skin textures for each input before switching to the next one.
The Hips position X and left hand quaternion X each matched the native reference
within 0.0005. The skin texture contained the same root X and valid local pose
flags on both frames. The first matrix row changed as shown below.

| Frame | Hips X | Left hand quaternion X | Skin matrix row 0 (xyz, rounded) |
| --- | ---: | ---: | --- |
| 0 | 0.005145391 | 0.06565278 | (0.92, -0.36, -0.15) |
| 1 | 0.01514539 | 0.1309806 | (0.69, -0.61, -0.39) |

Unity exited with code 0 and logged `ANDC ClientSim passed=True active=True errors=False`.
The probe checked both the simulator instance and local player. This is a
two-frame functional check, not a sustained streaming benchmark.

## Earlier optional SDK export

The Unity editor printed `Build Finished, Result: Failure` while packaging the
SDK scene despite the SDK returning a file and launching Build & Test. The same
line appears in earlier TSMP world exports without ANDC on Unity 2022.3.22f1,
including the November 2026 GPU skin test. It predates this integration. A separate
`AssetBundle.LoadFromFile` opened the 374092-byte test bundle and listed exactly
`Assets/PaletteWorld.unity`. This export was independent of the ClientSim test;
no desktop client result is claimed.
