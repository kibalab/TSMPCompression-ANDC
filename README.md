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

## Validation

The local Unity 2022.3.22f1 project resolves sibling checkouts via
`Validation~/Packages/manifest.json`. Adjust paths for your workspace. Run
`Validation~/Prepare.ps1` with the path to an ANDC checkout containing generated
models, holdout poses and the source rig, then run Unity with
`-batchmode -quit -force-d3d11 -projectPath <absolute Validation~ path> -executeMethod IntegrationProbe.Run`.
No training data or third-party rig is distributed here.
