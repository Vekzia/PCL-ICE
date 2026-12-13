#!/usr/bin/env python3
"""Isolated packaging tests: builds only MetadataInspect plus tiny synthetic assemblies."""
import importlib.util
import json
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile

spec = importlib.util.spec_from_file_location('ice_package', Path(__file__).with_name('package.py'))
pkg = importlib.util.module_from_spec(spec)
spec.loader.exec_module(pkg)
pkg.setup_env()


def expect_failure(action, label, contains=None):
    try:
        action()
    except (ValueError, OSError) as error:
        if contains and contains not in str(error):
            raise AssertionError('Wrong failure for ' + label + ': ' + str(error)) from error
        print('PASS reject: ' + label)
    else:
        raise AssertionError('Unexpected success: ' + label)


def packed_avalonia(entries):
    """Avalonia v2: index length, version/count, 7-bit UTF-8 paths, offset/size, bytes."""
    index = bytearray(struct.pack('<ii', 2, len(entries)))
    payload = bytearray()
    for path, content in entries:
        encoded = ('/' + path).encode()
        length = len(encoded)
        while length >= 128:
            index.append((length & 127) | 128)
            length >>= 7
        index.append(length)
        index.extend(encoded)
        index.extend(struct.pack('<ii', len(payload), len(content)))
        payload.extend(content)
    return struct.pack('<i', len(index)) + index + payload


