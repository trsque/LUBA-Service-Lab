# LUBA Service Lab v0.56.0-test — integrated service diagnostics

## Changes now in application

### Electronics
- Redesigned ultrasonic sensor cards: FOUR large, individually labeled RAW values directly inside sensor zones; values glow only after actual RX changes.
- Redesigned bumper: LEFT / CENTER / RIGHT cards with direct RAW status text; center correctly remains unknown where the firmware provides only separate left/right signals, rather than fabricated data.
- Rain sensor: water-drop illumination reacts to an explicit binary trigger or a real factory rain-test PASS; no fake periodic animation.
- STOP/HOME/UNLOCK/START buttons: live indication from matching factory key test RX as well as the original end-of-test result, physical emergency stop unaffected.
- Connect Checking: larger fonts, large PASS/FAIL labels and green/red/yellow dot; confirmed unsupported model hardware hidden, other missing fields still visible as NO DATA; relevant/pass nodes sorted first.
- MOTOR HEALTH QUICK CHECK: real read-only controller sweep for wheels, cutters and PDT54, shows whether fresh response was observed. Automated brief physical pulses (including cutting disks) remain **DISABLED** until independently effective timeout/stop protection is proven; BLE STOP alone is not sufficient.

### Robot log exports
- Windows destination folder picker BEFORE starting PREPARE ZIP and normal Download Logs / Download & Analyze. Full original export retains its existing destination picker.
- Common download preflight: ask the mower's actual current associated SSID via OEM DevNet GetNetworkInfo 17/18, compare against Windows Wi-Fi SSID and effective local HTTP receive IP/interface. Display warning/Continue/Cancel for mismatch or unknown. Ethernet can share same LAN and is NOT categorically flagged as incompatible. An identical SSID still cannot guarantee guest-network/firewall reachability.
- Conditional MINI retention, using original **compressed source archive** size: source **<500,000,000 bytes** keeps MINI, source >= limit filters only MINI. Actual prepared ZIPs remain individually <500,000,000 bytes; when needed they split losslessly rather than silently discard extra data. Output filenames and PACKAGE_MANIFEST reflect retention policy.
- Only app-owned staged TAR.ZST is removed after verified successful packaging; full original export never modified.

### Identity, Wi-Fi and error decoding
- Firmware LB2P family recognized as LUBA 2, while exact retail SKU is never fabricated. Valid cached/service product name is preserved over an unavailable Mammotion Kit response.
- Windows DPAPI CurrentUser-protected per-SSID Wi-Fi password memory. On successful mower response, save encrypted; selecting same network refills masked password. Users can forget a saved SSID. Password-bearing BLE TX never enters HEX captures.
- An MctlSys systemUpdateBuf **type 1** must not be interpreted as a stored-error ring. Persistent error events are recognized from verified **type 2**, not arbitrary buffer integers.
- Explicit distinction between `get_errorcode` command ACK and full persistent error list. For generations returning ACK only, display a meaningful lack-of-history error and preserve RAW BLE evidence rather than claim "no faults".

### Parking complex scenario
- Initial/each cycle automatic dock departure uses independently documented OEM MctlNav **one-touch leave dock** (field 26, value 1), not a guessed wheelSet pulse while on charger. Still requires **real mower field verification** before claiming successful return/dock behavior.

## Not represented as finished

- Active sub-second cutter and wheel power-pulse testing: unsafe to enable without independent device-side stop guarantee; a command lasting <1s can cause continued blade spin or robot motion. Read-only checks are working, destructive pulse action is disabled.
- Cloud remote raw Linux process logs, authenticated remote diagnostics/SSH, speculative CAN/AGLX opcodes: no verified authorized transport, so not enabled. Offline archive analysis and existing local diagnostics remain.
- LB2P full persistent fault history: an ACK-only response does NOT prove full memory access; verified firmware-specific retrieval route requires further evidence.
- Exact commercial model beyond family labels and live Wi-Fi behavior still require physical testing on compatible hardware.
- First-cycle automatic undock/park is implemented with documented OEM command but requires on-device acceptance test.

**Windows CI compile and archive regression tests are required before merge/release.** Do not treat them as validation of physical blade stop or mower movement.
