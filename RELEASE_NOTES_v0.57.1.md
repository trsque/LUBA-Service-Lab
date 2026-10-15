# LUBA Service Lab v0.57.1 — compact GPT archive from FULL + MINI

## Changed
- Replaces the 0.57.0 MAIN + MINI companion upload with a single combined GPT ZIP containing the FULL logs and retained MINI diagnostic traces.
- Extracts the original service archive into a temporary working directory, filters **only `.raw` files under MINI/.../sensorpub/** from the GPT copy, then repacks the rest.
- All BlackBox `.record` traces and other MINI data (GNSS/RTK, INS, IMU, VIO and odometry) are preserved. `.raw` in FULL or outside a MINI `sensorpub` subtree is preserved.
- ZIP is verified against the retained file inventory; its final closed size must be **strictly less than 500,000,000 bytes**. If filtering is insufficient, the app automatically splits into numbered ZIPs under that cap without deleting additional data.
- PACKAGE_MANIFEST.json and UI show the precise paths, file counts and uncompressed bytes of excluded image RAW; the original downloaded source archive is not modified.
- Identifies nested compressed archives containing filtered images and refuses to falsely report a clean export if they cannot be handled safely.
- Refreshes regressions for input ZIP and TAR.ZST, preservation of important MINI and FULL raw data, extension and path exactness, and source immutability.

## Caution
- Filtering `.raw` under MINI/sensorpub intentionally removes encoded camera image evidence from the **GPT export only**. Keep the original downloaded archive if detailed camera/VIO/optics forensics may be needed.
- 500 MB is an output upload ceiling, not a claim that every robot's combined ZIP will be one part. If the filtered output remains over the limit, upload all emitted parts to GPT.
- Physical motor pulses remain gated pending independently verified automatic motor stop; this release does not bypass those safeguards.
