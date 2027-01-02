# Integration checks

## Analyzer framing

With the analyzer installed, run `FramingProbe.Run` after preparing both model sets.
For 1,200 numeric frames with corrections stored as floats, the estimated mean
61.64 B, P99 173 B and peak 173 B matched actual single-field payloads. For 6,179
poses the grouped 160 B trial estimated mean 173.31 B and peak 190 B including
31 B framing; the uncompressed TSMP reference was 358 B. This trial starts cold;
the comparison below starts after 64 warmup frames.

## Model selection

Run `Prepare.ps1` after generating Extended128, Calibrated128 and generalization.andcposes
in the ANDC validation project. Use `-executeMethod ModelSelectionProbe.Run` in Unity
2022.3.22f1 (Windows Editor). This measures the adapter, including its FitBudget retry,
not just the codec. The same 6,179 held-out dance frames, 51 joints, identity hips,
0.25 degree bound and 64 warmups are used for every row. Bytes exclude the 6-byte
pose wrapper; time is per encode, not capture, rendering or transmission.

| Models | Limit (B) | Accepted | Mean / peak (B) | Encode (us) |
|---|---:|---:|---:|---:|
| Linear128 | none | 6179 | 146.34 / 181 | 64.10 |
| Extended128 | none | 6179 | 141.31 / 166 | 64.16 |
| Three, every 30 | none | 6179 | 142.59 / 192 | 68.46 |
| Three, every 1 | none | 6179 | 140.45 / 158 | 186.34 |
| Linear128 | 160 | 6157 | 146.19 / 159 | 65.20 |
| Extended128 | 160 | 6175 | 141.26 / 159 | 64.48 |
| Three, every 30 | 160 | 6179 | 142.36 / 159 | 68.01 |
| Three, every 1 | 160 | 6179 | 140.45 / 158 | 186.43 |

The group adds Extended128 and Calibrated128 to Linear128. Reported sizes cover
accepted packets only. Worst angular error was 0.249746 degrees. Without a hard limit,
periodic selection actually increased the maximum on this recording.
For GPU loopback use `PaletteProbe.Multi` and `NumericGpuProbe.Multi` without `-quit`.
The latter also needs a distinct 128-channel model named ChannelLights.andc in
Assets/Generated before preparation (fit 36 bytes on lights-train.csv).

## Shared payload retry

`FrameBudgetProbe.Run` uses four independent senders with the same synchronized holdout
motion, 51 joints, Linear128 Adaptive, 0.25 degrees. Unity 2022.3.22f1 Editor, Windows,
64 warmups then 1,200 frames per row. Times include native capture, compression, payload
build and commit, not textures or transport. Decoding every emitted pose measured at most
0.249660 degrees. Counts are scheduled fields, not received video frames.

| NetworkFrame cap | Poses sent / 4,800, off → on | Complete frames / 1,200 | Mean send us |
| --- | --- | --- | --- |
| 1,024 B | 4,800 → 4,800 | 1,200 → 1,200 | 280.82 → 281.73 |
| 600 B | 4,632 → 4,669 | 1,032 → 1,069 | 279.01 → 295.92 |
| 560 B | 3,600 → 3,600 | 0 → 0 | 279.20 → 283.44 |

At 600 B one retry reduced deferrals from 168 to 131 (+6.1% send time).
It cannot reclaim earlier fields or guarantee that a severely undersized frame will fit.
Use a Core with `EncoderNativeSendState.FitRemainingPayload` to run the comparison.

## Numeric field measurements

Run `NumericBenchmark.Run` with the ANDC validation fixture `Generated/Lights.andc` copied by
`Prepare.ps1`. Unity 2022.3.22f1 Editor, Windows D3D11, 128 warmups then 1,200 independent
updates from the synthetic lighting holdout. One TransSync field per NetworkFrame, always sent.
Timing means cover native payload build/commit and application, not texture I/O or transport.
Sizes include the TSMP envelope. Timings vary across executions.

| Configuration | Min / mean / p95 / p99 / max B | Max error | Send / apply us |
| --- | --- | ---: | ---: |
| Raw | 537 / 537 / 537 / 537 / 537 | 0 | 4.74 / 12.66 |
| Default | 313 / 313 / 313 / 313 / 313 | .0009766 | 13.04 / 13.62 |
| Packed [0,1], .002 | 185 / 185 / 185 / 185 / 185 | .0019608 | 12.20 / 12.68 |
| Same range and tolerance, vector model | 69 / 73.64 / 69 / 185 / 185 | .0019858 | 15.17 / 14.81 |

All values were applied. The model reduces the mean by 60.2% vs range-matched packing,
at extra CPU cost. It does not reduce peak size on this input.

With the same data and model, a second run compared Standard (73.64 B mean, 185 B peak,
12.46 / 11.25 us) with Bounded Compact/2 (57 / 61.64 / 57 / 173 / 173 B,
13.78 / 14.94 us). Both applied all 1,200 updates with max error .0019858.
The 12 B saving is not a speedup. `NumericGpuProbe.Run` checked both layouts at
frames 1, 25, 100 and 101 through Luma4 and channel 0. All 1,024 GPU values differed
from the CPU by less than .00001 and from the source by at most .001945.

With ANDC 0.3.0, enable **Quantize Corrections** on the numeric `Lights.andc`
importer, apply and repeat both probes. The compact NetworkFrame size in this
run was 57 / 59.47 / 57 / 105 / 173 B, maximum error .0019997. Frame 25
fell from 173 to 99 B and frame 100 still took 173 B. These sizes include
25 B of NetworkFrame overhead for this one-field example. The 148 B value
limit covers the 7 B provider prefix plus the 141 B packed ANDC body.
Neither the mean nor p99 guarantees delivery under a smaller limit.

