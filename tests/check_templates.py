# SPDX-License-Identifier: GPL-3.0-only
from pathlib import Path
import json
import sys
r=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(r/'deployment'))
from factory_chain_check import validate_candidate, sections, assignments
m=json.loads((r/'deployment/compatibility.json').read_text())
component=(r/'deployment/CLM-ApoComponent.inf.template').read_text()
ext=(r/'deployment/CLM-HS80-Extension.inf.template').read_text()
assert m['release_status']=='not_installable'
assert m['engine']['render_only'] and not m['engine']['default_effect_enabled']
assert all(f['state'] not in ('qualified','compatible','certified') for f in m['families'])
assert not list(r.rglob('*.inf')) and not list(r.rglob('*.cat'))
assert '@APPROVED_COMPONENT_HWID@' in component and '@VERIFIED_PUBLISHER@' in component
assert '@APPROVED_DATE@' in ext and '@APPROVED_COMPONENT_ID_WITHOUT_SWC_PREFIX@' in ext and '@VERIFIED_PUBLISHER@' in ext
c = sections(component)
assert assignments(c['signatureattributes']) == {'clmapo.dll': 'SignatureAttributes.PETrust'}
assert assignments(c['signatureattributes.petrust']) == {'petrust': 'true'}
assert 'HKCR' not in component and 'ClmApo.dll' in component and '0x0000000F' in component
assert 'USB\\VID_1B1C&PID_0A88&MI_00' in ext and 'USB\\Class_01' not in ext
assert '{DFF21BE1-F70F-11D0-B917-00A0C9223196}' not in ext
assert validate_candidate(ext)
for modified in [
    ext.replace('KSSpeaker="{DFF21CE1-F70F-11D0-B917-00A0C9223196}"','KSSpeaker="{DFF21BE1-F70F-11D0-B917-00A0C9223196}"'),
    ext.replace('CLM3|0|0|45','CLM3|1|0|45'),
    ext.replace('%StreamClsidKey%,,%FactorySfx%','%StreamClsidKey%,,%ClmClsid%'),
    ext.replace('AddInterface=%KSRender%,global,CLM_Render','AddInterface=%KSRender%,global,CLM_Render\nAddInterface={65E8773D-8F56-11D0-A3B9-00A0C9223196},global,CLM_Render'),
    ext.replace('USB\\VID_1B1C&PID_0A88&MI_00','USB\\Class_01'),
    ext.replace('%FactoryContext%\\User",,0x00000010','%FactoryContext%\\User",,,"overwritten"'),
    ext.replace('[CLM_HS80]\n','[CLM_HS80]\nHKLM,Software,Unsafe,,1\n'),
]:
    assert modified!=ext
    try: validate_candidate(modified)
    except (ValueError,KeyError): pass
    else: raise AssertionError("unsafe template mutation accepted")
print('PASS: HS80-specific speaker candidate preserves six factory properties, adds only EFX/CLM context, defaults off; rejects capture, broad match, and user-setting changes; no installable INF or CAT.')
