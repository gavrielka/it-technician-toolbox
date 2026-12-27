"""Run from the source root with Python 3.10+, .NET 10 and NSIS 3.11+."""
from pathlib import Path
import hashlib, os, re, subprocess, tempfile, zipfile
from shutil import copy2
from collections import defaultdict

def run(*args):
    subprocess.run(args, check=True)

out = Path('dist').resolve()
out.mkdir(exist_ok=True)
cert = os.getenv('TOOLBOX_CERT_SHA1','')
if cert and not re.fullmatch('[0-9a-fA-F]{40}', cert):
    raise ValueError('Expected a certificate thumbprint')
def sign(path):
    if cert:
        run('signtool','sign','/sha1',cert,'/fd','SHA256','/tr','http://timestamp.digicert.com','/td','SHA256',path)
        run('signtool','verify','/pa',path)

with tempfile.TemporaryDirectory() as temp:
    root = Path(temp)
    run('dotnet','publish','Toolbox.csproj','-c','Release','-r','win-x64','--self-contained','true','-o',root)
    for name in ['USER-GUIDE.md','SECURITY.md','THIRD-PARTY.md']:
        copy2(name,root)
    sign(root/'Toolbox.exe')
    groups = defaultdict(list)
    files = sorted(p for p in root.rglob('*') if p.is_file() and p.suffix != '.pdb')
    portable = out/'Toolbox-1.1.0-win-x64.zip'
    with zipfile.ZipFile(portable,'w',zipfile.ZIP_DEFLATED) as z:
        for p in files:
            rel = p.relative_to(root)
            z.write(p,rel)
            groups[rel.parent].append(p)
    install, remove = [], []
    for folder, paths in groups.items():
        dest = '$INSTDIR' + ''.join('\\'+s for s in folder.parts)
        install.append(f'SetOutPath "{dest}"')
        for p in paths:
            install.append(f'File "{p}"')
            if p != root/'Toolbox.exe':
                remove.append(f'Delete "{dest}\\{p.name}"')
        if folder.parts:
            remove.append(f'RMDir "{dest}"')
    for name,lines in [('payload',install),('remove',remove)]:
        (out/(name+'.nsh')).write_text('\n'.join(lines)+'\n',encoding='utf-8-sig')
    flag = '/' if os.name == 'nt' else '-'
    run('makensis',flag+'V2',flag+'DOUT='+str(out),*([flag+'DSIGN_ID='+cert] if cert else []),'packaging/setup.nsi')
    setup = out/'Toolbox-1.1.0-Setup.exe'
    sign(setup)
    source = out/'Toolbox-1.1.0-source.zip'
    with zipfile.ZipFile(source,'w',zipfile.ZIP_DEFLATED) as z:
        for pattern in ['*.cs','*.xaml','*.csproj','*.slnx','*.props','*.md','.gitignore','tests/*.cs','tests/*.csproj','tests/*.ps1','packaging/*.nsi','packaging/*.py','assets/*.ico','assets/*.svg']:
            for p in sorted(Path('.').glob(pattern)):
                z.write(p)
    (out/'SHA256SUMS.txt').write_text(''.join(hashlib.sha256(p.read_bytes()).hexdigest()+'  '+p.name+'\n'
        for p in [setup,portable,source]),encoding='ascii')
