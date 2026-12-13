# PCL Ice 打包工程

此工具将基础 Launcher 与显式模块分离，输出 Full/Lite × RID 的独立目录。Full 为 `self-contained`（携带 .NET）；Lite 为 `framework-dependent`（目标机器安装匹配 .NET）。功能子集通过 `--features` 独立控制，Full 并不隐含所有功能，Lite 也不隐含裁剪。

## 工具和约定

需要 Python 3.10+、Git、.NET SDK。默认工具为仓库 `.tools/dotnet/dotnet`，`DOTNET_ROOT=.tools/dotnet`，`NUGET_PACKAGES=.tools/nuget`；可通过环境变量 `DOTNET`、`DOTNET_ROOT`、`NUGET_PACKAGES` 覆盖。独立 MetadataInspect 工具使用 `System.Reflection.Metadata` 读取 PE，不加载或执行目标应用，允许在 Linux 检查 Windows/ARM64 产物。检查工具与 Launcher 都使用 net10，不依赖 major roll-forward。

当前构建环境已通过 `python3 scripts/ice/install-runtime.py` 从[官方release metadata](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json)下载 .NET Runtime 10.0.16 linux-x64，核对官方 SHA-512 后仅安装 `shared/Microsoft.NETCore.App/10.0.16/`，保留现有SDK与host。安装记录在 `.tools/ice-runtime-download/installation.json`。该安装器使用 Python 3.12+ tarfile data filter；打包主脚本支持 Python 3.10+。

新增脚本均位于 `scripts/ice/`，与旧 `scripts/publish.sh` 分离。原子无覆盖发布使用 Linux `renameat2(RENAME_NOREPLACE)`、Windows MoveFile 或 macOS `renamex_np(RENAME_EXCL)`；当前实际执行证据来自 Linux 宿主，Windows/macOS 分支待对应宿主验证。

## 明确模块清单

```bash
python3 scripts/ice/package.py catalog --output /tmp/ice-catalog.json
```

Catalog 仅枚举 `PCL.Launcher.Features/*/*.csproj` 这一明确工程边界，从每个项目读取 `IceFeatureId`、`IceFeatureEntryType`、`IceFeatureVersion`（后者默认 `Version` 或 `1.0.0`）。缺少前两项时仅接受该项目目录内恰好一个实现 `ILauncherFeatureModule` 且 `Id` 为字符串常量的入口。入口缺失或存在歧义会终止发布，不运行应用层的反射目录扫描。AssemblyName 来自项目，缺省取项目文件名。

`requires` 合并可打包工程之间的 `ProjectReference`（排除 `ReferenceOutputAssembly=false`）与项目属性 `IceFeatureRequires`，去重后排序。显式属性接受分号或逗号分隔并忽略空项，例如 `<IceFeatureRequires>support.markup;support.services</IceFeatureRequires>`；未知 ID 或自身依赖会终止目录生成。该属性用于 Contracts registry 等运行时服务依赖：Homepage/Help 即使没有对 MarkupSupport 的 `ProjectReference`，仍可声明 `support.markup`，选择功能时自动纳入完整依赖闭包并写入 manifest。跨模块静态引用只接受明确依赖的 `support.*`。例如下载模块可以依赖 `support.install-ui`，可选具体页面模块相互静态引用会被 metadata 检查拦截。`authoring` 项目的 `PCL.Launcher.Authoring.dll` 属于该模块自己的文件清单，minimal 中不会携带它。

## 构建矩阵

在所有并行代理的源代码变更完成、构建协调者放行之后执行；脚本内部串行 publish，不与其他 solution build 并发运行。POSIX 使用 `.tools/ice-publish.lock` 防止该工具自身并发写共享 `obj`。

```bash
# 一次捕获buildId，给完整和minimal两套矩阵复用。
BUILD_ID="$(python3 scripts/ice/package.py build-id)"

# Full/Lite × Windows x64/ARM64，所有模块。
python3 scripts/ice/package.py matrix \
  --output dist/ice-all \
  --build-id "$BUILD_ID" \
  --features all

# 同一buildId，基础应用，无可选模块。
python3 scripts/ice/package.py matrix \
  --output dist/ice-minimal \
  --build-id "$BUILD_ID" \
  --features minimal

# 显式功能子集；support依赖自动补齐。
python3 scripts/ice/package.py matrix \
  --output dist/ice-custom \
  --build-id "$BUILD_ID" \
  --rids win-x64 --editions Lite \
  --features settings.launch,download.versions

# 可选Linux/macOS交叉发布。
python3 scripts/ice/package.py matrix \
  --output dist/ice-unix \
  --build-id "$BUILD_ID" \
  --rids linux-x64,linux-arm64,osx-x64,osx-arm64 \
  --editions Full,Lite --features all
```

