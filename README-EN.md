# PCL Ice Edition

<img src="PCL.Launcher/Assets/Images/icon.svg" width="96" height="96" alt="PCL Ice Edition ice crystal icon">

[简体中文](README.md) · [繁體中文](README-ZH_TW.md)

**PCL Ice Edition (Plain Craft Launcher Ice Edition)** is an independent third-party modification based on [PCL](https://github.com/Meloong-Git/PCL) and [PCL Community Edition](https://github.com/PCL-Community/PCL-CE). This fork is maintained at [Vekzia/PCL-ICE](https://github.com/Vekzia/PCL-ICE). Please report Ice issues to this fork.

Original PCL author: **龙腾猫跃 (LTCat)**. Thanks to the original author and PCL Community contributors. [Support the original author](https://ifdian.net/a/LTCat).

## Goals

- Portable Windows launcher data and a password-unlocked credential vault.
- Complete English UI, retaining Chinese and the existing language switcher.
- Independently usable offline profiles and advanced Minecraft AT / Microsoft AT / RT sign-in.
- Full and Lite packages: Full includes the .NET runtime; Lite uses an installed .NET 10 runtime. Managed Java and helper tools remain inside the portable folder.
- Newly drawn blue Ice graphics and fork-specific update, announcement, help and feedback sources.

This source tree is under development. These are the implementation goals; build reports distinguish completed automated checks from platform and real-account acceptance tests.

## Documentation

[Help and portability](docs/README.md) · [Translation](docs/TRANSLATING.md) · [Custom homepages](docs/HOMEPAGE.md) · [Privacy and network services](docs/PRIVACY.md) · [Operations](ops/README.md)

The first acceptance target is Windows x64 / ARM64. Linux and macOS sources and build compatibility are retained; cross-OS data migration and platform smoke tests are tracked separately.

Ice release catalogs select one exact flavor, RID and runtime type with a size and SHA-256 checksum. Upgrades use whole-package replacement while retaining `IceData`. The release entry is [this fork's Releases page](https://github.com/Vekzia/PCL-ICE/releases); no CE release fallback is used. An unpublished operations document or package is shown as unavailable, rather than substituted with another distribution.

## Licensing and attribution

- The custom PCL license and usage guide remain in [PCL.Launcher/LICENCE](PCL.Launcher/LICENCE) and [PCL.Launcher.Core/LICENCE](PCL.Launcher.Core/LICENCE).
- Other directories use [Apache License 2.0](LICENSE); third-party components retain their own licenses.
- Original author attribution, sponsorship links, copyright notices and contributor credits are retained. The Windows main color remains blue.

## Rebuilding the Ice icon

The blue crystal / twin-peak iceberg and play triangle are newly drawn vectors. `scripts/branding/generate_icons.py` regenerates SVG, PNG, ICO and ICNS assets with the existing native librsvg / Cairo libraries. `--check` verifies the resources using only the Python standard library.
