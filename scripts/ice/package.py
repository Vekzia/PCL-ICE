#!/usr/bin/env python3
"""PCL Ice deterministic publishing tools. No application assembly is loaded."""
from __future__ import annotations
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
RIDS = ('win-x64', 'win-arm64', 'linux-x64', 'linux-arm64', 'osx-x64', 'osx-arm64')


def fail(message):
    raise ValueError(message)


def run(args, **kw):
    print('+ ' + ' '.join(map(str, args)), file=sys.stderr, flush=True)
    return subprocess.run(list(map(str, args)), check=True, **kw)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write_json(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')


def read_json(path):
    def unique(pairs):
        result = {}
        for key, value in pairs:
            if key in result:
                fail('Duplicate JSON property: ' + key)
            result[key] = value
        return result
    return json.loads(path.read_text(encoding='utf-8'), object_pairs_hook=unique)


def dotnet():
    return os.environ.get('DOTNET', str(ROOT / '.tools/dotnet/dotnet'))


def setup_env():
    os.environ.setdefault('DOTNET_ROOT', str(ROOT / '.tools/dotnet'))
    os.environ.setdefault('NUGET_PACKAGES', str(ROOT / '.tools/nuget'))
    os.environ.setdefault('DOTNET_CLI_TELEMETRY_OPTOUT', '1')
    os.environ.setdefault('DOTNET_SKIP_FIRST_TIME_EXPERIENCE', '1')


def source_id():
    """HEAD + content of tracked/source untracked files, not timestamps/build outputs."""
    head = subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=ROOT).decode().strip()
    names = subprocess.check_output(['git', 'ls-files', '-z', '--cached', '--others', '--exclude-standard'], cwd=ROOT).split(b'\0')
    h = hashlib.sha256()
    for raw in sorted(set(filter(None, names))):
        rel = raw.decode()
        if any(x in Path(rel).parts for x in ('bin', 'obj', '.tools', 'dist', '.artifacts', '.ice-build', '__pycache__')):
            continue
        path = ROOT / rel
        h.update(raw + b'\0')
        if path.is_symlink():
            h.update(os.readlink(path).encode())
        elif path.is_file():
            h.update(path.read_bytes())
        else:
            h.update(b'<deleted>')
        h.update(b'\0')
    return head[:12] + '-' + h.hexdigest()[:16]


