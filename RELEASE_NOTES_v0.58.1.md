# LUBA Service Lab v0.58.1 — Forensic Lab navigation fix

- Fixes v0.58.0 regression: the Forensic Lab content was implemented but not reachable because the main diagnostic TabControl deliberately hides its tab headers.
- Adds a visible **⌕ Forensic Lab** button to the left-hand workspace navigation, between **Ошибки робота** and **ChatGPT логи**.
- The new action selects `ForensicLabTab` through the existing navigation controller and participates in menu collapse and selection highlighting.
- Adds a static regression check that fails if the Forensic Lab tab exists without a reachable navigation button.
- All existing archive analysis remains offline and read-only. No changes to robot actuation or downloaded source files.