默认 configuration 为 Release，可用 `--configuration Beta` 覆盖。`--rids` 默认 `win-x64,win-arm64`，`--editions` 默认 `Full,Lite`。每个输出根目录包含 `matrix.json` 与 `Full-win-x64` 等目录。目标根目录必须全新；已有目录（含空目录）会保留并报错。构建在目标同一父目录的临时 staging 进行，所有 cell 验证成功后一次原子 rename；失败自动清理自身 staging，不合并目标、不清理任何用户 `IceData`。

未传 `--build-id` 时，每次 matrix 仅计算一次：Git HEAD 短值 + tracked/未忽略 untracked 源文件路径及内容的稳定 SHA-256；忽略 bin/obj、工具缓存、dist 与 Python缓存，不使用时间戳。相同工作树产生相同 ID，整个矩阵固定同一个 ID。请先完成所有源文件编辑再捕获 ID。

每次 publish 固定 `Deterministic=true`、`ContinuousIntegrationBuild=true`、源码 `PathMap`、`IceBuildId`、`IceRid`、`IceRuntimeFlavor`、无PDB、无single-file、无trimming与无ReadyToRun。依赖版本由项目显式版本与所用 SDK/NuGet 缓存决定；该流程提供确定的构建输入及清单，尚未声明跨不同 SDK/包源逐字节相同。复现时使用同一 SDK、相同项目与包版本。

基础 host 先 publish；可选项目分别 publish 到临时目录，剔除基础目录已携带且 hash 相同的依赖，保留模块 DLL、私有 library 与其他实际支持文件到 `modules/<id>/`。与基础依赖内容冲突会终止。模块项目输出中其他模块 DLL 由它们各自闭包条目拥有，不重复复制。基础 EXE/其他基础 PCL assembly 的 optional AssemblyRef 会验证失败，避免静态引用把可选功能拉回宿主。

## Manifest 与文件布局

```text
Full-win-x64/
  PCL.Launcher.exe
  PCL.Launcher.dll
  PCL.Launcher.deps.json
  PCL.Launcher.runtimeconfig.json
  LICENSE
  LICENCE.PCL.Launcher.Core
  Assets/Images/icon.png
  ice-brand.json
  features.json
  ice-build.json
  modules/
    settings.launch/PCL.Launcher.Features.Settings.Launch.dll
    authoring/PCL.Launcher.Features.Authoring.dll
    authoring/PCL.Launcher.Authoring.dll
```

`features.json` 使用 Contracts v1 camelCase schema：

```json
{
  "schemaVersion": 1,
  "buildId": "HEAD-contenthash",
  "apiVersion": 1,
  "rid": "win-x64",
  "runtimeFlavor": "self-contained",
  "baseFiles": [{"path": "PCL.Launcher.dll", "sha256": "...64 hex..."}],
  "preset": null,
  "modules": [{
    "id": "settings.launch",
    "version": "1.0.0",
    "requires": [],
    "assembly": "modules/settings.launch/PCL.Launcher.Features.Settings.Launch.dll",
    "entryType": "PCL.Launcher.Features.Settings.Launch.SettingsLaunchModule",
    "files": [{"path": "modules/settings.launch/PCL.Launcher.Features.Settings.Launch.dll", "sha256": "...64 hex..."}]
  }]
}
```

每个真实模块/支持文件均以相对路径与 SHA-256 记录，所有 ownership disjoint。`baseFiles` 排除 modules、任何 IceData/templates 路径和 Authoring library。初始模板没有配置预设，所以 `preset:null`。本地作者器只复制 baseFiles + 所选模块闭包；可将某个完整产物根目录作为模板，跨 RID/runtime 选择同 buildId 的其他矩阵根目录。

如使用已有分离输出重新生成 manifest（只写该 artifact 的 features.json）：

```bash
python3 scripts/ice/package.py manifest dist/ice-all/Full-win-x64 \
  --features all --build-id "$BUILD_ID" \
  --rid win-x64 --runtime-flavor self-contained
```

