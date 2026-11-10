#!/usr/bin/env python3
"""Static regression guard for offline AP-COMM and workshop PDF references.

Runs without .NET or Excel libraries; the Windows workflow separately compiles
all embedded resources and the WPF application.
"""
from __future__ import annotations
import json
from pathlib import Path

root = Path(__file__).resolve().parents[1]
app = root / "src" / "LubaLinkInspector"
errors = json.loads((app / "Assets" / "MammotionErrorCodes.V251021.json").read_text(encoding="utf-8"))
docs = json.loads((app / "Assets" / "MammotionWorkshopReferences.v2026.json").read_text(encoding="utf-8"))

assert errors["version_label_from_files"] == "V251021_EN"
codes = errors["codes"]
assert len(codes) == 582, f"Missing codes: {len(codes)}"
assert len([c for c in codes if codes[c]["full_v25"]]) == 520
assert len([c for c in codes if codes[c]["data_center_2024"]]) == 368
assert len([c for c in codes if codes[c]["simplified_v25"]]) == 314
assert len(errors["statistics"]["duplicates_in_full_v25"]) == 6

# Preserve ambiguous duplicates rather than replacing one with another.
assert len(codes["401"]["full_v25"]) == 2
assert codes["7000107"]["full_v25"][0]["description_en"] == "1"
assert codes["2717"]["quality_flags"]
assert codes["125"]["full_v25"][0]["description_en"].lower().find("right front") >= 0
assert all(not c.startswith("-") for c in codes)

assert len(docs["documents"]) == 7
assert sum(d["pages"] for d in docs["documents"]) == 29
assert all(len(d["extracted_text"]) > 1000 for d in docs["documents"])
facts = docs["diagnostic_facts"]
assert len(facts["positioning"]["prefixes"]) >= 12
assert "LUBA 2 2024 charging station" in facts["led"]
assert "off" in facts["led"]["LUBA 2 2024 robot"][-1][0]
assert "quality_warnings" in facts

project = (app / "LubaLinkInspector.csproj").read_text(encoding="utf-8-sig")
for resource in ("MammotionErrorCodes.V251021.json", "MammotionWorkshopReferences.v2026.json"):
    assert resource in project, f"EmbeddedResource missing: {resource}"

catalog = (app / "Models" / "ApCommErrorCatalog.cs").read_text(encoding="utf-8")
assert "if (code" not in catalog or "code > 0" in catalog
assert "GetPublicError" in catalog
assert "QualityFlags" in catalog
assert "Full2025.Concat(error.Legacy2024).Concat(error.Simplified2025)" in catalog

error_ui = (app / "ErrorsWindow.xaml.cs").read_text(encoding="utf-8")
assert "GetDiagnosticDetails(row.Code)" in error_ui
assert "WorkshopReferenceCatalog.GetContextForPublicError" in error_ui
assert "new WorkshopReferencesWindow" in error_ui
ai = (app / "Services" / "OpenAiDiagnosticsService.cs").read_text(encoding="utf-8")
assert "WorkshopReferenceCatalog.AnalysisRules" in ai

print("Mammotion AP-COMM V251021: 582 codes, complete source provenance, ambiguous codes retained.")
print("Workshop references: 7 PDF text extracts, 29 pages, model/year-aware rules, embedded in EXE.")
