# LUBA Service Lab v0.52.2

## AI Diagnostics — automatic continuation after max_output_tokens

This release fixes the live v0.52.1 failure where a forensic stage could end with:

`status=incomplete · reason=max_output_tokens`

For reasoning models, `max_output_tokens` covers visible answer tokens **and reasoning tokens**, so an otherwise valid forensic stage can exhaust its response budget before it has emitted the complete ledger.

### Automatic continuation
- `incomplete / max_output_tokens` is no longer treated as a fatal AI error.
- Service Lab preserves any text already emitted by the response.
- The same forensic stage is automatically continued up to five times.
- Isolated forensic stages use the Responses API `previous_response_id` chain.
- Stages running inside the main Conversation continue through the same Conversation state.
- Continuations are instructed not to repeat completed sections and to resume from the exact point of interruption.
- Text and token usage from all continuation chunks are merged into one logical stage result.
- TPM retry/backoff remains active independently for every continuation.

### Smarter output budgeting
The model remains **GPT-5.6 Sol with high reasoning** on every stage.

What changes is only visible-output verbosity:
- archive-part forensic extraction: **low verbosity**;
- hierarchical merge: **low verbosity**;
- global timeline/correlation dossier: **medium verbosity**;
- final service diagnosis: **high verbosity**.

This preserves reasoning depth while spending output on timestamps, evidence, sessions and node correlations rather than repeated prose.

Output budgets were also raised:
- per archive part: 12,000 tokens;
- merge block: 14,000 tokens;
- global dossier: 20,000 tokens;
- final diagnosis: 24,000 tokens plus automatic continuation when required.

### Forensic quality rules
Intermediate ledgers now explicitly require the model to:
- programmatically process relevant files before writing narrative;
- cover every node present, including normal/counterevidence channels;
- preserve source + session + exact timestamp + code/state/value evidence;
- aggregate repeated events by count/range/intervals while retaining representative timestamps;
- avoid repeating the same fact across sections;
- preserve precursor chains and temporal ordering.

The global/final stages explicitly require:
- session timelines for boot/work/dock/charge/service/recovery;
- node-by-time correlation around major events;
- PRECURSOR → TRIGGER → PRIMARY EVENT → SECONDARY EFFECT → RECOVERY chains;
- false leads/counterevidence;
- repair-target checks that distinguish the root cause from secondary symptoms.

### Progress UI
When a response budget is exhausted the progress panel now shows an automatic continuation state instead of **AI ERROR**. The current forensic stage continues without restarting the archive download or already completed parts.