with tempfile.TemporaryDirectory(prefix='ice-packaging-selftest-') as temporary:
    root = Path(temporary)
    catalog_root = root / 'catalog'
    resource_path = 'Assets/Images/Icons/FixtureExclusive.png'
    resource_source = catalog_root / resource_path
    resource_source.parent.mkdir(parents=True)
    resource_source.write_bytes(b'\x89PNG\r\n\x1a\nIce exclusive resource self-test payload\x00\xff')
    resource_declaration = '<ItemGroup><AvaloniaResource Include="../../' + resource_path + '" Link="' + resource_path + '" IceFeatureExclusive="true" /></ItemGroup>'
    projects = {}
    for name, identifier in (('RegistryClient', 'fixture.registry'), ('ReferenceClient', 'fixture.reference'), ('Markup', 'support.markup'), ('Services', 'support.services')):
        project = catalog_root / 'PCL.Launcher.Features' / name / (name + '.csproj')
        project.parent.mkdir(parents=True)
        extra = ''
        if name in ('RegistryClient', 'ReferenceClient'):
            extra = '<IceFeatureRequires> support.markup ; support.services, support.markup ;; </IceFeatureRequires>'
        if name == 'ReferenceClient':
            extra = '<IceFeatureRequires>support.services</IceFeatureRequires>'
        reference = '<ItemGroup><ProjectReference Include="../Markup/Markup.csproj" /></ItemGroup>' if name == 'ReferenceClient' else ''
        project.write_text('<Project><PropertyGroup><IceFeatureId>' + identifier + '</IceFeatureId><IceFeatureEntryType>Fixture.' + name + '</IceFeatureEntryType>' + extra + '</PropertyGroup>' + reference + (resource_declaration if name == 'RegistryClient' else '') + '</Project>')
        projects[name] = project
    original_root = pkg.ROOT
    pkg.ROOT = catalog_root
    try:
        catalog_rows = pkg.catalog()
        by_id = {row['id']: row for row in catalog_rows}
        assert by_id['fixture.registry']['projectReferences'] == []
        assert by_id['fixture.registry']['requires'] == ['support.markup', 'support.services']
        assert by_id['fixture.reference']['requires'] == ['support.markup', 'support.services']
        exclusive_resource = dict(path=resource_path, source=resource_path, sha256=pkg.digest(resource_source), size=resource_source.stat().st_size)
        assert by_id['fixture.registry']['exclusiveResources'] == [exclusive_resource]
        assert by_id['fixture.reference']['exclusiveResources'] == []
        selected = pkg.select(catalog_rows, 'fixture.registry')
        assert {row['id'] for row in selected} == {'fixture.registry', 'support.markup', 'support.services'}
        artifact = root / 'registry-manifest'
        for row in selected:
            assembly = artifact / 'modules' / row['id'] / row['assembly']
            assembly.parent.mkdir(parents=True)
            assembly.write_bytes(b'catalog-only fixture')
        manifest = pkg.generate(artifact, selected, 'fixture-build', 'win-x64', 'framework-dependent')
        assert next(row for row in manifest['modules'] if row['id'] == 'fixture.registry')['requires'] == ['support.markup', 'support.services']
        registry_project = projects['RegistryClient']
        original_project = registry_project.read_text()
        registry_project.write_text(original_project.replace('support.services', 'support.unknown'))
        expect_failure(pkg.catalog, 'unknown IceFeatureRequires')
        registry_project.write_text(original_project.replace('support.services', 'fixture.registry'))
        expect_failure(pkg.catalog, 'self IceFeatureRequires')
        registry_project.write_text(original_project)
        reference_project = projects['ReferenceClient']
        original_reference = reference_project.read_text()
        reference_project.write_text(original_reference.replace('</Project>', resource_declaration + '</Project>'))
        expect_failure(pkg.catalog, 'duplicate exclusive resource owner')
        reference_project.write_text(original_reference)
        registry_project.write_text(original_project.replace('Link="' + resource_path + '"', 'Link="../escape.png"'))
        expect_failure(pkg.catalog, 'exclusive resource Link traversal')
        registry_project.write_text(original_project)
        print('PASS explicit dependencies, manifest closure and exclusive resource declarations')
    finally:
        pkg.ROOT = original_root
    tool = pkg.helper(root / 'helper')
    source = root / 'fixture'
    source.mkdir()
    (source / 'Host.csproj').write_text('''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><AssemblyName>PCL.Launcher</AssemblyName></PropertyGroup><ItemGroup><AssemblyMetadata Include="IceBuildId" Value="fixture-build"/><AssemblyMetadata Include="IceRid" Value="win-x64"/><AssemblyMetadata Include="IceRuntimeFlavor" Value="framework-dependent"/></ItemGroup></Project>''')
    (source / 'Host.cs').write_text('namespace Fixture; public class Host {}')
    pkg.run([pkg.dotnet(), 'build', source / 'Host.csproj', '-c', 'Release', '-o', root / 'host'])
    (source / 'Host.cs').write_text('namespace Fixture; public class OptionalModule {} public class OptionalPage {}')
    packed_bytes = packed_avalonia([(resource_path, resource_source.read_bytes())])
    (source / 'Fixture.pack').write_bytes(packed_bytes)
    project = source / 'Host.csproj'
    plain_project = project.read_text()
    packed_project = plain_project.replace('</Project>', '<ItemGroup><EmbeddedResource Include="Fixture.pack" LogicalName="!AvaloniaResources" /></ItemGroup></Project>')
    project.write_text(packed_project)
    pkg.run([pkg.dotnet(), 'build', project, '-c', 'Release', '-o', root / 'module', '-p:AssemblyName=Fixture.Optional', '-t:Rebuild'])
    project.write_text(plain_project)
    resource_inventory = exclusive_resource.copy()
    # The fixture source lives outside the checkout; scope only the resource validator to it.
    rows = [dict(id='fixture.optional', version='1.0.0', requires=[], entryType='Fixture.OptionalModule', assembly='Fixture.Optional.dll', axaml=['OptionalPage.axaml'], pageTypes=['Fixture.OptionalPage'], exclusiveResources=[resource_inventory])]
    original_resource_check = pkg.verify_exclusive_resources
    def isolated_resource_check(*args, **kwargs):
        checkout_root = pkg.ROOT
        pkg.ROOT = catalog_root
        try:
            return original_resource_check(*args, **kwargs)
        finally:
            pkg.ROOT = checkout_root
    pkg.verify_exclusive_resources = isolated_resource_check
    def fixture(path, selected):
        path.mkdir()
        shutil.copy2(root / 'host/PCL.Launcher.dll', path / 'PCL.Launcher.dll')
        apphost = bytearray(128)
        apphost[:2] = b'MZ'; apphost[60:64] = (64).to_bytes(4, 'little'); apphost[64:68] = b'PE\0\0'; apphost[68:70] = (0x8664).to_bytes(2, 'little')
        (path / 'PCL.Launcher.exe').write_bytes(apphost)
        pkg.write_json(path / 'PCL.Launcher.runtimeconfig.json', {'runtimeOptions': {'framework': {'name': 'Microsoft.NETCore.App', 'version': '10.0.0'}}})
        pkg.write_json(path / 'PCL.Launcher.deps.json', {'runtimeTarget': {'name': '.NETCoreApp,Version=v10.0/win-x64'}})
        for name in ('LICENSE', 'LICENCE.PCL.Launcher.Core', 'Assets/Images/icon.png', 'ice-brand.json'):
            file = path / name
            file.parent.mkdir(parents=True, exist_ok=True)
            file.write_text('fixture')
        if selected:
            destination = path / 'modules/fixture.optional'
            destination.mkdir(parents=True)
            shutil.copy2(root / 'module/Fixture.Optional.dll', destination / 'Fixture.Optional.dll')
        return pkg.generate(path, rows if selected else [], 'fixture-build', 'win-x64', 'framework-dependent')
    full = root / 'all-features'
    minimal = root / 'minimal'
    fixture(full, True)
    fixture(minimal, False)
    for path, features in ((full, 'all'), (minimal, 'minimal')):
        result = pkg.verify(path, rows, 'win-x64', 'framework-dependent', features, tool)
        print('PASS fixture inventory+metadata: ' + json.dumps(result))
    exported = root / 'exported-minimal'
    result = pkg.export_artifact(full, exported, rows, 'minimal', tool)
    assert result['buildId'] == 'fixture-build' and result['modules'] == []
    assert not (exported / 'modules').exists()
    assert pkg.digest(exported / 'PCL.Launcher.dll') == pkg.digest(full / 'PCL.Launcher.dll')
    pkg.export_artifact(full, root / 'exported-all', rows, 'all', tool)
    expect_failure(lambda: pkg.export_artifact(full, exported, rows, 'minimal', tool), 'existing offline export destination')
    expect_failure(lambda: pkg.export_artifact(minimal, root / 'missing-export', rows, 'all', tool), 'offline template lacks selected module')
    print('PASS offline exports preserve build identity and omit unselected module files')
    expect_failure(lambda: pkg.verify(full, rows, 'win-arm64', helper_path=tool), 'RID mismatch')
    expect_failure(lambda: pkg.verify(full, rows, expected_flavor='self-contained', helper_path=tool), 'runtime flavor mismatch')
    module = full / 'modules/fixture.optional/Fixture.Optional.dll'
    original = module.read_bytes()
    module.write_bytes(original + b'changed')
    expect_failure(lambda: pkg.verify(full, rows, helper_path=tool), 'module hash mismatch')
    module.write_bytes(original)
    exclusive_payload = resource_source.read_bytes()
    module.write_bytes(original.replace(exclusive_payload, b'X' * len(exclusive_payload)))
    pkg.generate(full, rows, 'fixture-build', 'win-x64', 'framework-dependent')
    expect_failure(lambda: pkg.verify(full, rows, helper_path=tool), 'missing selected exclusive PNG bytes', 'Exclusive resource content missing')
    module.write_bytes(original.replace(resource_path.encode(), resource_path.replace('Fixture', 'Renamed').encode()))
    pkg.generate(full, rows, 'fixture-build', 'win-x64', 'framework-dependent')
    expect_failure(lambda: pkg.verify(full, rows, helper_path=tool), 'wrong exclusive packed resource path', 'Invalid exclusive Avalonia packed resource')
    module.write_bytes(original.replace(exclusive_payload, b'X' * len(exclusive_payload)) + exclusive_payload)
    pkg.generate(full, rows, 'fixture-build', 'win-x64', 'framework-dependent')
    expect_failure(lambda: pkg.verify(full, rows, helper_path=tool), 'wrong packed resource hash despite loose bytes in owner', 'Invalid exclusive Avalonia packed resource')
    module.write_bytes(original.replace(b'!AvaloniaResources', b'!OtherResourcePack'))
    pkg.generate(full, rows, 'fixture-build', 'win-x64', 'framework-dependent')
    expect_failure(lambda: pkg.verify(full, rows, helper_path=tool), 'exclusive bytes without Avalonia resource table', 'Exclusive Avalonia packed resource missing')
    module.write_bytes(original)
    pkg.generate(full, rows, 'fixture-build', 'win-x64', 'framework-dependent')
    for artifact, features in ((full, rows), (minimal, [])):
        leak = artifact / 'renamed-resource.bin'
        leak.write_bytes(exclusive_payload)
        pkg.generate(artifact, features, 'fixture-build', 'win-x64', 'framework-dependent')
        expect_failure(lambda: pkg.verify(artifact, rows, helper_path=tool), 'renamed loose exclusive PNG in ' + artifact.name, 'Exclusive resource content outside owner')
        leak.unlink()
        base_host = artifact / 'PCL.Launcher.dll'
        base_original = base_host.read_bytes()
        base_host.write_bytes(base_original + packed_bytes)
        pkg.generate(artifact, features, 'fixture-build', 'win-x64', 'framework-dependent')
        expect_failure(lambda: pkg.verify(artifact, rows, helper_path=tool), 'exclusive packed payload leaked into base host in ' + artifact.name, 'Exclusive resource content outside owner')
        base_host.write_bytes(base_original)
        pkg.generate(artifact, features, 'fixture-build', 'win-x64', 'framework-dependent')
    print('PASS exclusive PNG owner, packed path/hash and selected/unselected absence checks')
    shutil.copy2(module, minimal / 'Fixture.Optional.dll')
    pkg.generate(minimal, [], 'fixture-build', 'win-x64', 'framework-dependent')
    expect_failure(lambda: pkg.verify(minimal, rows, helper_path=tool), 'unselected module binary')
    (minimal / 'Fixture.Optional.dll').unlink()
    shutil.copy2(module, minimal / 'PCL.Leaked.dll')
    pkg.generate(minimal, [], 'fixture-build', 'win-x64', 'framework-dependent')
    expect_failure(lambda: pkg.verify(minimal, rows, helper_path=tool), 'renamed unselected assembly identity')
    (minimal / 'PCL.Leaked.dll').unlink()
    (source / 'Host.cs').write_text('namespace Fixture; public class OptionalLogic {}')
    pkg.run([pkg.dotnet(), 'build', source / 'Host.csproj', '-c', 'Release', '-o', root / 'ordinary-logic', '-p:AssemblyName=Ordinary.Logic', '-t:Rebuild'])
    shutil.copy2(root / 'ordinary-logic/Ordinary.Logic.dll', minimal / 'arbitrary-name.dll')
    rows[0]['declaredTypes'] = pkg.declared_types([source / 'Host.cs'])
    assert rows[0]['declaredTypes'] == ['Fixture.OptionalLogic']
    pkg.generate(minimal, [], 'fixture-build', 'win-x64', 'framework-dependent')
    expect_failure(lambda: pkg.verify(minimal, rows, helper_path=tool), 'unselected ordinary source-declared logic type')
    (minimal / 'arbitrary-name.dll').unlink()
    host = minimal / 'PCL.Launcher.dll'
    host_bytes = host.read_bytes()
    host.write_bytes(host_bytes + b'OptionalPage.axaml')
    pkg.generate(minimal, [], 'fixture-build', 'win-x64', 'framework-dependent')
    expect_failure(lambda: pkg.verify(minimal, rows, helper_path=tool), 'packed AXAML path')
    host.write_bytes(host_bytes)
    project = source / 'Host.csproj'
    text = project.read_text().replace('</Project>', '<ItemGroup><Reference Include="Fixture.Optional"><HintPath>' + str(module) + '</HintPath></Reference></ItemGroup></Project>')
    project.write_text(text)
    (source / 'Host.cs').write_text('namespace Fixture; public class Host { public OptionalModule Feature() => new OptionalModule(); }')
    pkg.run([pkg.dotnet(), 'build', project, '-c', 'Release', '-o', root / 'leaking-host', '-t:Rebuild'])
    shutil.copy2(root / 'leaking-host/PCL.Launcher.dll', host)
    pkg.generate(minimal, [], 'fixture-build', 'win-x64', 'framework-dependent')
    expect_failure(lambda: pkg.verify(minimal, rows, helper_path=tool), 'optional AssemblyRef in base host')
    host.write_bytes(host_bytes)
    apphost = minimal / 'PCL.Launcher.exe'
    wrong_machine = bytearray(apphost.read_bytes()); wrong_machine[68:70] = (0xAA64).to_bytes(2, 'little'); apphost.write_bytes(wrong_machine)
    pkg.generate(minimal, [], 'fixture-build', 'win-x64', 'framework-dependent')
    expect_failure(lambda: pkg.verify(minimal, rows, helper_path=tool), 'native apphost machine mismatch')
    expect_failure(lambda: pkg.safe_path(full, '../escape'), 'path traversal')
    stage = root / 'stage'
    destination = root / 'existing'
    stage.mkdir(); destination.mkdir()
    (destination / 'IceData').mkdir()
    (destination / 'IceData/user.txt').write_text('keep')
    expect_failure(lambda: pkg.atomic_publish(stage, destination), 'existing destination')
    assert (destination / 'IceData/user.txt').read_text() == 'keep'
    empty = root / 'existing-empty'; empty.mkdir()
    expect_failure(lambda: pkg.atomic_publish(stage, empty), 'existing empty destination')
    pkg.atomic_publish(stage, root / 'published')
    assert (root / 'published').is_dir() and not stage.exists()
    print('PASS atomic no-replace publication and IceData preservation')
    closure_rows = [dict(id='a', requires=['support.b']), dict(id='support.b', requires=[])]
    assert {r['id'] for r in pkg.select(closure_rows, 'a')} == {'a', 'support.b'}
    expect_failure(lambda: pkg.select(closure_rows, 'missing'), 'unknown feature')
    print('PASS dependency closure')
print('All isolated packaging self-tests passed; these fixtures do not constitute launcher publish/UI validation.')
