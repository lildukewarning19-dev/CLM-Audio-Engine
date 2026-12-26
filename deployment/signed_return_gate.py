# SPDX-License-Identifier: GPL-3.0-only
"""Read-only integrity/provenance check for the returned HS80 driver package.

A matching manifest is not a signature, publisher authorization, or hardware
qualification. VERIFY_SIGNED_RETURN.ps1 performs the separate trust checks.
The actual unsigned review and signed-return manifest remain outside Git.
"""
import argparse
import hashlib
import json
import re
import stat
import struct
import sys
from pathlib import Path

from review_gate import verify_package, valid_sha

SIGNED_FILES = (
    "component/CLM-ApoComponent.inf",
    "component/ClmApo.dll",
    "component/CLM-ApoComponent.cat",
    "extension/CLM-HS80-Extension.inf",
    "extension/CLM-HS80-Extension.cat",
)
CERT_FILES = tuple(p for p in SIGNED_FILES if p.endswith((".cat", ".dll")))

def sha(data):
    return hashlib.sha256(data).hexdigest()

def read_json(path):
    def unique(pairs):
        result = {}
        for k, v in pairs:
            if k in result:
                raise ValueError("duplicate JSON key: " + k)
            result[k] = v
        return result
    return json.loads(Path(path).read_text(encoding="utf-8-sig"), object_pairs_hook=unique)

def reviewed_text(v):
    return isinstance(v, str) and bool(v.strip()) and len(v) <= 300 and not any(c in v for c in "\r\n\0")

def manifest_errors(m, review_bytes):
    if not isinstance(m, dict):
        return ["invalid signed-return manifest"]
    errors = []
    if m.get("schema_version") != 1 or m.get("stage") != "official_return_independently_reviewed":
        errors.append("reviewed official signing return required")
    for k in ("submission_reference", "reviewer", "official_publisher"):
        if not reviewed_text(m.get(k)):
            errors.append(k + " required")
    if not isinstance(m.get("source_commit"), str) or not re.fullmatch(r"[0-9a-f]{40}", m["source_commit"]):
        errors.append("exact source commit required")
    if m.get("unsigned_review_sha256") != sha(review_bytes):
        errors.append("unsigned review digest mismatch")
    for k, paths in (("returned_files_sha256", SIGNED_FILES), ("signer_cert_sha256", CERT_FILES)):
        h = m.get(k)
        if not isinstance(h, dict) or set(h) != set(paths) or not all(valid_sha(v) for v in h.values()):
            errors.append(k + " must include exact files and independently reviewed SHA256 digests")
    for k in ("signed_return_provenance_reviewed", "wdk_on_exact_unsigned_candidate_passed"):
        if m.get(k) is not True:
            errors.append(k + " required")
    return errors

def no_links(p):
    info = p.lstat()
    return not p.is_symlink() and not (getattr(info, "st_file_attributes", 0) & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 1024))

def exact_layout(root, paths):
    if not root.is_dir() or not no_links(root):
        raise ValueError("package must be a regular directory, not a link/reparse point")
    dirs = {str(Path(p).parent).replace("\\", "/") for p in paths} - {"."}
    expected = dirs | set(paths)
    # Fixed two-level package layout. Reject extras and do not descend into links.
    found = set()
    for child in root.iterdir():
        relative = child.name
        if not no_links(child) or relative not in expected:
            raise ValueError("unexpected package entry or link: " + relative)
        found.add(relative)
        if relative in dirs:
            if not child.is_dir():
                raise ValueError("missing directory: " + relative)
            for leaf in child.iterdir():
                entry = relative + "/" + leaf.name
                if entry not in paths or not no_links(leaf) or not leaf.is_file():
                    raise ValueError("unexpected package entry or link: " + entry)
                found.add(entry)
        elif not child.is_file():
            raise ValueError("not a regular file: " + relative)
    if found != expected:
        raise ValueError("incomplete exact package layout")

