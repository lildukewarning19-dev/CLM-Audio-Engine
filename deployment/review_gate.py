# SPDX-License-Identifier: GPL-3.0-only
"""Fail-closed review contract for an unsigned HS80 reference package.
This is not a signer, installer, or INF generator. Human review and real
hardware evidence are required; a passing JSON file is not certificate proof.
"""
import argparse
from datetime import datetime
import hashlib
import json
import re
import sys
import uuid
from pathlib import Path
from factory_chain_check import validate_candidate, read_inf, sections, assignments

MODEL = r"USB\VID_1B1C&PID_0A88&MI_00"
RENDER = uuid.UUID("65e8773e-8f56-11d0-a3b9-00a0c9223196")
HS80_SPEAKER = uuid.UUID("dff21ce1-f70f-11d0-b917-00a0c9223196")
HS80_MICROPHONE = uuid.UUID("dff21be1-f70f-11d0-b917-00a0c9223196")
PACKAGE_FILES = ("CLM-ApoComponent.inf", "CLM-HS80-Extension.inf", "ClmApo.dll")

def valid_sha(value):
    return isinstance(value, str) and re.fullmatch(r"[0-9a-fA-F]{64}", value) is not None

def guid(value):
    try:
        return uuid.UUID(value)
    except (TypeError, ValueError, AttributeError):
        return None

def specific_category(value):
    g = guid(value)
    return g is not None and g.int != 0

def blockers(m):
    if not isinstance(m, dict):
        return ["invalid manifest object"]
    result = []
    target = m.get("target", {})
    review = m.get("review", {})
    if not isinstance(target, dict) or not isinstance(review, dict):
        return ["invalid target/review object"]
    if m.get("schema_version") != 1 or m.get("stage") != "reviewed_unsigned_wdk_candidate":
        result.append("reviewed unsigned candidate status required")
    if target.get("hardware_id") != MODEL or str(target.get("base_inf", "")).lower() != "wdma_usb.inf" or target.get("architecture") != "AMD64":
        result.append("exact reference model/base driver/x64 target required")
    if not valid_sha(review.get("physical_evidence_sha256")):
        result.append("reviewed physical evidence digest required")
    if guid(review.get("render_interface_category")) != RENDER:
        result.append("verified KS render interface required")
    ref = review.get("render_interface_reference")
    if ref != "global":
        result.append("exact nonempty KS render reference required")
    render_term = guid(review.get("render_terminal_category"))
    capture = review.get("capture_terminal_categories")
    if render_term != HS80_SPEAKER:
        result.append("specific physical render terminal category required (not ANY)")
    if not isinstance(capture, list) or not capture or not all(specific_category(c) for c in capture):
        result.append("specific capture terminal categories required")
    else:
        categories = [guid(c) for c in capture]
        if HS80_MICROPHONE not in categories:
            result.append("observed HS80 microphone category required")
        if render_term in categories:
            result.append("render/capture category collision; no safe binding")
    for key in ("all_capture_paths_reviewed", "factory_effect_inventory_complete",
                "factory_effect_chain_preservation_reviewed", "effect_context_preservation_reviewed",
                "publisher_identity_reviewed"):
        if review.get(key) is not True:
            result.append(key + " must be independently reviewed")
    # Microsoft-managed APO vendor identifier; shape alone does not prove assignment.
    component = review.get("publisher_component_id")
    if not isinstance(component, str) or not re.fullmatch(r"SWC\\VEN_[A-Z0-9]{4}&AID_[A-Z0-9]{4}(?:&SUBSYS_[A-Z0-9]{8})?(?:&REV_[A-Z0-9]{4})?", component):
        result.append("verified Microsoft APO component identity required")
    for key in ("publisher_name", "reviewer"):
        v = review.get(key)
        if not isinstance(v, str) or not v.strip() or "\n" in v or "\r" in v:
            result.append(key + " required")
    hashes = review.get("approved_unsigned_package_sha256")
    if not isinstance(hashes, dict) or set(hashes) != set(PACKAGE_FILES) or not all(valid_sha(v) for v in hashes.values()):
        result.append("reviewed exact INF and DLL digests required")
    return result

