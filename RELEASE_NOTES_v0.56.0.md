# v0.56.0 — queued service improvements (TEST)

Changes prepared for Windows CI and live-robot validation:

- Robot Wi-Fi credential memory: encrypt saved SSID-password pairs under Windows DPAPI CurrentUser after ESP's positive CONNECT response; auto-fill masked password, allow Forget. Wi-Fi TX payloads continue to be excluded from HEX logs.
- Recognize LB2P firmware hardware family as LUBA 2 without inventing a retail model. Prefer independently verified cached/service product-name metadata.
- Fix false-positive persistent errors: a systemUpdateBuf type-1 payload is not a type-2 error ring. Avoid treating arbitrary raw integers as historical error codes.
- Request a download destination folder before PREPARE ZIP, full export and standard log downloads; cancel before opening listener. Run Wi-Fi/PC receiver-address preflight before every download, with Continue/Cancel and explicit unknown/Ethernet handling.
- PREPARE ZIP: originals under 500,000,000 bytes retain all MINI files; larger originals omit MINI. Finished ZIPs remain under 500,000,000 bytes, using multipart when needed. Full-original export remains untouched.
- More Electronics presentation and hardware diagnostics are under further verification. Automatic exposed-cutting-blade pulse testing is **not enabled** without a validated on-device stopping fail-safe. Short BLE writes/STOP do not guarantee bounded blade rotation.

Compatibility and safety: live mower verification is required, especially for Wi-Fi firmware responses, error-history retrieval, motor safety and networking in different LAN configurations. Automatic source-level and CI checks do not prove hardware behavior.
