# SPDX-License-Identifier: GPL-3.0-only
"""Test gate with synthetic data only. These are not physical or signing evidence."""
from pathlib import Path
import sys
import json
import copy
import hashlib
import tempfile

root = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / "deployment"))
import review_gate as gate

pending = json.loads((root / "deployment/binding-review.json").read_text())
assert gate.blockers(pending)
m = copy.deepcopy(pending)
m["stage"] = "reviewed_unsigned_wdk_candidate"
m["review"].update({
    "physical_evidence_sha256": "a"*64,
    "render_interface_category": str(gate.RENDER),
    "render_interface_reference": "global",
    "render_terminal_category": str(gate.HS80_SPEAKER),
    "capture_terminal_categories": [str(gate.HS80_MICROPHONE)],
    "all_capture_paths_reviewed": True,
    "factory_effect_inventory_complete": True,
    "factory_effect_chain_preservation_reviewed": True,
    "effect_context_preservation_reviewed": True,
    "publisher_component_id": r"SWC\VEN_TEST&AID_TEST",
    "publisher_name": "Synthetic test only",
    "publisher_identity_reviewed": True,
    "reviewer": "Synthetic test only",
    "approved_unsigned_package_sha256": {}
})
with tempfile.TemporaryDirectory() as td:
    rootdir = Path(td)
    for name in gate.PACKAGE_FILES:
        p = rootdir / name
        if name.endswith(".inf"):
            t=(root/"deployment"/(name+".template")).read_text()
            t=t.replace("@APPROVED_DATE@","12/25/2026").replace("@VERIFIED_PUBLISHER@",m["review"]["publisher_name"]).replace("@APPROVED_COMPONENT_HWID@",m["review"]["publisher_component_id"]).replace("@APPROVED_COMPONENT_ID_WITHOUT_SWC_PREFIX@",m["review"]["publisher_component_id"][4:])
            p.write_text(t)
        else:
            p.write_text("synthetic test, not a driver")
        m["review"]["approved_unsigned_package_sha256"][name] = hashlib.sha256(p.read_bytes()).hexdigest()
    assert not gate.blockers(m)
    assert not gate.verify_package(m, rootdir)
    for key, value in [
        ("capture_terminal_categories", []),
        ("capture_terminal_categories", ["10000000-0000-0000-0000-000000000002"]),
        ("render_interface_reference", "not-global"),
        ("render_terminal_category", str(gate.HS80_MICROPHONE)),
        ("capture_terminal_categories", [m["review"]["render_terminal_category"]]),
        ("render_terminal_category", "00000000-0000-0000-0000-000000000000"),
        ("factory_effect_inventory_complete", False),
        ("publisher_identity_reviewed", False),
        ("render_interface_category", "65e8773d-8f56-11d0-a3b9-00a0c9223196")]:
        changed = copy.deepcopy(m)
        changed["review"][key] = value
        assert gate.blockers(changed), key
    extension=rootdir/"CLM-HS80-Extension.inf"
    good=extension.read_text()
    extension.write_text(good.replace("%StreamClsidKey%,,%FactorySfx%","%StreamClsidKey%,,%ClmClsid%"))
    old_hash=m["review"]["approved_unsigned_package_sha256"][extension.name]
    m["review"]["approved_unsigned_package_sha256"][extension.name]=hashlib.sha256(extension.read_bytes()).hexdigest()
    assert gate.verify_package(m,rootdir), "structurally unsafe extension accepted even with its matching digest"
    extension.write_text(good)
    m["review"]["approved_unsigned_package_sha256"][extension.name]=old_hash
    assert not gate.verify_package(m,rootdir)
    component = rootdir/"CLM-ApoComponent.inf"
    original = component.read_text()
    component.write_text(original.replace("PETrust=true", "PETrust=false"))
    old_hash = m["review"]["approved_unsigned_package_sha256"][component.name]
    m["review"]["approved_unsigned_package_sha256"][component.name] = hashlib.sha256(component.read_bytes()).hexdigest()
    assert gate.verify_package(m,rootdir), "changed protected signature attribute accepted even with refreshed hash"
    component.write_text(original)
    m["review"]["approved_unsigned_package_sha256"][component.name] = old_hash
    assert not gate.verify_package(m,rootdir)
    (rootdir / gate.PACKAGE_FILES[0]).write_text("modified")
    assert gate.verify_package(m, rootdir)
    (rootdir / "unreviewed.dll").write_text("unexpected file")
    assert gate.verify_package(m, rootdir)
print("PASS: pending, capture collision, ANY association, missing OEM inventory, publisher, and tampered package gates")
