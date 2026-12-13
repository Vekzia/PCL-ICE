# Custom homepages / 自定义主页

PCL Ice Edition keeps the existing Avalonia AXAML homepage support and the compatibility renderer for older WPF-style content. Prefer AXAML with stock controls and localized content. Files inside the managed launcher data directory travel with the portable folder.

The built-in Ice preset resolves to `ops/homepage/en-US.axaml` or `ops/homepage/zh-CN.axaml`. Its version marker is the corresponding `.axaml.ini` file. Each source has an Ice/flavor/source-hash cache; cached CE announcement pages are not reused. User-provided third-party homepage URLs remain explicit user configuration.

Remote launcher announcements use the separate typed JSON announcement schema; do not put arbitrary command strings in an announcement. `OpenUrl` accepts HTTPS links and `OpenFeature` resolves only installed host capabilities.

中文：建议使用 AXAML。内置 Ice 主页按语言选择本 Fork 的静态文件，与 CE 主页缓存隔离；用户指定的第三方主页保持显式来源。公告按钮采用 typed JSON 动作而非任意命令。
