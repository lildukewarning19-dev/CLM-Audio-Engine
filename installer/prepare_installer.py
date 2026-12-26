# SPDX-License-Identifier: GPL-3.0-only
"""Private packaging gate. No signing or installation; publish nothing automatically."""
import argparse
import json
import re
import shutil
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "deployment"))
from signed_return_gate import read_json, sha, exact_layout, verify_return, pe_body, SIGNED_FILES, CERT_FILES
from review_gate import valid_sha

APP_FILES=("CLM-Audio-Engine.exe","ClmControl.dll","LICENSE")
TARGET=r"USB\VID_1B1C&PID_0A88&MI_00"
PHYSICAL=("render_only_confirmed","factory_effects_preserved","microphone_unaffected",
          "playback_a_b_passed","latency_stability_passed","rollback_passed")

def manifest_errors(m, signed_manifest_bytes, review, returned):
    if not isinstance(m,dict) or not isinstance(review,dict) or not isinstance(returned,dict):
        return ["invalid release review"]
    errors=[]
    mode=m.get("stage")
    if m.get("schema_version")!=1 or mode not in ("authorized_signed_lab","physical_release_qualified"):
        errors.append("approved signed lab or physically qualified release required")
    commit=m.get("source_commit")
    if not isinstance(commit,str) or not re.fullmatch("[0-9a-f]{40}",commit) or commit!=review.get("source_commit") or commit!=returned.get("source_commit"):
        errors.append("exact matching source revision required")
    if m.get("signed_return_manifest_sha256")!=sha(signed_manifest_bytes):
        errors.append("signed return review digest mismatch")
    for k in ("reviewer","approval_reference"):
        if not isinstance(m.get(k),str) or not m[k].strip() or len(m[k])>300 or any(c in m[k] for c in "\r\n\0"):
            errors.append(k+" required")
    for k in ("lab_preflight_reviewed","app_build_provenance_reviewed"):
        if m.get(k) is not True:
            errors.append(k+" required")
    if not valid_sha(m.get("lab_preflight_evidence_sha256")) or not valid_sha(m.get("installer_signer_cert_sha256")):
        errors.append("lab evidence and approved installer signer's SHA256 required")
    t=m.get("target")
    if not isinstance(t,dict):
        errors.append("missing device target")
    else:
        if t.get("hardware_id")!=TARGET or t.get("base_inf")!="wdma_usb.inf" or t.get("architecture")!="AMD64" or t.get("base_driver_version")!="10.0.26100.10248":
            errors.append("exact reference driver/device required")
        build=t.get("windows_build")
        if not isinstance(build,str) or not re.fullmatch("[0-9]{5}",build) or int(build)<22621:
            errors.append("exact Windows build required")
    if mode=="physical_release_qualified":
        evidence=m.get("physical_review")
        if not isinstance(evidence,dict) or not valid_sha(evidence.get("evidence_sha256")) or any(evidence.get(k) is not True for k in PHYSICAL):
            errors.append("all physical release and rollback checks must pass")
    for k,paths in (("app_unsigned_sha256",APP_FILES),("app_signed_sha256",APP_FILES),("app_signer_cert_sha256",APP_FILES[:2])):
        h=m.get(k)
        if not isinstance(h,dict) or set(h)!=set(paths) or not all(valid_sha(v) for v in h.values()):
            errors.append(k+" must contain exact independently reviewed SHA256 values")
    return errors

def check_app(m, unsigned, signed):
    exact_layout(unsigned,APP_FILES)
    exact_layout(signed,APP_FILES)
    for name in APP_FILES:
        a,b=(unsigned/name).read_bytes(),(signed/name).read_bytes()
        if sha(a)!=m["app_unsigned_sha256"][name].lower() or sha(b)!=m["app_signed_sha256"][name].lower():
            raise ValueError("app digest mismatch: "+name)
        if name=="LICENSE":
            if a!=b or a!=(ROOT/"LICENSE").read_bytes():
                raise ValueError("license changed; include exact project license")
        else:
            x=pe_body(a,False,expect_dll=name.endswith(".dll"))
            y=pe_body(b,True,expect_dll=name.endswith(".dll"))
            if y!=x+b"\0"*((-len(x))%8):
                raise ValueError("app PE changed beyond allowed signature fields: "+name)

def prepare(args):
    release_bytes=Path(args.release_review).read_bytes()
    release=read_json(args.release_review)
    unsigned=read_json(args.unsigned_manifest)
    returned=read_json(args.returned_manifest)
    errors=manifest_errors(release,Path(args.returned_manifest).read_bytes(),unsigned,returned)
    if not errors:
        errors=verify_return(args.unsigned_manifest,args.unsigned_root,args.returned_manifest,args.returned_root)
    if errors:
        raise ValueError("; ".join(errors))
    au,sa=Path(args.unsigned_app),Path(args.signed_app)
    check_app(release,au,sa)
    # No caller-specified output filenames or paths appear in generated C#.
    # Scratch directory is supplied by the reviewer and must be newly created.
    out=Path(args.stage)
    out.mkdir(parents=False,exist_ok=False)
    payload=out/"payload";payload.mkdir()
    files=[]
    def add(source,rel,digest,pin=""):
        dest=payload/rel;dest.parent.mkdir(parents=True,exist_ok=True)
        shutil.copyfile(source,dest)
        if sha(dest.read_bytes())!=digest.lower():raise ValueError("staged file hash mismatch: "+rel)
        files.append({"path":rel,"sha256":digest.lower(),"signer":pin.lower()})
    for name in APP_FILES:
        rel=name if name=="LICENSE" else "app/"+name
        pin=release["app_signer_cert_sha256"].get(name,"")
        add(sa/name,rel,release["app_signed_sha256"][name],pin)
    for rel in SIGNED_FILES:
        add(Path(args.returned_root)/rel,rel,returned["returned_files_sha256"][rel],returned["signer_cert_sha256"].get(rel,""))
    owner=sha(release_bytes)
    mode="signed_lab" if release["stage"]=="authorized_signed_lab" else "release"
    t=release["target"]
    cfg=(
        "// Generated private reviewed configuration; do not commit.\n"
        "namespace ClmSetup { internal static class ReleaseConfig {\n"
        "internal const bool Approved=true;\n"
        f'internal const string Mode="{mode}",Owner="{owner}",SourceCommit="{release["source_commit"]}",WindowsBuild="{t["windows_build"]}",BaseDriverVersion="{t["base_driver_version"]}",SetupSigner="{release["installer_signer_cert_sha256"].lower()}";\n'
        "internal static readonly PayloadFile[] Files=new PayloadFile[]{\n"+
        ",\n".join('new PayloadFile("%s","%s","%s")'%(f["path"],f["sha256"],f["signer"]) for f in files)+
        "\n}; }}\n"
    )
    (out/"ReleaseConfig.cs").write_text(cfg,encoding="ascii")
    (out/"payload-index.json").write_text(json.dumps({"owner":owner,"mode":mode,"files":files,"setup_signer":release["installer_signer_cert_sha256"].lower()},indent=2),encoding="utf-8")
    print("PASS: exact reviewed payload staged for UNSIGNED setup build. No release signature, no installation.")

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("release-review","unsigned-manifest","unsigned-root","returned-manifest","returned-root","unsigned-app","signed-app","stage"):
        p.add_argument("--"+k,required=True)
    try: prepare(p.parse_args())
    except (OSError,ValueError,KeyError,TypeError) as e:
        print("BLOCKED:",e,file=sys.stderr);return 2
    return 0

if __name__=="__main__":sys.exit(main())
