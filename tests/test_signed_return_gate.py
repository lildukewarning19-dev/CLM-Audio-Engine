# SPDX-License-Identifier: GPL-3.0-only
"""Synthetic fixtures only; no runnable driver, signature or installable release."""
import copy
import json
import struct
import tempfile
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "deployment"))
import signed_return_gate as g
import review_gate as review

def dummy_pe():
    # Deliberately not executable; only headers used by the strict comparator.
    b = bytearray(513)
    b[:2] = b"MZ"
    struct.pack_into("<I", b, 0x3c, 64)
    b[64:68] = b"PE\0\0"
    struct.pack_into("<HHIIIHH", b, 68, 0x8664, 1, 0, 0, 0, 240, 0x2000)
    struct.pack_into("<H", b, 88, 0x20b)
    struct.pack_into("<I", b, 88+108, 16)
    b[-1] = 42
    return bytes(b)

def dummy_signed(blob):
    b = bytearray(blob + b"\0"*((-len(blob)) % 8))
    # Structurally shaped certificate table, NOT a cryptographic signature.
    struct.pack_into("<II", b, 88+112+32, len(b), 16)
    struct.pack_into("<I", b, 88+64, 123)
    b += struct.pack("<IHH", 16, 0x0200, 2)+b"NOTACERT"
    return bytes(b)

with tempfile.TemporaryDirectory() as tmp:
    root = Path(tmp)
    unsigned, signed = root / "unsigned", root / "returned"
    unsigned.mkdir()
    (signed/"component").mkdir(parents=True)
    (signed/"extension").mkdir()
    m = json.loads((ROOT/"deployment/binding-review.json").read_text())
    m["stage"] = "reviewed_unsigned_wdk_candidate"
    m["source_commit"] = "a"*40
    r = m["review"]
    r.update({
        "physical_evidence_sha256":"a"*64,
        "all_capture_paths_reviewed":True,
        "factory_effect_inventory_complete":True,
        "factory_effect_chain_preservation_reviewed":True,
        "effect_context_preservation_reviewed":True,
        "publisher_component_id":r"SWC\VEN_TEST&AID_TEST",
        "publisher_name":"Synthetic test only",
        "publisher_identity_reviewed":True,
        "reviewer":"Synthetic test only",
        "approved_unsigned_package_sha256":{}
    })
    for name in review.PACKAGE_FILES:
        if name.endswith(".inf"):
            t = (ROOT/"deployment"/(name+".template")).read_text()
            t=t.replace("@APPROVED_DATE@","01/01/2024").replace("@VERIFIED_PUBLISHER@",r["publisher_name"]).replace("@APPROVED_COMPONENT_HWID@",r["publisher_component_id"]).replace("@APPROVED_COMPONENT_ID_WITHOUT_SWC_PREFIX@",r["publisher_component_id"][4:])
            (unsigned/name).write_text(t)
        else:
            (unsigned/name).write_bytes(dummy_pe())
        r["approved_unsigned_package_sha256"][name]=g.sha((unsigned/name).read_bytes())
    for rel in g.SIGNED_FILES:
        p = signed/rel
        p.write_bytes((unsigned/p.name).read_bytes() if rel.endswith(".inf") else dummy_signed(dummy_pe()) if rel.endswith(".dll") else b"not a real catalog")
    um, sm = root/"unsigned-review.json", root/"signed-return.json"
    um.write_text(json.dumps(m))
    s = {
        "schema_version": 1, "stage":"official_return_independently_reviewed",
        "submission_reference":"synthetic only", "reviewer":"synthetic only",
        "official_publisher":"synthetic only", "source_commit":"a"*40,
        "unsigned_review_sha256":g.sha(um.read_bytes()),
        "signed_return_provenance_reviewed":True,
        "wdk_on_exact_unsigned_candidate_passed":True,
        "signer_cert_sha256":{p:"b"*64 for p in g.CERT_FILES},
        "returned_files_sha256":{p:g.sha((signed/p).read_bytes()) for p in g.SIGNED_FILES}
    }
    def check(v):
        sm.write_text(json.dumps(v))
        return g.verify_return(um,unsigned,sm,signed)
    assert not check(s), "pure byte/manifest checks should not claim crypto"
    for key,value in [("stage","pending"),("signed_return_provenance_reviewed",False),("wdk_on_exact_unsigned_candidate_passed",False),("source_commit",""),("source_commit","c"*40),("unsigned_review_sha256","c"*64),("signer_cert_sha256",{})]:
        other=copy.deepcopy(s);other[key]=value;assert check(other),key
    dll=signed/"component/ClmApo.dll"
    original=dll.read_bytes()
    corrupt=bytearray(original);corrupt[512]^=1;dll.write_bytes(corrupt)
    assert check(s), "hash mismatch"
    other=copy.deepcopy(s);other["returned_files_sha256"]["component/ClmApo.dll"]=g.sha(dll.read_bytes())
    assert check(other), "PE tampering accepted with refreshed hash"
    dll.write_bytes(original)
    inf=signed/"extension/CLM-HS80-Extension.inf"
    original_inf=inf.read_bytes()
    inf.write_bytes(original_inf+b"\n; changed")
    other=copy.deepcopy(s);other["returned_files_sha256"]["extension/CLM-HS80-Extension.inf"]=g.sha(inf.read_bytes())
    assert check(other),"changed INF accepted"
    inf.write_bytes(original_inf)
    assert not check(s)
    (signed/"component/surprise.exe").write_bytes(b"unexpected")
    try:
        check(s)
        raise AssertionError("unexpected file accepted")
    except ValueError as e:
        assert "unexpected" in str(e)
    for b in (b"not PE", dummy_signed(dummy_pe())+b"trailing", dummy_signed(dummy_pe())[0:512]):
        try:
            g.pe_body(b, True)
            raise AssertionError("invalid PE accepted")
        except ValueError:
            pass
assert g.manifest_errors({}, b"pending")
print("PASS: unsigned review binding, exact signed-return layout/hashes, INF and PE tamper rejection. No cryptographic signature tested.")
