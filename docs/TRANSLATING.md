# Translation / 翻译

Launcher-owned UI strings use existing Avalonia language dictionaries in `PCL.Localization/Languages`. English (US), English (GB) and Simplified Chinese cover the Ice flows. Add semantic dotted keys, preserve format placeholders and use `Lang.Text` or `loc:Loc` instead of hardcoded user-facing sentences. Keep protocol values, resource IDs, author names and original license text stable.

Submit changes to [Vekzia/PCL-ICE pull requests](https://github.com/Vekzia/PCL-ICE/pulls), rather than the upstream CE translation service. The localization tests verify base-key coverage, duplicate keys and placeholder consistency. Check live language switching and layout with long English text.

中文：请在本 Fork 提交翻译。文案使用点分组键名并保留参数占位符；用户可见的新功能同步提供英文与中文，原作者署名、许可正文及协议字段保留原文。