def declared_types(paths):
    """Conservative source declaration inventory; binary verification still uses real metadata."""
    result = set()
    for path in sorted(set(paths)):
        if not path.is_file():
            continue
        text = path.read_text(encoding='utf-8-sig')
        # Ignore comments/string literals so examples and arbitrary text are never declarations.
        text = re.sub(r'//[^\n]*|/\*[\s\S]*?\*/|"""[\s\S]*?"""|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'', ' ', text)
        namespace = re.search(r'\bnamespace\s+([\w.]+)\s*[;{]', text)
        if not namespace:
            continue
        for declaration in re.finditer(r'\b(?:class|struct|interface|enum|record(?:\s+(?:class|struct))?)\s+([A-Za-z_]\w*)(?:\s*<([^>{};()]*)>)?', text):
            name = declaration[1]
            if declaration[2]:
                name += '`' + str(declaration[2].count(',') + 1)
            result.add(namespace[1] + '.' + name)
    return sorted(result)


def catalog():
    """Only explicitly located project files; no binary reflection/directory plugin discovery."""
    projects = sorted((ROOT / 'PCL.Launcher.Features').glob('*/*.csproj'))
    rows = []
    for project in projects:
        xml = ET.parse(project).getroot()
        def prop(name, default=''):
            return next((n.text.strip() for n in xml.iter(name) if n.text and n.text.strip()), default)
        assembly = prop('AssemblyName', project.stem)
        sources = [p for p in project.parent.rglob('*.cs') if not any(part in ('bin', 'obj') for part in p.relative_to(project.parent).parts)]
        linked_sources = []
        for node in xml.iter('Compile'):
            pattern = node.attrib.get('Include', '').replace('\\', '/')
            if pattern:
                linked_sources.extend(project.parent.glob(pattern))
        entries = []
        for path in sources:
            text = path.read_text(encoding='utf-8-sig')
            entry = re.search(r'(?:public\s+)?(?:sealed\s+)?class\s+(\w+)\s*:\s*ILauncherFeatureModule\b', text)
            if not entry:
                continue
            namespace = re.search(r'namespace\s+([\w.]+)', text)
            identifier = re.search(r'\bstring\s+Id\s*=>\s*"([\w.-]+)"', text)
            if namespace and identifier:
                entries.append((identifier[1], namespace[1] + '.' + entry[1]))
        identifier = prop('IceFeatureId')
        entry_type = prop('IceFeatureEntryType')
        if not identifier or not entry_type:
            if len(entries) != 1:
                fail(f'{project.relative_to(ROOT)}: require IceFeatureId/IceFeatureEntryType or exactly one literal ILauncherFeatureModule entry; found {len(entries)}')
            identifier, entry_type = entries[0]
        resources = []
        types = []
        for path in project.parent.rglob('*.axaml'):
            if any(part in ('bin', 'obj') for part in path.relative_to(project.parent).parts):
                continue
            resources.append(path.relative_to(project.parent).as_posix())
            match = re.search(r'x:Class="([\w.]+)"', path.read_text(encoding='utf-8-sig'))
            if match:
                types.append(match[1])
        for n in xml.iter():
            include = n.attrib.get('Include', '').replace('\\', '/')
            if n.tag in ('AvaloniaXaml', 'AvaloniaResource') and include.endswith('.axaml'):
                path = (project.parent / include).resolve()
                resources.append(n.attrib.get('Link', include).replace('\\', '/'))
                if path.is_file():
                    match = re.search(r'x:Class="([\w.]+)"', path.read_text(encoding='utf-8-sig'))
                    if match:
                        types.append(match[1])
        exclusive_resources = []
        for node in xml.iter('AvaloniaResource'):
            exclusive = node.attrib.get('IceFeatureExclusive', node.findtext('IceFeatureExclusive', '')).strip().lower()
            if exclusive != 'true':
                continue
            include = node.attrib.get('Include', '').replace('\\', '/')
            link = node.attrib.get('Link', node.findtext('Link', '')).replace('\\', '/')
            if not include or any(token in include + link for token in ('*', '?', '$', '%', ';')):
                fail(str(project.relative_to(ROOT)) + ': exclusive resources require explicit Include and Link')
            source = (project.parent / include).resolve()
            if not source.is_file() or not source.is_relative_to(ROOT.resolve()):
                fail(str(project.relative_to(ROOT)) + ': missing/outside-source exclusive resource: ' + include)
            safe_path(ROOT, link)
            exclusive_resources.append(dict(path=link, source=source.relative_to(ROOT).as_posix(), sha256=digest(source), size=source.stat().st_size))
        refs = [(project.parent / n.attrib['Include'].replace('\\', '/')).resolve() for n in xml.iter('ProjectReference') if n.attrib.get('ReferenceOutputAssembly', '').lower() != 'false']
        rows.append(dict(id=identifier, project=str(project.relative_to(ROOT)), assembly=assembly + '.dll', entryType=entry_type,
                        version=prop('IceFeatureVersion', prop('Version', '1.0.0')), requires=[],
                        explicitRequires=sorted({value.strip() for value in re.split(r'[;,]', prop('IceFeatureRequires')) if value.strip()}),
                        projectReferences=[str(p.relative_to(ROOT)) for p in refs], axaml=sorted(set(resources)), pageTypes=sorted(set(types)),
                        declaredTypes=sorted(set(declared_types(sources + linked_sources)) | {entry_type}),
                        exclusiveResources=sorted(exclusive_resources, key=lambda resource: resource['path'])))
    resource_owners = {}
    for row in rows:
        for resource in row['exclusiveResources']:
            for identity in ('path:' + resource['path'].casefold(), 'source:' + resource['source'].casefold(), 'sha256:' + resource['sha256']):
                if identity in resource_owners:
                    fail('Duplicate exclusive resource ownership: ' + resource['path'] + ' (' + resource_owners[identity] + ', ' + row['id'] + ')')
                resource_owners[identity] = row['id']
    by_project = {r['project']: r['id'] for r in rows}
    known_ids = {r['id'] for r in rows}
    for row in rows:
        row['requires'] = sorted(set(row['explicitRequires']) | {by_project[p] for p in row['projectReferences'] if p in by_project})
        unknown = set(row['requires']) - known_ids
        if unknown:
            fail(row['project'] + ': unknown IceFeatureRequires: ' + ', '.join(sorted(unknown)))
        if row['id'] in row['requires']:
            fail(row['project'] + ': self dependency')
    if len({r['id'] for r in rows}) != len(rows):
        fail('Duplicate module ID')
    if not rows:
        fail('No explicit feature projects found')
    return sorted(rows, key=lambda r: r['id'])


def select(rows, expression):
    by_id = {r['id']: r for r in rows}
    requested = set(by_id) if expression == 'all' else set() if expression in ('minimal', 'none', '') else set(expression.split(','))
    unknown = requested - by_id.keys()
    if unknown:
        fail('Unknown module IDs: ' + ', '.join(sorted(unknown)))
    selected, visiting = set(), set()
    def visit(identifier):
        if identifier in visiting:
            fail('Dependency cycle: ' + identifier)
        if identifier in selected:
            return
        visiting.add(identifier)
        for dependency in by_id[identifier]['requires']:
            visit(dependency)
        visiting.remove(identifier)
        selected.add(identifier)
    for identifier in sorted(requested):
        visit(identifier)
    return [r for r in rows if r['id'] in selected]


def files(root):
    result = []
    for p in sorted(root.rglob('*')):
        if p.is_symlink():
            fail('Artifact symlink: ' + str(p))
        if p.is_file():
            result.append(p)
    return result


def file_entry(root, path):
    return {'path': path.relative_to(root).as_posix(), 'sha256': digest(path)}


def generate(root, rows, build_id, rid, flavor):
    modules, owned = [], set()
    for row in rows:
        directory = root / 'modules' / row['id']
        payload = files(directory) if directory.is_dir() else []
        assembly = directory / row['assembly']
        if not assembly.is_file():
            fail('Missing module assembly: ' + str(assembly))
        entries = [file_entry(root, p) for p in payload]
        for entry in entries:
            if entry['path'] in owned:
                fail('Duplicate module file: ' + entry['path'])
            owned.add(entry['path'])
        modules.append({k: row[k] for k in ('id', 'version', 'requires', 'entryType')} | {'assembly': assembly.relative_to(root).as_posix(), 'files': entries})
    base = []
    for path in files(root):
        rel = path.relative_to(root)
        if rel.parts[0].lower() in ('icedata', 'modules') or any(x.lower() == 'templates' for x in rel.parts) or rel.as_posix() in ('features.json', 'ice-build.json'):
            continue
        if path.name == 'PCL.Launcher.Authoring.dll':
            fail('Authoring library leaked into baseFiles')
        base.append(file_entry(root, path))
    manifest = dict(schemaVersion=1, buildId=build_id, apiVersion=1, rid=rid, runtimeFlavor=flavor, baseFiles=base, preset=None, modules=modules)
    write_json(root / 'features.json', manifest)
    return manifest


def helper(output):
    target = output / 'MetadataInspect.dll'
    if not target.is_file():
        output.mkdir(parents=True, exist_ok=True)
        run([dotnet(), 'build', ROOT / 'scripts/ice/MetadataInspect/MetadataInspect.csproj', '-c', 'Release', '-o', output,
             '-p:BaseIntermediateOutputPath=' + str(output / 'obj') + '/', '-p:Deterministic=true', '-p:ContinuousIntegrationBuild=true'], stdout=sys.stderr)
    return target


def inspect(paths, helper_path):
    if not paths:
        return []
    output = subprocess.check_output([dotnet(), str(helper_path), *map(str, paths)])
    return json.loads(output)


def safe_path(root, value):
    rel = Path(value)
    if not value or rel.is_absolute() or ':' in value or '\\' in value or any(p in ('', '.', '..') or p.endswith((' ', '.')) for p in value.split('/')):
        fail('Invalid artifact path: ' + value)
    path = root / rel
    if not path.resolve().is_relative_to(root.resolve()) or path.is_symlink():
        fail('Escaping artifact path: ' + value)
    return path


def verify_native_host(root, rid):
    path = root / ('PCL.Launcher.exe' if rid.startswith('win-') else 'PCL.Launcher')
    data = path.read_bytes()
    if rid.startswith('win-'):
        offset = int.from_bytes(data[60:64], 'little')
        if data[:2] != b'MZ' or data[offset:offset + 4] != b'PE\0\0':
            fail('Invalid Windows apphost')
        machine = int.from_bytes(data[offset + 4:offset + 6], 'little')
        expected = 0xAA64 if rid.endswith('arm64') else 0x8664
    elif rid.startswith('linux-'):
        if data[:4] != b'\x7fELF' or data[4:6] != b'\x02\x01':
            fail('Invalid ELF64 apphost')
        machine = int.from_bytes(data[18:20], 'little')
        expected = 183 if rid.endswith('arm64') else 62
    else:
        if data[:4] != b'\xcf\xfa\xed\xfe':
            fail('Invalid Mach-O64 apphost')
        machine = int.from_bytes(data[4:8], 'little')
        expected = 0x100000C if rid.endswith('arm64') else 0x1000007
    if machine != expected:
        fail('Native apphost machine disagrees with RID')


def verify_exclusive_resources(root, rows, ids, metadata=None):
    """Check original bytes everywhere and exact Avalonia entries in the declared owner."""
    resources = []
    for row in rows:
        for resource in row.get('exclusiveResources', []):
            source = safe_path(ROOT, resource['source'])
            payload = source.read_bytes()
            if not payload or len(payload) != resource['size'] or hashlib.sha256(payload).hexdigest() != resource['sha256']:
                fail('Exclusive resource source changed: ' + resource['source'])
            owner_path = 'modules/' + row['id'] + '/' + row['assembly'] if row['id'] in ids else None
            resources.append((row, resource, payload, owner_path))
    if not resources:
        return 0
    found = set()
    for path in files(root):
        data = path.read_bytes()
        rel = path.relative_to(root).as_posix()
        for row, resource, payload, owner_path in resources:
            if payload not in data:
                continue
            if rel != owner_path:
                fail('Exclusive resource content outside owner: ' + resource['path'] + ' in ' + rel)
            found.add((row['id'], resource['path']))
    for row, resource, payload, owner_path in resources:
        if owner_path and (row['id'], resource['path']) not in found:
            fail('Exclusive resource content missing from owner: ' + row['id'] + ': ' + resource['path'])
    if metadata is not None:
        managed = [item for item in metadata if item['managed']]
        for item in managed:
            if 'avaloniaResources' not in item:
                fail('MetadataInspect lacks Avalonia packed resource inventory; rebuild the helper')
        for row, resource, payload, owner_path in resources:
            owner_found = False
            for item in managed:
                rel = Path(item['path']).relative_to(root).as_posix()
                for packed in item['avaloniaResources']:
                    if packed['path'] != resource['path'] and packed['sha256'] != resource['sha256']:
                        continue
                    if rel != owner_path or packed['path'] != resource['path'] or packed['size'] != resource['size'] or packed['sha256'] != resource['sha256'] or owner_found:
                        fail('Invalid exclusive Avalonia packed resource ownership/content: ' + resource['path'] + ' in ' + rel)
                    owner_found = True
            if owner_path and not owner_found:
                fail('Exclusive Avalonia packed resource missing from owner: ' + row['id'] + ': ' + resource['path'])
    return len(found)


def verify(root, rows, expected_rid=None, expected_flavor=None, expected_features=None, helper_path=None):
    manifest = read_json(root / 'features.json')
    if set(manifest) != {'schemaVersion', 'buildId', 'apiVersion', 'rid', 'runtimeFlavor', 'baseFiles', 'preset', 'modules'}:
        fail('Unexpected/missing manifest properties')
    if manifest['schemaVersion'] != 1 or manifest['apiVersion'] != 1 or not manifest['buildId']:
        fail('Invalid manifest version/buildId')
    rid, flavor = manifest['rid'], manifest['runtimeFlavor']
    if rid not in RIDS or flavor not in ('self-contained', 'framework-dependent'):
        fail('Invalid RID/runtimeFlavor')
    if expected_rid and rid != expected_rid or expected_flavor and flavor != expected_flavor:
        fail('Expected RID/runtimeFlavor mismatch')
    by_id = {r['id']: r for r in rows}
    ids = {m['id'] for m in manifest['modules']}
    if expected_features is not None and ids != {r['id'] for r in select(rows, expected_features)}:
        fail('Selected feature closure mismatch')
    if len(ids) != len(manifest['modules']) or ids - by_id.keys():
        fail('Duplicate/unknown manifest module')
    inventory = set()
    inventory_casefold = set()
    def check_entry(entry):
        if set(entry) != {'path', 'sha256'} or not re.fullmatch(r'[0-9a-f]{64}', entry['sha256']):
            fail('Invalid file entry properties/hash')
        path = safe_path(root, entry['path'])
        if entry['path'].casefold() in inventory_casefold or not path.is_file() or digest(path) != entry['sha256']:
            fail('Missing, duplicate or hash mismatch: ' + entry['path'])
        inventory.add(entry['path'])
        inventory_casefold.add(entry['path'].casefold())
    for entry in manifest['baseFiles']:
        if any(x.lower() in ('icedata', 'templates') for x in Path(entry['path']).parts) or entry['path'].split('/')[0].lower() == 'modules' or Path(entry['path']).name == 'PCL.Launcher.Authoring.dll':
            fail('Invalid base file ownership: ' + entry['path'])
        check_entry(entry)
    if manifest.get('preset'):
        check_entry(manifest['preset'])
    for module in manifest['modules']:
        if set(module) != {'id', 'version', 'requires', 'assembly', 'entryType', 'files'}:
            fail('Unexpected/missing module properties')
        row = by_id[module['id']]
        if module['version'] != row['version'] or module['requires'] != row['requires'] or not set(module['requires']) <= ids or module['entryType'] != row['entryType'] or module['assembly'] != 'modules/' + module['id'] + '/' + row['assembly']:
            fail('Invalid module metadata/closure: ' + module['id'])
        if module['assembly'] not in {f['path'] for f in module['files']}:
            fail('Module assembly missing from files')
        for entry in module['files']:
            if not entry['path'].startswith('modules/' + module['id'] + '/'):
                fail('Module file outside owned directory')
            check_entry(entry)
    actual = {p.relative_to(root).as_posix() for p in files(root)} - {'features.json', 'ice-build.json'}
    if actual != inventory:
        fail('Unlisted/missing files: ' + str(sorted(actual ^ inventory)))
    verify_native_host(root, rid)
    runtime = json.loads((root / 'PCL.Launcher.runtimeconfig.json').read_text())['runtimeOptions']
    if ('includedFrameworks' in runtime) != (flavor == 'self-contained'):
        fail('runtimeconfig runtimeFlavor mismatch')
    if flavor == 'framework-dependent' and not ('framework' in runtime or 'frameworks' in runtime):
        fail('Lite runtimeconfig has no framework dependency')
    deps = json.loads((root / 'PCL.Launcher.deps.json').read_text())
    if not deps['runtimeTarget']['name'].endswith('/' + rid):
        fail('deps runtimeTarget RID mismatch')
    coreclr = root / ('coreclr.dll' if rid.startswith('win-') else 'libcoreclr.dylib' if rid.startswith('osx-') else 'libcoreclr.so')
    if coreclr.is_file() != (flavor == 'self-contained'):
        fail('coreclr payload runtimeFlavor mismatch')
    for required in ('LICENSE', 'LICENCE.PCL.Launcher.Core', 'Assets/Images/icon.png', 'ice-brand.json'):
        if required not in inventory:
            fail('Required branding/license missing: ' + required)
    absent = [r for r in rows if r['id'] not in ids]
    absent_axaml = {Path(a).name for r in absent for a in r['axaml']}
    for path in files(root):
        if path.suffix.lower() == '.axaml' and path.name in absent_axaml:
            fail('Unselected loose AXAML file present: ' + str(path))
        if path.name in {r['assembly'] for r in absent} or ('authoring' not in ids and path.name == 'PCL.Launcher.Authoring.dll'):
            fail('Unselected module binary present: ' + str(path))
    metadata = None
    if helper_path:
        paths = [p for p in files(root) if p.suffix.lower() == '.dll']
        metadata = inspect(paths, helper_path)
        managed = [m for m in metadata if m['managed']]
        if not any(m['name'] == 'PCL.Launcher' for m in managed):
            fail('Host assembly metadata missing')
        owners = {}
        module_map = {m['id']: m for m in manifest['modules']}
        for item in managed:
            rel = Path(item['path']).relative_to(root)
            if rel.parts[0] == 'modules':
                if item['name'] in owners or item['name'] == 'PCL.Launcher':
                    fail('Duplicate or host managed module image: ' + item['name'])
                owners[item['name']] = rel.parts[1]
        for item in managed:
            owner = owners.get(item['name'])
            if not owner:
                continue
            for reference in item['references']:
                other = owners.get(reference)
                if reference == 'PCL.Launcher' or (other and other != owner and (other not in module_map[owner]['requires'] or not other.startswith('support.'))):
                    fail('Undeclared/concrete module AssemblyRef: ' + item['name'] + ' -> ' + reference)
        optional_names = {Path(r['assembly']).stem for r in rows} | {'PCL.Launcher.Authoring'}
        absent_assembly_names = {Path(r['assembly']).stem for r in absent}
        if 'authoring' not in ids:
            absent_assembly_names.add('PCL.Launcher.Authoring')
        for item in managed:
            if item['name'] in absent_assembly_names:
                fail('Unselected module assembly identity present: ' + item['name'])
        selected_types = {t for r in rows if r['id'] in ids for t in r.get('declaredTypes', [])}
        absent_types = {t for r in absent for t in r['pageTypes'] + r.get('declaredTypes', []) + [r['entryType']]} - selected_types
        absent_axaml = {Path(a).name for r in absent for a in r['axaml']}
        for item in metadata:
            if item.get('name') == 'PCL.Launcher':
                expected = {'IceBuildId': manifest['buildId'], 'IceRid': rid, 'IceRuntimeFlavor': flavor}
                if any(item.get('attributes', {}).get(k) != v for k, v in expected.items()):
                    fail('Host assembly Ice build identity does not match manifest')
            if not item['managed']:
                continue
            path = Path(item['path'])
            rel = path.relative_to(root)
            forbidden_refs = optional_names if rel.parts[0] != 'modules' else {Path(r['assembly']).stem for r in absent}
            leaked = set(item['references']) & forbidden_refs
            if leaked:
                fail('Optional AssemblyRef present in ' + path.name + ': ' + str(sorted(leaked)))
            leaked_types = absent_types & set(item['types'])
            if leaked_types:
                fail('Unselected module type embedded in ' + path.name + ': ' + ', '.join(sorted(leaked_types)))
            if any(name in resource for name in absent_axaml for resource in item['resources']):
                fail('Unselected AXAML resource embedded in ' + path.name)
            # Avalonia packs AXAML resource paths inside !AvaloniaResources; names alone are insufficient.
            data = path.read_bytes()
            for name in absent_axaml:
                if name.encode() in data or name.encode('utf-16le') in data:
                    fail('Unselected AXAML packed resource path embedded in ' + path.name + ': ' + name)
        for module in manifest['modules']:
            if module['id'] == 'authoring' and not any(Path(f['path']).name == 'PCL.Launcher.Authoring.dll' for f in module['files']):
                fail('Authoring library missing from authoring files')
            item = next((m for m in metadata if m['path'] == str(root / module['assembly'])), None)
            if not item or module['entryType'] not in item.get('types', []):
                fail('EntryType absent from module metadata: ' + module['id'])
    verified_resources = verify_exclusive_resources(root, rows, ids, metadata)
    return {'buildId': manifest['buildId'], 'rid': rid, 'runtimeFlavor': flavor, 'modules': sorted(ids), 'verifiedFiles': len(inventory), 'metadataChecked': bool(helper_path), 'verifiedExclusiveResources': verified_resources}


def common_properties(build_id, rid):
    return ['-p:Platform=' + ('ARM64' if rid.endswith('arm64') else 'x64'), '-p:Deterministic=true', '-p:ContinuousIntegrationBuild=true',
            '-p:PathMap=' + str(ROOT) + '=/_/pcl-ice', '-p:IceBuildId=' + build_id, '-p:PublishSingleFile=false', '-p:PublishTrimmed=false', '-p:PublishReadyToRun=false',
            '-p:DebugType=None', '-p:DebugSymbols=false', '-p:UseAppHost=true']


def publish_one(stage, rows, selected, build_id, rid, edition, config, helper_path):
    flavor = 'self-contained' if edition == 'Full' else 'framework-dependent'
    properties = common_properties(build_id, rid) + ['-p:IceRuntimeFlavor=' + flavor, '-p:IceRid=' + rid]
    run([dotnet(), 'publish', ROOT / 'PCL.Launcher/PCL.Launcher.csproj', '-c', config, '-r', rid,
         '--self-contained', str(edition == 'Full').lower(), '-o', stage, *properties])
    # Publish each module separately, preserve only output that is absent from the base or identical to it.
    # Private dependencies belong to the module; project dependency modules get their own manifest entry.
    all_module_names = {r['assembly'] for r in rows}
    for row in selected:
        with tempfile.TemporaryDirectory(prefix='.module-', dir=stage.parent) as tmp:
            output = Path(tmp)
            run([dotnet(), 'publish', ROOT / row['project'], '-c', config, '-r', rid, '--self-contained', 'false', '-o', output, *properties, '-p:UseAppHost=false'])
            destination = stage / 'modules' / row['id']
            destination.mkdir(parents=True)
            for path in files(output):
                rel = path.relative_to(output)
                if path.suffix in ('.pdb',) or path.name.endswith(('.deps.json', '.runtimeconfig.json')):
                    continue
                if path.name in all_module_names and path.name != row['assembly']:
                    continue
                base = stage / rel
                if base.is_file():
                    if digest(base) != digest(path):
                        fail('Base/module dependency content conflict: ' + str(rel))
                    continue
                target = destination / rel
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(path, target)
    for source, target in [('LICENSE', 'LICENSE'), ('PCL.Launcher.Core/LICENCE', 'LICENCE.PCL.Launcher.Core'), ('PCL.Launcher/Assets/Images/icon.png', 'Assets/Images/icon.png')]:
        path = stage / target
        path.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT / source, path)
    for name in ('icon.ico', 'icon.icns', 'ice-mark.svg', 'ice-wordmark.svg'):
        source = ROOT / 'PCL.Launcher/Assets/Images' / name
        if source.is_file():
            shutil.copy2(source, stage / 'Assets/Images' / name)
    write_json(stage / 'ice-brand.json', {'product': 'PCL Ice Edition', 'buildId': build_id, 'edition': edition, 'rid': rid, 'runtimeFlavor': flavor,
                                        'icon': 'Assets/Images/icon.png', 'license': 'LICENSE', 'upstreamLicense': 'LICENCE.PCL.Launcher.Core'})
    generate(stage, selected, build_id, rid, flavor)
    report = verify(stage, rows, rid, flavor, ','.join(r['id'] for r in selected), helper_path)
    write_json(stage / 'ice-build.json', report)
    return report


