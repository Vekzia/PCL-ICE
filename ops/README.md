# Ice operations documents

PCL Ice Edition uses this fork's GitHub Raw files until an Ice-owned service root is configured. No files here are deployed by building or testing the launcher.

- `announcements/v1.json`: strict `schemaVersion: 1`, `brandId: "pcl-ice"`, exact `repository`, and `announcements`. Every title/body/button has `en-US` and `zh-CN` strings. Actions are typed `OpenUrl` (HTTPS) or `OpenFeature` (capability ID); they are never arbitrary custom event commands.
- `releases/v1.json`: the live catalog is intentionally empty before real packages exist. `releases/catalogue.example.json` documents the format with explicitly illustrative hashes and sizes. Never copy those placeholder hashes to a real catalog.
- `homepage/en-US.axaml` and `homepage/zh-CN.axaml`: optional built-in Ice homepage content, with matching `.axaml.ini` version files.

Release assets are selected by exactly one tuple `(flavor, rid, runtime)`. The allowed flavors are `full` and `lite`; runtime must respectively be `self-contained` or `framework-dependent`. A release requires an actual SHA-256, positive byte size, HTTPS URL, channel and monotonically increasing version code. Duplicate tuples and foreign brand/repository identities fail validation.

Caches include Ice brand, repository, flavor, RID and source-URL hash. Only validated documents from the same source are usable for up to seven days after a network failure. CE caches, MirrorChyan product identifiers and Minio fallback catalogs are ignored. Announcement receipts include the source-URL hash, flavor, RID, ID and revision. Required schema/identity, localized content and asset fields must be explicit; numeric action kinds, unknown or duplicate fields, explicit null nodes and invalid asset URLs are rejected. Missing feature capabilities are filtered from both announcement entry points while HTTPS URL actions remain visible.

Configuration is explicit: `PCL_ICE_REPOSITORY`, `PCL_ICE_OPS_ROOT`, `PCL_ICE_SENTRY_DSN`, `PCL_ICE_LINK_SERVERS` (pipe-separated HTTPS roots), and `PCL_ICE_LOBBY_REPORT`. Missing Ice telemetry or multiplayer services remain unconfigured. Vendor endpoints for Minecraft, Microsoft, Xbox, Modrinth, CurseForge, Natayark and EasyTier are separate from Ice operations.

## Local validation

Run `python3 scripts/branding/test_operations.py` from the repository. It uses the existing `.tools/dotnet/dotnet`, sets `DOTNET_ROOT`, `DOTNET_CLI_HOME` and `NUGET_PACKAGES` to the repository tool directories, and compiles the real Branding sources plus `PCL.Core.Test/Branding/IceOperationsTest.cs` into `.tools/branding-tests`. It does not build the solution or optional launcher modules. The sole launcher stub is the display version used by the HTTP user agent. MSTest assertions and the test methods are unchanged. Run `python3 scripts/branding/generate_icons.py --check` for vector/raster/icon-container validation.

公告、更新与主页使用本 Fork 的来源。发布前保持空更新清单；新公告必须有中英文、唯一 ID 和修订号。功能动作由宿主提供能力接口，未安装的功能不显示有效按钮。请在真实发布时生成准确大小与哈希，保留原作者署名、赞助与许可。