manifest 生成枚举实际模块目录文件；缺入口 assembly 或Authoring library误入基础会报错。不要在含用户数据的目录使用此命令作为“清理”方式；验证器会报告任何未列入清单的文件。

## 从模板离线导出

已发布矩阵中的每个 cell 均可作为离线模板。`export` 先验证源模板的清单、hash 和 metadata，仅复制 `baseFiles`、选择的模块闭包与已有 preset，然后重新生成清单和验证报告，原子写入全新目标目录；保留相同 buildId/RID/runtimeFlavor，不调用 `dotnet publish`。目标位于模板目录之外，原模板保持原样。

```bash
python3 scripts/ice/package.py export .artifacts/windows-full-matrix-RUN/Full-win-x64 \
  --output .artifacts/windows-minimal-RUN/Full-win-x64 --features minimal

python3 scripts/ice/package.py export .artifacts/windows-full-matrix-RUN/Lite-win-arm64 \
  --output .artifacts/windows-custom-RUN/Lite-win-arm64 --features homepage,help
```

对四个 cell 分别执行即可从同一矩阵生成 Full/Lite × win-x64/win-arm64 minimal，无需再次 publish 模块。`.artifacts` 与 dist 一样排除在 source buildId 内容计算之外。此命令用于打包脚本验证；真实作者器调用由 `AuthoringCli` 的 .NET `AuthoringService` 完成。

## Artifact 验证

```bash
python3 scripts/ice/package.py verify dist/ice-all/Full-win-x64 \
  --rid win-x64 --runtime-flavor self-contained --features all

python3 scripts/ice/package.py verify dist/ice-minimal/Lite-win-arm64 \
  --rid win-arm64 --runtime-flavor framework-dependent --features minimal

# 只构建工具与临时合成程序集，不构建Launcher/solution。
python3 scripts/ice/selftest.py
```

默认 verify 在临时目录构建独立检查工具，可传 `--helper /absolute/MetadataInspect.dll` 复用已构建工具。检查内容包括：

- manifest schema/API/buildId、选择闭包、每个实际文件的 inventory/SHA-256、canonical 相对路径及重复/大小写冲突；
- runtimeconfig 的 includedFrameworks 或 framework(s)、coreclr 实际存在状态、deps.json 的 RID，以及 PE/ELF/Mach-O apphost 的原生机器类型；
- 宿主 AssemblyMetadata 中 IceBuildId/IceRid/IceRuntimeFlavor 与manifest相等；
- LICENSE、Core上游许可、图标和 Ice 品牌元数据；
- 未选模块文件名与实际 assembly identity、Authoring library、编译AXAML页面类型与打包AXAML路径；对产物全部 DLL 读取metadata，改名复制仍被识别；
- Catalog 动态提取模块本地源码与 `Compile Include` 链接源码中的 class/record/struct/interface/enum 声明（含泛型参数数量），验证未选模块入口、普通逻辑类型和页面类型未残留；新项目自动纳入，不维护固定模块数量的类名表；
- 基础PCL程序集无任一可选模块 AssemblyRef，模块不引用宿主，跨模块静态引用只指向 declared `support.*`；模块EntryType存在；
- 模块托管 assembly identity 无重复，支持文件可归属正确模块。

`ice-build.json` 记录每个产物的验证结果，`matrix.json` 汇总同buildId矩阵；它们是报告而非运行时输入。清单不包含自身与报告，避免自引用 hash。

当前已经实际执行的工具验证是 `env -u DOTNET_ROLL_FORWARD python3 scripts/ice/selftest.py`（本地 .NET 10.0.16）：完整功能/minimal合成清单、metadata读取、hash/RID/runtime不匹配反例、未选模块和页面类型反例、packed AXAML路径、宿主optional AssemblyRef、原生apphost机器类型、路径穿越、已有目标目录原子无覆盖、IceData保留及依赖闭包；另有无 `ProjectReference` 的 registry-only `IceFeatureRequires` 合成目录，覆盖分号/逗号混用、去重、与工程引用合并、manifest 依赖保留和未知/自身依赖反例。实际工作树的 Homepage/Help catalog 已确认包含 `support.markup`。Launcher Full/Lite 实际矩阵发布应由主代理在模块编译完成后执行并回报；这里不将合成fixture结果描述为Windows UI实机验证。
