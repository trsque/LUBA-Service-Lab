# LUBA Service Lab v0.49.0

## AI Diagnostics

This release adds a first-class AI service engineer inside LUBA Service Lab.

### Two analysis modes
- **Analyze connected robot** — sends a structured snapshot of actually received live telemetry to GPT-5.6 Sol. If the current capture file is available, it is uploaded as supporting evidence too.
- **Choose archive for analysis** — uploads the selected ZIP/ZST/TAR/JSONL/log file to OpenAI and gives it to Code Interpreter for programmatic inspection.

### Full AI reasoning
The app does not perform the final diagnosis locally. It collects evidence and the AI performs the complete engineering analysis:
- confirmed facts vs hypotheses vs unknowns
- key-event timeline
- subsystem analysis
- correlations
- root-cause ranking
- what is excluded / not confirmed
- next service checks
- pre-replacement validation
- after-repair validation

The embedded diagnostic instructions preserve Service Lab rules such as NONE != FAIL, network OFFLINE != hardware failure, raw-unit uncertainty, charging/BMS separation, 4G/IR/Charging common-module correlation, moisture/corrosion multi-fault pattern and wheel-motor/drive-board interaction.

### Archive analysis with Code Interpreter
Files are uploaded with purpose **user_data** and a 24-hour expiration. GPT-5.6 Sol receives them through the Responses API Code Interpreter container and is instructed to unpack archives, search all relevant logs, calculate counts/intervals/min/max/median and inspect context around key events.

### Follow-up chat
After the initial report the technician can continue asking questions in the same OpenAI Conversation. The archive remains attached to Code Interpreter for follow-up questions.

### API key
The repository contains only a placeholder. During GitHub Actions build, repository secret **OPENAI_API_KEY** is inserted into source immediately before compilation, so the produced EXE contains the key while the key is not committed to Git history. If the secret is absent, the application still builds but AI Diagnostics reports that the key is missing.

### Model
- OpenAI Responses API
- GPT-5.6 Sol
- reasoning effort: high
- Code Interpreter enabled