## Typed field integration

Core `1c6109c`, adapter `ad65455`, Unity 2022.3.22f1, Windows x64,
Direct3D 11, GeForce RTX 4090. These checks use the local package paths
in the validation manifest. They do not require Core to reference ANDC.

- Core without ANDC: 20 native scheduling and compression checks, 51 receive
  policy checks. Udon VM: 9 scheduling and 53 receive checks, including client compilation.
- `FieldProbe.Run`: all 15 original field types round-tripped losslessly and
  rejected modified bodies. Eight native Luma4 graphics passes checked component
  and field selection, byte limit, incompatible receiver, disabled receive,
  cache rebuild, changed array length and restored values inside callbacks.
- `FieldBuild.Run`: standalone Windows x64 Mono build and execution succeeded
  twice. The actual player transmitted 327, 555 and 327 payload bytes over
  Luma4. It applied three fields on each frame and invoked the position callback
  once per frame. This checks non-editor provider discovery, not IL2CPP stripping.
- `PaletteProbe.Run`: the GPU read position index 7 from an independent
  field alongside a skin palette. Types were 16, 16, 13, 16, 16, 16. Corrupt
  or mismatched pose data did not stop updates to the other field.
- `PaletteWorld.Simulate`: 21 non-empty Udon programs. Two Luma4 inputs
  in ClientSim gave Y values 0.2495136 and 1.249521 (targets 0.25 and 1.25,
  limit 0.0005), both type 16. ClientSim was active and reported no probe errors.
  This is GPU consumption, not ANDC execution on the Udon CPU or a live world test.

### CPU and payload measurements

`FieldBenchmark.Run` uses a native Unity editor process with a D3D11 device.
Each row uses 128 warm-up frames followed by 4096 samples. Each frame updates
an array of N sinusoidal positions and an integer cue and sends the same
128 boolean flags. Send mode is Always, position tolerance is 0.0005 per
component. Inputs are identical for each pair. The default provider can
send raw data when smaller. Sizes include the whole NetworkFrame but no
texture or media transport overhead.

| N | Mode | Bytes/frame | Send us | Apply us | Missing | Max component error |
| ---: | --- | ---: | ---: | ---: | ---: | ---: |
| 4 | None | 219 | 6.43 | 27.27 | 0 | 0 |
| 4 | ANDC | 139 | 11.26 | 30.85 | 0 | 0 |
| 32 | None | 555 | 7.01 | 29.25 | 0 | 0 |
| 32 | ANDC | 327 | 15.59 | 34.66 | 0 | 0.00048828 |
| 128 | None | 1707 | 10.75 | 48.75 | 0 | 0 |
| 128 | ANDC | 939 | 28.74 | 42.17 | 0 | 0.00048828 |

Times are means in microseconds. Send covers native frame construction and
commit. Apply covers parsing the same payload, restoring typed fields and
invoking callbacks. Input generation, texture rendering, GPU readback and
network delay are excluded. A miss counts an invalid frame, missing field,
wrong cue or callback count, or wrong position array length. The 24,576
samples measure software dispatch, not transport loss.

All six rows averaged one sender and 19 receiver `GC.Alloc` events per frame.
The recorder counted eight deliberate allocations as eight events. The
recorder's values are durations, not bytes; `GC.GetAllocatedBytesForCurrentThread`
also returned zero for a known allocation on this runtime. No allocated-byte
claim is made for these measurements.

### Clean checkout repeat

Adapter `5484daa`, Core `ea5d65d`, ANDC `dd4fa9b`, Unity 2022.3.22f1,
Windows x64, D3D11, RTX 4090. Starting without generated fixtures, the Mono
Player applied three variables per frame (327, 555, 327 B), and the Editor
passed all 15 field types and eight loopback steps. The benchmark used the
same 128 warm-ups and 4,096 samples per row as above. No misses were recorded.

| Positions | Standard / ANDC B | Send µs | Apply µs | Peak component error with ANDC |
| ---: | ---: | ---: | ---: | ---: |
| 4 | 219 / 139 | 6.89 / 11.40 | 29.89 / 32.36 | 0 |
| 32 | 555 / 327 | 7.74 / 14.57 | 31.78 / 31.92 | 0.00048828 |
| 128 | 1707 / 939 | 11.44 / 27.51 | 53.30 / 39.42 | 0.00048828 |

These are repeat measurements, not a comparison between releases. Run
`FieldBenchmark.Run` to measure local CPU costs. The throughput and
allocation caveats above still apply.

## Earlier packed-stream integration

Local development snapshot, Unity 2022.3.22f1, Windows x64, Direct3D 11,
GeForce RTX 4090. Core `8116cd6`, ANDC `1b691ad`, adapter `3c20cd8`,
Luma4 1.1.0 for all adapter loopbacks. Use the local checkouts, not just the
version strings in the manifests. These tests do not establish frame rate,
end-to-end latency or compression ratios for other data sets.

| Phase | Check | Result and follow-up |
| --- | --- | --- |
| 1. Optional contract | Core TransSync without the adapter, plus SDK VM | 16 native and 9 VM checks passed. The active byte length drives capacity, snapshots and retries. An over-budget field does not block other fields or RPCs. |
| 2. Pose provider | `IntegrationProbe.Run`, 180 holdout poses, 51 joints plus Hips | Min/mean/max 124/129.05/134 bytes including the six-byte header. Maximum rotation error 0.24932 degrees at 0.25 degrees requested. The earlier zero-byte allocation reading is inconclusive; see the calibration above. Corrupt packets and insufficient space were rejected. |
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
