# SPDX-License-Identifier: GPL-3.0-only
"""Read-only comparison of an inbox USB INF and a CLM design template.
Never writes to a driver package, registry, Windows device, or submitted INF.
The user-supplied Microsoft source files are not included in this repository.
"""
import csv
import hashlib
import json
import re
from pathlib import Path
import argparse

ROOT = Path(__file__).resolve().parent
SPEAKER = "{DFF21CE1-F70F-11D0-B917-00A0C9223196}"
RENDER = "{65E8773E-8F56-11D0-A3B9-00A0C9223196}"
WM = "{B13412EE-07AF-4C57-B08B-E327F8DB085B}"
CLM = "{73C6F06B-7447-4EDB-8E0D-9F405F142560}"
CLM_APO = "{4F5B84D4-4420-4DCC-AC67-6F52478A34A1}"
FX = "{D04E05A6-594B-4FB6-A80D-01AF5EED7D1D}"
MODES = "{D3993A3F-99C2-4402-B5EC-A92A0367664B}"
DEFAULT = "{C18E2F7E-933D-4965-B7D1-1EEF228D2AF3}"
SFX = "{C9453E73-8C5C-4463-9984-AF8BAB2F5447}"
MFX = "{13AB3EBD-137E-4903-9D89-60BE8277FD17}"
UI = "{5860E1C5-F95C-4A7A-8EC8-8AEF24F379A1}"
NAME = "{B725F130-47EF-101A-A5F1-02608C9EEBAC},10"
PROFILE = "{8E91C99D-1711-4C7B-B73A-8E8D40429917},2"
MARKER = "{8E91C99D-1711-4C7B-B73A-8E8D40429917},3"
MODEL = r"USB\VID_1B1C&PID_0A88&MI_00"
FACTORY_PROPERTIES = {
    NAME: (0, "MICROSOFT AUDIO HOME THEATER EFFECTS"),
    FX + ",3": (0, UI), FX + ",5": (0, SFX), FX + ",6": (0, MFX),
    MODES + ",5": (0x10000, DEFAULT), MODES + ",6": (0x10000, DEFAULT)
}
def read_inf(path):
    b = Path(path).read_bytes()
    return b.decode("utf-16") if b.startswith((b"\xff\xfe",b"\xfe\xff")) else b.decode("utf-8-sig")
def sections(text):
    result = {}
    section = None
    for raw in text.splitlines():
        line = raw.strip()
        if not line or line.startswith(";"):
            continue
        if line.startswith("[") and "]" in line:
            section = line[1:line.index("]")].casefold()
            if section in result: raise ValueError("duplicate section: "+section)
            result[section] = []
        elif section:
            result[section].append(line)
    return result
def assignments(rows):
    result = {}
    for row in rows:
        if "=" in row:
            k,v = row.split("=",1)
            result[k.strip().casefold()] = v.strip().strip('"')
    return result
def rows_for(lines, strings):
    result = {}
    for line in lines:
        vals = next(csv.reader([line],skipinitialspace=True))
        vals = [re.sub(r"%([^%]+)%",lambda m: strings.get(m[1].casefold(),m[0]),x.strip()) for x in vals]
        if len(vals)<4 or vals[0].upper()!="HKR":
            raise ValueError("unexpected AddReg shape")
        subkey=re.sub(r"\\+",lambda m:"\\",vals[1]).upper()
        key=vals[2].upper()
        flag=int(vals[3] or "0",0)
        data=tuple(x.upper() for x in vals[4:])
        if len(data)==0: data=("",)
        if (subkey,key) in result: raise ValueError("duplicate property")
        result[subkey,key]=(flag,*data)
    return result
def expected_candidate():
    out={(r"FX\0",k):v for k,v in FACTORY_PROPERTIES.items()}
    out[(r"FX\0",FX+",7")]=(0,CLM_APO)
    out[(r"FX\0",MODES+",7")]=(0x10000,DEFAULT)
    for c in (WM,CLM):
        out[(r"FX\0" + "\\" + c,FX+",0")]=(0,SPEAKER)
        out[(r"FX\0" + "\\" + c + r"\USER","")]=(0x10,"")
    out[(r"FX\0" + "\\" + CLM + r"\DEFAULT",MARKER)]=(0,"CLM3")
    out[(r"FX\0" + "\\" + CLM + r"\DEFAULT",PROFILE)]=(0,"CLM3|0|0|45|-3|1700|0|10|0|0|0|0|0|0|0|0|0|0")
    return out
