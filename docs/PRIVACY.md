# Privacy and network services / 隐私与网络服务

PCL Ice Edition uses its own repository for optional announcements, homepage content, updates, help and issue links. Requests identify this distribution as `PCL-Ice-Edition` and do not claim to be the CE client. Operations caches are separated by repository, package flavor, RID and source.

Telemetry is off by default. Without an explicitly configured Ice Sentry DSN, telemetry performs no provenance request or report. A CE DSN, telemetry key or bundled CE service default is not inherited. Optional multiplayer reporting requires the user's telemetry setting and an explicitly configured Ice report endpoint, and report failure does not prevent a room from working.

Managed multiplayer services are shown as unconfigured until Ice roots are supplied. Natayark sign-in also requires its OAuth client configuration. Minecraft, Microsoft, Xbox, Mojang, Modrinth, CurseForge, Natayark and EasyTier official APIs remain separate third-party services with their own terms.

Credentials remain in the password-unlocked vault and are excluded from diagnostic exports. Keep the vault password separately from your portable folder. Windows, the login browser and third-party mods can create their own system records; portability covers launcher-managed data rather than all OS activity.

中文：默认关闭遥测；未配置 Ice 遥测端点和联机服务时明确显示未配置。Ice 不继承 CE 服务端点或令牌，官方游戏与第三方依赖使用各自接口。账号凭证由独立密码账号库保护；复制数据目录时妥善保管密码，分享日志前确认敏感值已移除。
