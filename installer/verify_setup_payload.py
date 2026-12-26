# SPDX-License-Identifier: GPL-3.0-only
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"deployment"))
from signed_return_gate import pe_body
try:
    original=pe_body(Path(sys.argv[1]).read_bytes(),False,expect_dll=False)
    signed=pe_body(Path(sys.argv[2]).read_bytes(),True,expect_dll=False)
    if signed!=original+b"\0"*((-len(original))%8):
        raise ValueError("setup executable changed beyond signing fields")
except (OSError,ValueError,IndexError) as e:
    print("BLOCKED:",e,file=sys.stderr)
    sys.exit(2)
print("PASS: setup PE content matches unsigned build. Cryptographic trust must be verified separately.")
