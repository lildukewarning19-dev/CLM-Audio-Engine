from pathlib import Path
import json
r=Path(__file__).resolve().parents[1]
m=json.loads((r/'deployment/compatibility.json').read_text())
component=(r/'deployment/CLM-ApoComponent.inf.template').read_text()
ext=(r/'deployment/CLM-HS80-Extension.inf.template').read_text()
assert m['release_status']=='not_installable'
assert m['engine']['render_only'] and not m['engine']['default_effect_enabled']
assert all(f['state'] not in ('qualified','compatible','certified') for f in m['families'])
assert not list(r.rglob('*.inf')) and not list(r.rglob('*.cat'))
assert '@APPROVED_COMPONENT_HWID@' in component and '@VERIFIED_PUBLISHER@' in component
assert 'HKCR' not in component and 'ClmApo.dll' in component and '0x0000000F' in component
assert 'USB\\VID_1B1C&PID_0A88&MI_00' in ext and 'USB\\Class_01' not in ext
assert 'AddInterface=%KSRender%,global,CLM_Render' in ext and '{DFF21CE1-F70F-11D0-B917-00A0C9223196}' in ext and '@REVIEWED_CAPX_AND_EXISTING_FX_PRESERVING_ADDREG@' in ext
assert '{DFF21BE1-F70F-11D0-B917-00A0C9223196}' not in ext
assert not any(line.lstrip().startswith('HKR,') for line in ext.splitlines())
print('PASS: release gates, isolated COM declaration, specific HS80 target, no installable INF or live FX assignments.')
