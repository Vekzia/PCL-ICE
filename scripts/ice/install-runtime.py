#!/usr/bin/env python3
"""Install only the official .NET 10 shared runtime; preserve existing host/SDK files."""
import hashlib
import json
from pathlib import Path
import shutil
import tarfile
import tempfile
import urllib.request

ROOT = Path(__file__).resolve().parents[2]
METADATA_URL = 'https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json'
cache = ROOT / '.tools/ice-runtime-download'
cache.mkdir(parents=True, exist_ok=True)
with urllib.request.urlopen(METADATA_URL, timeout=60) as response:
    metadata_bytes = response.read()
(cache / 'releases-10.0.json').write_bytes(metadata_bytes)
metadata = json.loads(metadata_bytes)
version = metadata['latest-runtime']
release = next(r for r in metadata['releases'] if r['runtime']['version'] == version)
asset = next(f for f in release['runtime']['files'] if f['name'] == 'dotnet-runtime-linux-x64.tar.gz')
archive = cache / Path(asset['url']).name
if not archive.exists():
    with urllib.request.urlopen(asset['url'], timeout=120) as response, archive.open('wb') as output:
        shutil.copyfileobj(response, output)
actual = hashlib.sha512(archive.read_bytes()).hexdigest()
if actual.lower() != asset['hash'].lower():
    raise ValueError('Official runtime SHA512 mismatch')
prefix = 'shared/Microsoft.NETCore.App/' + version + '/'
destination = ROOT / '.tools/dotnet/shared/Microsoft.NETCore.App' / version
if not destination.exists():
    with tempfile.TemporaryDirectory(prefix='.runtime-', dir=cache) as temporary:
        stage = Path(temporary)
        with tarfile.open(archive, 'r:gz') as source:
            members = []
            for member in source.getmembers():
                name = member.name.removeprefix('./')
                if name.startswith(prefix):
                    if '..' in Path(name).parts or not (member.isfile() or member.isdir()):
                        raise ValueError('Unexpected runtime archive member')
                    members.append(member)
            if not members:
                raise ValueError('Runtime archive prefix missing')
            source.extractall(stage, members=members, filter='data')
        destination.parent.mkdir(parents=True, exist_ok=True)
        (stage / prefix).rename(destination)
report = {'metadataUrl': METADATA_URL, 'version': version, 'url': asset['url'], 'sha512': actual, 'destination': str(destination), 'installedOnly': prefix}
(cache / 'installation.json').write_text(json.dumps(report, indent=2) + '\n')
print(json.dumps(report, indent=2))
