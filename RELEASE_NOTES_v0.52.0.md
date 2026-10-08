# LUBA Service Lab v0.52.0

## AI Diagnostics — large archive repackaging

- Connected-robot AI analysis still starts from the real service archive downloaded from the robot.
- Archives larger than the OpenAI single-file limit are no longer rejected just because the original archive is over 500 MiB.
- Service Lab now prepares a local AI package before upload:
  - safely extracts ZIP, TAR, TAR.GZ and TAR.ZST/ZST sources;
  - removes byte-identical duplicate files;
  - excludes obvious media/executable/core-dump payloads from the AI log package while recording every skipped item in the manifest;
  - splits oversized individual files losslessly into numbered segments;
  - repacks diagnostic data into multiple ZIP parts with a target of roughly 10 parts and a hard per-part safety ceiling below the API limit;
  - writes `AI_PACKAGE_MANIFEST.json` into every part so Code Interpreter can treat the parts as one original service archive and reconstruct segmented files when required.
- AI parts are uploaded sequentially to the same OpenAI conversation and attached to the Code Interpreter analysis.
- The AI prompt explicitly requires all package parts to be inspected before a final diagnosis.
- Temporary local AI staging data is deleted best-effort after the parts have been uploaded/analyzed.
- OpenAI HTTP operations no longer use the old fixed client timeout; cancellation is controlled by the user/session cancellation token.

## AI staged progress UI

The AI page now shows a full-width progress area with:
- current stage;
- overall percentage;
- detailed current operation;
- determinate progress where real progress is available;
- indeterminate activity while the robot/OpenAI is preparing or processing.

Stages include:
1. preparation;
2. robot archive download;
3. OpenAI conversation creation;
4. archive extraction;
5. diagnostic-data selection;
6. repackaging;
7. AI package ready;
8. upload part N/M;
9. start AI analysis;
10. OpenAI queued / analyzing;
11. final report generation;
12. complete.

Robot archive transfer bytes are bridged into the AI progress indicator, so a large download no longer appears frozen.

## Manual robot log archive export

- Added **Export robot log archive** directly on the AI Diagnostics page.
- The operator chooses the destination folder before transfer.
- The full original service archive is downloaded from the connected robot and saved to the selected folder.
- Manual export does **not** start OpenAI and consumes no AI tokens.
- The same download progress area shows transfer state and completion path.

## Safety / evidence

- Repackaging never invents diagnostic values.
- Exact duplicate removal is byte-identical only.
- Large files are split losslessly and mapped in the manifest.
- Skipped media/executable/core files remain listed in the manifest so the AI report can disclose that they were not inspected.
