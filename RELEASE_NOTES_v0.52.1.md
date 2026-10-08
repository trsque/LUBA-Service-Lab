# LUBA Service Lab v0.52.1

## AI Diagnostics — TPM-safe sequential archive analysis

Field testing of v0.52.0 with an 839.3 MiB LUBA 2 service archive proved that merely splitting the
archive into 12 valid files was not enough: attaching all 12 parts to one GPT-5.6 Sol Responses request
could still exceed the organization's tokens-per-minute (TPM) window.

### New sequential pipeline

The large-archive workflow is now:

1. download the full service archive from the robot;
2. extract/filter/repack it locally into safe AI ZIP parts;
3. upload **one part only**;
4. analyze that part with GPT-5.6 Sol + Code Interpreter;
5. store a compact evidence digest with exact timestamps/codes/values;
6. delete the raw uploaded part from OpenAI;
7. continue with the next part;
8. after all parts are complete, run one final high-reasoning synthesis using only the evidence digests.

The final request therefore no longer attaches all heavy archive parts at once.

### TPM / rate-limit handling

- HTTP 429 and background Responses failures containing rate-limit / TPM errors are recognized explicitly.
- The application parses OpenAI's suggested retry delay when present.
- It waits automatically and retries instead of immediately ending the analysis with `AI ERROR`.
- Up to 8 attempts are allowed for a rate-limited response/conversation operation.
- The progress panel shows **TPM LIMIT · ОЖИДАНИЕ**, retry number and wait time.

### Part analysis

Each archive part is analyzed in an isolated temporary OpenAI conversation with Code Interpreter.
The intermediate output is an evidence-focused digest containing:
- files actually inspected;
- time range;
- error/event codes, counts and intervals;
- telemetry extrema and important changes;
- context around failures;
- subsystem observations;
- correlations;
- unknown/unreadable content;
- machine-readable facts.

Part analysis uses medium reasoning and a bounded 6,000-token output budget. The final synthesis uses
high reasoning and does not attach raw ZIP files.

### Usage accounting

- Token usage is accumulated across every part plus the final synthesis.
- The UI shows **Parts N/M** and running input/output/total tokens during the analysis.
- Per-part usage, synthesis usage and aggregate usage are saved separately to the local AI usage JSONL history.
- Follow-up chat remains attached to the final synthesis conversation, not to deleted raw archive parts.

## Existing v0.52.0 features retained

- automatic large-archive repackaging;
- manifest-backed lossless file segmentation;
- exact-duplicate removal;
- staged progress bar;
- robot archive download progress;
- manual **Export robot log archive** with destination-folder selection.
