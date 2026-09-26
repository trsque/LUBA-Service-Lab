# LUBA Service Lab 0.7.5

## English error database

- Fixed packaging of `ErrorCatalog.en.jsonl`: MSBuild no longer treats `.en` as a satellite culture and the catalog is embedded in the main executable assembly under a stable logical name.
- Re-audited the supplied `Error Code 错误码_20260616.xlsx`: 742 numeric rows, consisting of 741 error codes and code `0` (`Request succeeded`).
- Confirmed there are 741 unique error codes, no duplicate codes and no missing error names.
- All displayed error names and recommendations remain in English. Older hand-written Russian descriptions no longer override the official XLSX records.
- Filled nine empty recommendation fields with an explicit English notice that the official database supplied no recommendation.
- Replaced two non-English recommendation fields with English wording.
- Added a visible runtime check: `English DB: 741/741`.
- Confirmed code `2000801`: `Bumper trigger` / `Check if there is an obstacle in front of the bumper`.
- Code `9023` is not present in the supplied official XLSX and remains explicitly unknown rather than receiving an inferred description.