def verify_package(m, directory):
    problems = blockers(m)
    if problems:
        return problems
    root = Path(directory)
    if not root.is_dir():
        return ["package directory missing"]
    # Reject any unexpected executable/package files; signed returns need separate verification.
    expected = set(PACKAGE_FILES)
    found = {p.name for p in root.iterdir()}
    if found != expected:
        return ["unsigned staging directory must contain only the reviewed three files"]
    for name in PACKAGE_FILES:
        p = root / name
        if p.is_symlink() or not p.is_file():
            problems.append(name + " must be a regular file")
            continue
        if hashlib.sha256(p.read_bytes()).hexdigest().lower() != m["review"]["approved_unsigned_package_sha256"][name].lower():
            problems.append(name + " changed after review")
    if problems:
        return problems
    # Review hashes alone cannot approve an extension with a broader binding or
    # missing factory effect. Recheck the effective declared candidate.
    try:
        extension = read_inf(root / "CLM-HS80-Extension.inf")
        component = read_inf(root / "CLM-ApoComponent.inf")
        if re.search(r"@[A-Z][A-Z0-9_]*@", extension + component):
            raise ValueError("unresolved provisioning placeholders")
        validate_candidate(extension)
        x = sections(extension)
        c = sections(component)
        if assignments(x["clm_component"]).get("componentids","").upper() != m["review"]["publisher_component_id"][4:].upper():
            raise ValueError("extension component identity mismatch")
        if not any(row.upper().endswith("," + m["review"]["publisher_component_id"].upper()) for row in c["clmmodels.ntamd64.10.0...22621"]):
            raise ValueError("component model identity mismatch")
        for name, ss in (("CLM-HS80-Extension.inf", x), ("CLM-ApoComponent.inf", c)):
            if assignments(ss["strings"]).get("publisher") != m["review"]["publisher_name"]:
                raise ValueError("publisher identity mismatch")
            # Exact prepared sections, aside from reviewed publisher/identity/date.
            # If the actual package needs other changes, update and independently
            # review the source template first. Hash approval alone cannot
            # authorize extra directives, a different CLSID, or disabled PETrust.
            driverver = assignments(ss["version"]).get("driverver", "")
            match = re.fullmatch(r"(\d{2}/\d{2}/\d{4}),0\.3\.5\.0", driverver)
            if not match:
                raise ValueError("unexpected driver date/version")
            datetime.strptime(match.group(1), "%m/%d/%Y")
            component_id = m["review"]["publisher_component_id"]
            template = read_inf(Path(__file__).with_name(name + ".template"))
            template = template.replace("@APPROVED_DATE@", match.group(1)).replace("@VERIFIED_PUBLISHER@", m["review"]["publisher_name"]).replace("@APPROVED_COMPONENT_HWID@", component_id).replace("@APPROVED_COMPONENT_ID_WITHOUT_SWC_PREFIX@", component_id[4:])
            if sections(template) != ss:
                raise ValueError("reviewed package differs from exact prepared template: " + name)
    except (ValueError, OSError, KeyError) as exc:
        problems.append("candidate structure: " + str(exc))
    return problems

def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--manifest", default=str(Path(__file__).with_name("binding-review.json")))
    ap.add_argument("--package")
    ap.add_argument("--expect-pending", action="store_true", help="CI expects the public pending manifest to deny readiness")
    args = ap.parse_args()
    if args.expect_pending and args.package:
        ap.error("--expect-pending cannot check a package")
    try:
        manifest = json.loads(Path(args.manifest).read_text(encoding="utf-8-sig"))
        problems = verify_package(manifest, args.package) if args.package else blockers(manifest)
    except (ValueError, OSError, TypeError) as exc:
        print("FAIL:", exc, file=sys.stderr)
        return 3
    if problems:
        print("BLOCKED: no WDK candidate or installation authorized.")
        for p in problems:
            print(" -", p)
        return 0 if args.expect_pending else 2
    if args.expect_pending:
        print("FAIL: pending public manifest unexpectedly passed.")
        return 4
    print("PASS: reviewed inputs match the unsigned WDK candidate. Not signed or installable.")
    return 0

if __name__ == "__main__":
    sys.exit(main())
