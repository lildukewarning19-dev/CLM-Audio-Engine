# SPDX-License-Identifier: GPL-3.0-only
"""Pure synthetic manifest tests; do not generate a release configuration."""
import copy
import json
from pathlib import Path
import sys
ROOT=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/"installer"))
import prepare_installer as g
pending=json.loads((ROOT/"installer/release-review.pending.json").read_text())
assert g.manifest_errors(pending,b"pending",{}, {})
commit="a"*40
review={"source_commit":commit}
returned={"source_commit":commit}
raw=b"synthetic only"
m=copy.deepcopy(pending)
m.update(stage="authorized_signed_lab",source_commit=commit,signed_return_manifest_sha256=g.sha(raw),reviewer="synthetic only",approval_reference="synthetic only",lab_preflight_reviewed=True,lab_preflight_evidence_sha256="b"*64,app_build_provenance_reviewed=True,installer_signer_cert_sha256="c"*64)
m["target"]["windows_build"]="26300"
m["app_unsigned_sha256"]={p:"d"*64 for p in g.APP_FILES}
m["app_signed_sha256"]={p:"e"*64 for p in g.APP_FILES}
m["app_signer_cert_sha256"]={p:"f"*64 for p in g.APP_FILES[:2]}
assert not g.manifest_errors(m,raw,review,returned)
for key,value in [("stage","pending"),("lab_preflight_reviewed",False),("source_commit","b"*40),("installer_signer_cert_sha256",""),("app_signer_cert_sha256",{}),("signed_return_manifest_sha256","b"*64)]:
    other=copy.deepcopy(m);other[key]=value
    assert g.manifest_errors(other,raw,review,returned),key
for key,value in [("hardware_id",r"USB\Class_01"),("base_inf","other.inf"),("base_driver_version","10.0.0.1"),("architecture","ARM64"),("windows_build",None)]:
    other=copy.deepcopy(m);other["target"][key]=value
    assert g.manifest_errors(other,raw,review,returned),key
m["stage"]="physical_release_qualified"
assert g.manifest_errors(m,raw,review,returned)
m["physical_review"]={k:True for k in g.PHYSICAL}
m["physical_review"]["evidence_sha256"]="a"*64
assert not g.manifest_errors(m,raw,review,returned)
for key in g.PHYSICAL:
    other=copy.deepcopy(m);other["physical_review"][key]=False
    assert g.manifest_errors(other,raw,review,returned),key
assert 'Approved=false' in (ROOT/"installer/PendingConfig.cs").read_text()
print("PASS: pending setup denied, exact target and source binding, signed lab and separate physical release gate; no installable configuration produced.")