def atomic_publish(stage, output):
    """Atomic directory rename with no replacement, including an empty existing directory."""
    if sys.platform.startswith('linux'):
        import ctypes
        libc = ctypes.CDLL(None, use_errno=True)
        rename = libc.renameat2
        rename.argtypes = [ctypes.c_int, ctypes.c_char_p, ctypes.c_int, ctypes.c_char_p, ctypes.c_uint]
        if rename(-100, os.fsencode(stage), -100, os.fsencode(output), 1) != 0:
            number = ctypes.get_errno()
            raise OSError(number, os.strerror(number), str(output))
    elif os.name == 'nt':
        stage.rename(output)  # Windows MoveFile rejects an existing destination.
    elif sys.platform == 'darwin':
        import ctypes
        libc = ctypes.CDLL(None, use_errno=True)
        rename = libc.renamex_np
        rename.argtypes = [ctypes.c_char_p, ctypes.c_char_p, ctypes.c_uint]
        if rename(os.fsencode(stage), os.fsencode(output), 4) != 0:  # RENAME_EXCL
            number = ctypes.get_errno()
            raise OSError(number, os.strerror(number), str(output))
    else:
        fail('Atomic no-replace publication is unsupported on this host')


def matrix(args):
    rows = catalog()
    selected = select(rows, args.features)
    build_id = args.build_id or source_id()  # exactly once for all cells
    output = Path(args.output).resolve()
    if output.exists():
        fail('Output already exists; choose a new directory: ' + str(output))
    output.parent.mkdir(parents=True, exist_ok=True)
    lock_path = ROOT / '.tools/ice-publish.lock'
    lock_path.parent.mkdir(parents=True, exist_ok=True)
    with lock_path.open('a+') as lock:
        if os.name == 'posix':
            import fcntl
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        with tempfile.TemporaryDirectory(prefix='.' + output.name + '-staging-', dir=output.parent) as tmp:
            stage = Path(tmp) / 'artifact'
            stage.mkdir()
            helper_path = helper(Path(tmp) / 'metadata-helper')
            reports = []
            for rid in args.rids.split(','):
                if rid not in RIDS:
                    fail('Unsupported RID: ' + rid)
                for edition in args.editions.split(','):
                    if edition not in ('Full', 'Lite'):
                        fail('Unsupported edition: ' + edition)
                    cell = stage / (edition + '-' + rid)
                    cell.mkdir()
                    reports.append(publish_one(cell, rows, selected, build_id, rid, edition, args.configuration, helper_path))
            write_json(stage / 'matrix.json', {'buildId': build_id, 'features': [r['id'] for r in selected], 'artifacts': reports})
            # Same-parent rename publishes the complete verified matrix at once. Never merge/delete a destination.
            if output.exists():
                fail('Output appeared during publish: ' + str(output))
            atomic_publish(stage, output)
    print(json.dumps({'output': str(output), 'buildId': build_id, 'artifacts': reports}, indent=2))


