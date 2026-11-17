"""Read fresh schema and an existing IDA Nexus database; never print the bearer token."""
import argparse
import json
import os
from pathlib import Path
import urllib.request

parser = argparse.ArgumentParser()
parser.add_argument('--schema', type=Path, required=True, help='Freshly downloaded cs2.json')
parser.add_argument('--output', type=Path, default=Path('.local'))
parser.add_argument('--instances', type=Path, default=Path(os.environ.get('APPDATA', '')) / 'Hex-Rays/IDA Pro/nexus/instances')
args = parser.parse_args()
schema = json.loads(args.schema.read_text(encoding='utf-8'))
nodes = [c for c in schema['classes'] if c['module'] == 'animdoclib' and c['name'].lower().startswith('cnmgraphdoc') and c['name'].endswith('Node')]
instances = [json.loads(p.read_text(encoding='utf-8')) for p in args.instances.glob('*.json')]
matches = [d for d in instances if 'animationsystem.dll' in d.get('idb_path', '').lower()]
if len(matches) != 1:
    raise RuntimeError(f'Expected exactly one animationsystem.dll instance; found {len(matches)}')
instance = matches[0]
code = '''import idaapi, idautils, ida_nalt, json
names=[]
for ea,name in idautils.Names():
 if 'Nm' in name and 'Node' in name and ('??_7' in name or 'vftable' in name or '::CDefinition' in name):
  names.append({'address':hex(ea),'name':name})
  if len(names)>=1500: break
print(json.dumps({'module':ida_nalt.get_input_file_path(),'imagebase':hex(idaapi.get_imagebase()),'md5':ida_nalt.retrieve_input_file_md5().hex(),'symbols':names}))
'''
request = urllib.request.Request(f"http://127.0.0.1:{int(instance['port'])}/execute_python", data=json.dumps({'code': code}).encode(), headers={'Authorization': 'Bearer ' + instance['token'], 'Content-Type': 'application/json'})
with urllib.request.urlopen(request, timeout=90) as response:
    result = json.load(response)
if not result.get('ok'):
    raise RuntimeError(str(result.get('error', result)))
binary = json.loads(result['result']['stdout'])
args.output.mkdir(parents=True, exist_ok=True)
(args.output / 'schema-nodes.json').write_text(json.dumps({'revision': schema.get('revision'), 'date': schema.get('version_date'), 'nodes': nodes}, ensure_ascii=False), encoding='utf-8')
(args.output / 'ida-nodes.json').write_text(json.dumps(binary), encoding='utf-8')
print(f"Schema revision {schema.get('revision')}: {len(nodes)} classes; DLL MD5 {binary['md5']}: {len(binary['symbols'])} symbols")
