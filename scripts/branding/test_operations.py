#!/usr/bin/env python3
"""Compile the real branding sources and MSTest cases without building launcher/module projects."""
from pathlib import Path
import os
import shutil
import subprocess
import json

root = Path(__file__).resolve().parents[2]
work = root / '.tools' / 'branding-tests'
work.mkdir(parents=True, exist_ok=True)
dotnet = root / '.tools' / 'dotnet' / 'dotnet'
sdk = sorted((dotnet.parent / 'sdk').glob('*/Roslyn/bincore/csc.dll'))[-1]
refs = sorted((dotnet.parent / 'packs' / 'Microsoft.NETCore.App.Ref').glob('*/ref/net*'))[-1]
runtime = refs.parent.parent.name
framework = sorted((root / '.tools/nuget/mstest.testframework').glob('*/lib/net9.0/MSTest.TestFramework.dll'))[-1]
runner = work / 'Runner.cs'
runner.write_text('''using System;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
namespace PCL.Core.App { public static class Basics { public static string VersionName => "1.0.0-test"; } }
public static class Runner {
 public static async Task<int> Main() {
  var type = typeof(PCL.Core.Test.Branding.IceOperationsTest);
  var instance = Activator.CreateInstance(type);
  var passed = 0; var failed = 0;
  foreach (var method in type.GetMethods()) {
   if (method.GetCustomAttribute<TestMethodAttribute>() is null) continue;
   try { if (method.Invoke(instance, null) is Task task) await task; Console.WriteLine("PASS " + method.Name); passed++; }
   catch (Exception ex) { Console.WriteLine("FAIL " + method.Name + " " + (ex is TargetInvocationException ? ex.InnerException : ex)); failed++; }
  }
  Console.WriteLine($"Branding tests: {passed} passed, {failed} failed");
  return failed == 0 ? 0 : 1;
 }
}
''')
output = work / 'BrandingTests.dll'
args = ['-nologo', '-target:exe', '-langversion:preview', '-nullable:enable', '-out:' + str(output)]
args += ['-r:' + str(ref) for ref in refs.glob('*.dll')]
args += ['-r:' + str(framework)]
args += [str(source) for source in (root / 'PCL.Core/App/Branding').glob('*.cs')]
args += [str(root / 'PCL.Core.Test/Branding/IceOperationsTest.cs'), str(runner)]
response = work / 'compile.rsp'
response.write_text('\n'.join('"' + arg + '"' for arg in args))
env = os.environ | {'DOTNET_ROOT': str(dotnet.parent), 'DOTNET_CLI_HOME': str(root / '.tools/dotnet-home'),
                    'NUGET_PACKAGES': str(root / '.tools/nuget'), 'PCL_ICE_TEST_ROOT': str(root)}
subprocess.run([str(dotnet), str(sdk), '@' + str(response)], cwd=root, env=env, check=True)
shutil.copy2(framework, work / framework.name)
output.with_suffix('.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {'tfm': refs.name,
    'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime}}}))
subprocess.run([str(dotnet), str(output)], cwd=root, env=env, check=True)
