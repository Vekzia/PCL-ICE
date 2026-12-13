# PCL Ice Edition help / 使用说明

PCL Ice Edition is an independent third-party modification of PCL and PCL Community Edition. Original PCL author: **LTCat / 龙腾猫跃** — [support the original author](https://ifdian.net/a/LTCat).

- Full packages include .NET; Lite packages require an installed .NET 10 runtime. Both use the same portable data format.
- Copy the complete launcher folder, including `IceData`, to move managed settings, instances, resources and credentials. A password-unlocked vault protects credentials independently of the Windows user or computer. Old machine-protected accounts must first be migrated on their original computer.
- Copy external instances and Java installations through the migration/import flow before treating them as portable. An external reference remains an external dependency.
- Advanced sign-in distinguishes Minecraft AT, Microsoft AT and Microsoft RT. An AT-only session expires; RT sessions refresh using their corresponding OAuth Client ID.
- Replace the application package while retaining `IceData` to upgrade. Use the exact flavor and RID listed in the Ice release catalog.
- [Report Ice issues](https://github.com/Vekzia/PCL-ICE/issues). Please identify package flavor, RID and version, and attach diagnostics with credentials removed.

中文：Full 内置 .NET，Lite 使用系统 .NET 10。搬迁时复制完整启动器目录并保留 IceData，账号库用独立密码解锁。外部实例和 Java 先导入便携目录；旧账号的机器绑定加密在原电脑上迁移。AT 过期后重新导入，RT 按对应客户端刷新。更新请匹配 Full/Lite 和系统架构。

Development status and actual platform checks are recorded with each build; this document describes the intended user-facing flows and does not claim unrun tests.
