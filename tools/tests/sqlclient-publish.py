"""Verify a win-x64 publish and reproduce rejection of NuGet's non-runtime SqlClient DLL."""
import argparse,hashlib,json,os,pathlib,shutil,struct,subprocess,tempfile
p=argparse.ArgumentParser();p.add_argument('--dotnet',required=True);p.add_argument('--publish',required=True);p.add_argument('--stub',required=True);a=p.parse_args();root=pathlib.Path(a.publish).resolve()
deps=json.loads((root/'Vezarati.Api.deps.json').read_text());rid=deps['runtimeTarget']['name'];assert rid.endswith('/win-x64'),rid
target=deps['targets'][rid];sql=next(value for key,value in target.items() if key.startswith('Microsoft.Data.SqlClient/'))
assert any(path.startswith('runtimes/win/') for path in sql['runtime']),sql
native=(root/'Microsoft.Data.SqlClient.SNI.dll').read_bytes();pe=struct.unpack_from('<I',native,0x3c)[0];assert struct.unpack_from('<H',native,pe+4)[0]==0x8664,'Expected x64 SQL native dependency'
def check(folder):
 return subprocess.run([a.dotnet,'exec','--depsfile',str(folder/'Vezarati.Api.deps.json'),'--runtimeconfig',str(folder/'Vezarati.Api.runtimeconfig.json'),str(folder/'Vezarati.SqlClientCheck.dll')],capture_output=True,text=True)
good=check(root);assert good.returncode==0,good.stdout+good.stderr
assert hashlib.sha256((root/'Microsoft.Data.SqlClient.dll').read_bytes()).hexdigest().upper() in good.stdout
with tempfile.TemporaryDirectory(prefix='driver-negative-') as name:
 bad=pathlib.Path(name)/'publish';shutil.copytree(root,bad);shutil.copy2(a.stub,bad/'Microsoft.Data.SqlClient.dll');result=check(bad)
 assert result.returncode==1 and 'non-executable SqlClient assembly' in result.stderr,result.stdout+result.stderr
print('PASS: win-x64 runtime metadata, x64 native SNI, actual application dependency binding, constructor smoke test and non-runtime DLL rejection. No database connection opened.')
