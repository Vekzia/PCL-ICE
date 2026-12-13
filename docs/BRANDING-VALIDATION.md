# Brand and operations verification — 2026-12-12

Scope: resumed the stopped branding worker's files in the shared `/root/pcl-ice` checkout. No commit, push, project-file, solution, DI registration or module-loader edits were performed by this continuation.

## Actual commands and results

`python3 scripts/branding/test_operations.py`

- Result: **14 passed, 0 failed**, exit 0, final run after recursive duplicate-property rejection. Earlier runs had 13 passed, 0 failed before the extra strict-parser case.
- Compiles all six real `PCL.Core/App/Branding/*.cs` sources and the persistent `PCL.Core.Test/Branding/IceOperationsTest.cs` test file with `.tools/dotnet/dotnet` and SDK `11.0.101` Roslyn, using the installed `net11.0` reference/runtime pack `11.0.1`.
- Uses the installed MSTest `4.5.3` assertion library; direct invocation of `[TestMethod]` methods includes awaiting async tests. The only source stub is `Basics.VersionName`, used for the user agent. This is an independent source-level test entry, not a build of `PCL.Core.Test.csproj` or the solution.
- The runner sets `DOTNET_ROOT=.tools/dotnet`, `DOTNET_CLI_HOME=.tools/dotnet-home`, `NUGET_PACKAGES=.tools/nuget`, resolving them to absolute paths.
- Compiler emitted CS1701 for MSTest's net9.0 reference versus the installed net11 runtime. No compiler errors; all assertions executed successfully.

Executed test methods:

1. `ReleaseSelectionShouldRequireExactFlavorRidRuntime`
2. `LatestReleaseShouldStayOnChannelAndTarget`
3. `ReleaseAssetsShouldRejectInvalidTargetsHashSizeAndUrl`
4. `ReleaseCatalogShouldRequireIdentityAndAllAssetFields`
5. `OperationsDocumentsShouldRejectDuplicatePropertiesAtAnyDepth`
6. `OperationsDocumentsShouldRejectExplicitNullNodes`
7. `AnnouncementShouldHideMissingFeaturesAndKeepUrlActions`
8. `AnnouncementShouldRejectUntypedMissingAndMalformedActions`
9. `AnnouncementShouldRequireIdentityAndLocalizedContent`
10. `AnnouncementFilteringAndReceiptsShouldRespectPackageAndRevision`
11. `DefaultEndpointsShouldStayOnForkAndOptionalServicesOff`
12. `CheckedInOperationsFixturesShouldValidate`
13. `CacheShouldFallBackOnlyToValidatedSameSourceAndPackage`
14. `InvalidReleaseUrlsShouldUseValidatedCacheRatherThanEscapeParsing`

`python3 scripts/branding/generate_icons.py --check`

- Result: exit 0. Three SVGs validated as pure vectors; PNG 512×512, macOS PNG 1024×1024; ICO has 10 verified 32-bit entries (16/20/24/32/40/48/64/96/128/256); ICNS has valid TOC and 11 PNG entries including Retina representations.
- Inspected `icon.png` visually: blue ice crystal/twin peak with a pale play triangle on a rounded dark-blue tile.

A temporary Roslyn syntax checker in `.tools/branding-tests/SyntaxCheck.cs` parsed Branding, Updates and the explicitly touched related UI/Core files with `LanguageVersion.Preview`:

`.tools/dotnet/dotnet .tools/branding-tests/SyntaxCheck.dll [28 source paths]`

- Result: **28 files, 0 syntax errors**, exit 0. This check is syntax-only and does not establish launcher/module type integration.

`git diff --check`

- Result: exit 0 at the time of this report. The checkout is shared and contains independent agents' existing changes.

## Corrections made in this continuation

- Required release schema/brand/repository/list and release/asset fields must be explicitly present in JSON. Full/Lite runtime pairing and supported RID spelling remain exact; null SHA/RID and malformed URLs now produce `JsonException` rather than unrelated exceptions.
- `SelectAsset` now validates the chosen asset again, including SHA-256, positive byte size and HTTPS URL; duplicate/no-match tuples fail.
- Announcement schema/identity/content/action fields are explicit; numeric and case-coerced action kinds are excluded, unknown members and recursively duplicated JSON properties remain excluded, explicit null nodes and invalid localized text fail predictably.
- Added reusable `IsAvailable` / `GetAvailableActions`. Both announcement entry points filter missing feature capabilities. The compatibility list compacts visible actions into available button slots; URL actions remain usable with no feature navigator.
- `EndpointCatalog.AnnouncementNamespace` adds source URL hash to brand/repository/flavor/RID receipt isolation; both announcement entry points now use it.
- Homepage cache now includes RID and the existing `CachePathFor` missing closing brace is repaired.
- Removed the hidden MirrorChyan acquisition button click handler; legacy update compatibility classes still inherit the sole Ice update source and contain no fallback URLs.
- By explicit parent assignment, replaced display names in Core platform/update errors, scaffolding Vendor, launch logs and generated launcher profile display name. Added Ice log filenames to the crash recognizer while retaining old CE filenames and content markers.

## Endpoint audit and limits

- Fresh `EndpointCatalog` uses `https://github.com/Vekzia/PCL-ICE` and fork Raw operations documents; default `TelemetryDsn=null`, `LinkServers=[]`, `LobbyReport=null`. Unit assertions cover these defaults and malformed DSNs.
- Source inspection shows `Config.System.Telemetry` defaults false; telemetry returns before provenance/network calls when no Ice DSN exists. `LobbyService.InitializeAsync` checks configured Ice link services before downloads/login. No references to `Secrets.TelemetryKey` or `Secrets.LinkServers` remain in runtime callers.
- CE update API/Minio/MirrorChyan network fallback literals were absent in audited Updates runtime code. Original About author/community/source and sponsorship links are intentionally retained. Minecraft/Microsoft/Modrinth/CurseForge and EasyTier/NAID vendor endpoints remain vendor services.
- Checked-in live release catalog remains intentionally empty; illustrative catalog hashes/sizes are examples, not real packages. SHA tests establish schema validation, not cryptographic verification of an actual published archive or in-app install path. Updates currently direct users to whole-package manual replacement.
- No full solution build, full launcher semantic build, Windows runtime/UI launch, actual login, release publication or endpoint deployment occurred in this continuation.
- Residual display-name handoff sent to parent: `PCL.Platform/Shared/FatalDialogServiceBase.cs` crash filename; `PCL.Launcher.Core/Install/McInstallPipeline.cs` marker help text; `PCL.Launcher.Core/LocalComp/LocalFileLoad.cs` access error; `PCL.Launcher/Views/Pages/Launch/PageLaunchRight.axaml.cs` homepage error. Parent assigned other launcher branding text to the English agent.
- CE credential encryption/HKDF constants and legacy log recognizers remain compatibility data, not display identity changes.