def validate_candidate(text):
    ss=sections(text); st=assignments(ss["strings"])
    rr=rows_for(ss["clm_reviewed_render_fx"],st)
    if rr!=expected_candidate():
        raise ValueError("candidate effect chain does not match exact approved design")
    iface=assignments(ss["clm_hs80.interfaces"])
    if len(ss["clm_hs80.interfaces"])!=1 or iface.get("addinterface","").casefold()!="%ksrender%,global,clm_render":
        raise ValueError("candidate must declare only the render interface")
    if st.get("ksrender","").upper()!=RENDER or st.get("ksspeaker","").upper()!=SPEAKER:
        raise ValueError("candidate category changed")
    if len(ss["clmmodels.ntamd64.10.0...22621"])!=1 or not ss["clmmodels.ntamd64.10.0...22621"][0].upper().endswith(","+MODEL):
        raise ValueError("candidate model broadened")
    all_reg=[line for name,ls in ss.items() for line in ls if line.upper().startswith("HKR,") and name!="clm_reviewed_render_fx"]
    if all_reg: raise ValueError("unexpected registry writes")
    if any(re.match(r"(?i)\s*(HKLM|HKCU|HKCR|HKU|HKCC),",ln) for ls in ss.values() for ln in ls):
        raise ValueError("nonlocal registry write")
    if any(k in ("delreg","delservice","copyfiles","include","needs","addservice") for ls in ss.values() for k in assignments(ls)):
        raise ValueError("unexpected driver modification directive")
    return True
def check_factory(usb_path,apo_path,candidate_path):
    usb=sections(read_inf(usb_path)); a=sections(read_inf(apo_path))
    s=assignments(usb["strings"])
    ver=assignments(usb["version"])
    if ver.get("driverver","").split(",")[-1].strip()!="10.0.26100.10248":
        raise ValueError("USB INF version differs from the observed device")
    interfaces=usb["usbaudio.interfaces"]
    if not any("addinterface=%kscategory_render%" in r.casefold() and "global" in r.casefold() and "usbaudio.interface.curve" in r.casefold() for r in interfaces):
        raise ValueError("reference render interface missing")
    if not any("usbaudio.sysfx.render" in r.casefold() for r in usb["usbaudio.interface.curve"]):
        raise ValueError("reference system effect section missing")
    f=rows_for(usb["usbaudio.sysfx.render"],s)
    actual={key:val for (sub,key),val in f.items() if sub==r"MSFX\0"}
    if actual!=FACTORY_PROPERTIES: raise ValueError("speaker root effect inventory not exact")
    if f.get((r"MSFX\0" + "\\" + WM,FX+",0"))!=(0,SPEAKER):
        raise ValueError("factory speaker association missing")
    # Check the two Windows COM registrations and context identity without copying Microsoft INF.
    wm_lines="\n".join(a["mssysfx.registercapxapos"]).upper()
    if not all(cid in wm_lines for cid in (SFX,MFX)) or assignments(a["strings"]).get("wmalfxgfxapo_context","").upper()!=WM:
        raise ValueError("Microsoft APO registration mismatch")
    validate_candidate(read_inf(candidate_path))
    return {"source_vendor":"Microsoft","usb_driver_version":"10.0.26100.10248","factory_speaker_root_properties_matched":len(actual),"factory_wm_context_matched":True,"candidate_preserves_factory_root_properties":True,"candidate_adds_efx_only":True,"candidate_default_disabled":True,"source_sha256":{"usb":hashlib.sha256(Path(usb_path).read_bytes()).hexdigest(),"apo":hashlib.sha256(Path(apo_path).read_bytes()).hexdigest()},"live_effect_graph_verified":False,"wdk_verified":False,"signed":False}
if __name__=="__main__":
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--usb",required=True);p.add_argument("--apo",required=True);p.add_argument("--candidate",default=str(ROOT/"CLM-HS80-Extension.inf.template"))
    args=p.parse_args()
    print(json.dumps(check_factory(args.usb,args.apo,args.candidate),indent=2))