def pe_body(blob, signed, expect_dll=True):
    """Strict x64 DLL comparison, excluding only checksum and certificate table.

    Require an append-only Authenticode table. Reject arbitrary overlays after
    the table or changes to headers/sections. SignTool must still verify trust.
    """
    if len(blob) < 256 or blob[:2] != b"MZ":
        raise ValueError("not a PE DLL")
    pe = struct.unpack_from("<I", blob, 0x3c)[0]
    if pe < 64 or pe + 24 > len(blob) or blob[pe:pe+4] != b"PE\0\0":
        raise ValueError("invalid PE header")
    machine, count, _, _, _, opt_size, flags = struct.unpack_from("<HHIIIHH", blob, pe+4)
    opt = pe + 24
    if machine != 0x8664 or bool(flags & 0x2000) != expect_dll or not count or count > 96:
        raise ValueError("expected x64 " + ("DLL" if expect_dll else "executable"))
    if opt_size < 152 or opt+opt_size+count*40 > len(blob) or struct.unpack_from("<H", blob, opt)[0] != 0x20b:
        raise ValueError("invalid PE32+ optional/section headers")
    if struct.unpack_from("<I", blob, opt+108)[0] < 5:
        raise ValueError("missing PE security directory")
    checksum = opt + 64
    security = opt + 112 + 4*8
    offset, size = struct.unpack_from("<II", blob, security)
    if signed:
        if offset % 8 or offset < opt+opt_size+count*40 or size < 8 or offset+size != len(blob):
            raise ValueError("expected append-only embedded certificate table")
        for i in range(count):
            raw_size, raw_off = struct.unpack_from("<II", blob, opt+opt_size+i*40+16)
            if raw_size and (not raw_off or raw_off+raw_size > offset):
                raise ValueError("certificate overlaps PE section")
        pos = offset
        while pos < len(blob):
            if pos+8 > len(blob):
                raise ValueError("incomplete certificate header")
            length, revision, kind = struct.unpack_from("<IHH", blob, pos)
            if length < 8 or pos+length > len(blob) or revision != 0x0200 or kind != 2:
                raise ValueError("unexpected embedded certificate entry")
            pos += (length+7) & ~7
        if pos != len(blob):
            raise ValueError("malformed certificate table padding")
        body = bytearray(blob[:offset])
    else:
        if offset or size:
            raise ValueError("approved input must be unsigned; review intermediate signing separately")
        body = bytearray(blob)
    body[checksum:checksum+4] = b"\0"*4
    body[security:security+8] = b"\0"*8
    return bytes(body)

def verify_return(unsigned_manifest, unsigned_root, returned_manifest, returned_root):
    unsigned_manifest = Path(unsigned_manifest)
    raw_review = unsigned_manifest.read_bytes()
    review = read_json(unsigned_manifest)
    returned = read_json(returned_manifest)
    errors = manifest_errors(returned, raw_review)
    if errors:
        return errors
    if not isinstance(review, dict) or review.get("source_commit") != returned.get("source_commit"):
        return ["returned source commit differs from independently reviewed unsigned source"]
    unsigned_root, returned_root = Path(unsigned_root), Path(returned_root)
    exact_layout(unsigned_root, ("CLM-ApoComponent.inf", "CLM-HS80-Extension.inf", "ClmApo.dll"))
    errors = verify_package(review, unsigned_root)
    if errors:
        return errors
    exact_layout(returned_root, SIGNED_FILES)
    for rel in SIGNED_FILES:
        file = returned_root / rel
        if sha(file.read_bytes()) != returned["returned_files_sha256"][rel].lower():
            errors.append("returned file digest mismatch: " + rel)
        if rel.endswith(".inf") and file.read_bytes() != (unsigned_root / file.name).read_bytes():
            errors.append("INF changed after review: " + rel)
    if errors:
        return errors
    unsigned_body = pe_body((unsigned_root / "ClmApo.dll").read_bytes(), False)
    signed_body = pe_body((returned_root / "component/ClmApo.dll").read_bytes(), True)
    if signed_body != unsigned_body + b"\0"*((-len(unsigned_body)) % 8):
        errors.append("DLL changed beyond checksum, signature table and required alignment")
    return errors

def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for arg in ("unsigned-manifest", "unsigned-root", "returned-manifest", "returned-root"):
        ap.add_argument("--" + arg, required=True)
    a = ap.parse_args()
    try:
        errors = verify_return(a.unsigned_manifest, a.unsigned_root, a.returned_manifest, a.returned_root)
    except (OSError, TypeError, ValueError, KeyError, struct.error) as e:
        errors = [str(e)]
    if errors:
        print("BLOCKED: no signed-return approval.")
        for error in errors:
            print(" -", error)
        return 2
    print("PASS: reviewed exact unsigned/returned files and PE payload match. Signature trust NOT checked here.")
    return 0

if __name__ == "__main__":
    sys.exit(main())