def export_artifact(source, output, rows, features, helper_path):
    """Create a verified subset from a published template without invoking publish."""
    source, output = Path(source).resolve(), Path(output).resolve()
    if output.exists() or output.is_relative_to(source):
        fail('Export requires a new destination outside the template: ' + str(output))
    verify(source, rows, helper_path=helper_path)
    manifest = read_json(source / 'features.json')
    selected = select(rows, features)
    available = {m['id']: m for m in manifest['modules']}
    missing = {r['id'] for r in selected} - available.keys()
    if missing:
        fail('Template lacks selected modules: ' + ', '.join(sorted(missing)))
    entries = list(manifest['baseFiles'])
    for row in selected:
        entries.extend(available[row['id']]['files'])
    if manifest['preset']:
        entries.append(manifest['preset'])
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix='.' + output.name + '-export-', dir=output.parent) as tmp:
        stage = Path(tmp) / 'artifact'
        stage.mkdir()
        for entry in entries:
            target = safe_path(stage, entry['path'])
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(safe_path(source, entry['path']), target)
        derived = generate(stage, selected, manifest['buildId'], manifest['rid'], manifest['runtimeFlavor'])
        if manifest['preset']:
            derived['preset'] = manifest['preset']
            derived['baseFiles'] = [entry for entry in derived['baseFiles'] if entry['path'] != manifest['preset']['path']]
            write_json(stage / 'features.json', derived)
        report = verify(stage, rows, manifest['rid'], manifest['runtimeFlavor'], features, helper_path)
        write_json(stage / 'ice-build.json', report)
        atomic_publish(stage, output)
    return {'output': str(output), **report}


def main():
    setup_env()
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest='command', required=True)
    p = sub.add_parser('catalog'); p.add_argument('--output')
    sub.add_parser('build-id')
    p = sub.add_parser('matrix')
    p.add_argument('--output', required=True); p.add_argument('--rids', default='win-x64,win-arm64'); p.add_argument('--editions', default='Full,Lite')
    p.add_argument('--features', default='all'); p.add_argument('--configuration', default='Release'); p.add_argument('--build-id')
    p = sub.add_parser('manifest')
    p.add_argument('artifact'); p.add_argument('--features', default='all'); p.add_argument('--build-id', required=True); p.add_argument('--rid', choices=RIDS, required=True)
    p.add_argument('--runtime-flavor', choices=('self-contained', 'framework-dependent'), required=True)
    p = sub.add_parser('export', help='Offline subset export from a verified artifact; no publish')
    p.add_argument('template'); p.add_argument('--output', required=True); p.add_argument('--features', default='minimal')
    p.add_argument('--helper', help='Prebuilt MetadataInspect.dll (otherwise built in temporary directory)')
    p = sub.add_parser('verify')
    p.add_argument('artifact'); p.add_argument('--rid', choices=RIDS); p.add_argument('--runtime-flavor', choices=('self-contained', 'framework-dependent'))
    p.add_argument('--features'); p.add_argument('--helper', help='Prebuilt MetadataInspect.dll (otherwise built in temporary directory)')
    args = parser.parse_args()
    if args.command == 'build-id':
        print(source_id())
    elif args.command == 'catalog':
        data = catalog()
        if args.output: write_json(Path(args.output), data)
        else: print(json.dumps(data, indent=2))
    elif args.command == 'matrix':
        matrix(args)
    elif args.command == 'manifest':
        generate(Path(args.artifact).resolve(), select(catalog(), args.features), args.build_id, args.rid, args.runtime_flavor)
    else:
        with tempfile.TemporaryDirectory(prefix='ice-metadata-') as tmp:
            tool = Path(args.helper).resolve() if args.helper else helper(Path(tmp))
            if args.command == 'export':
                result = export_artifact(args.template, args.output, catalog(), args.features, tool)
            else:
                result = verify(Path(args.artifact).resolve(), catalog(), args.rid, args.runtime_flavor, args.features, tool)
            print(json.dumps(result, indent=2))


if __name__ == '__main__':
    try:
        main()
    except (ValueError, OSError, subprocess.CalledProcessError) as error:
        print('ice packaging: ' + str(error), file=sys.stderr)
        sys.exit(1)
