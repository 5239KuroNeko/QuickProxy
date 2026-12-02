# 第三方组件与许可声明

QuickProxy 便携包包含以下第三方组件。本文件随包分发，完整许可全文位于包内 `licenses/` 目录。

## .NET 10 运行时

- 组件：`Microsoft.NETCore.App` 与 `Microsoft.WindowsDesktop.App`（自包含发布，版本随本机已安装的最新 .NET 10 SDK 还原的运行时补丁而定）
- 版权：Copyright (c) .NET Foundation and Contributors
- 许可：Microsoft .NET Library License
- 包内文件：
  - `licenses/dotnet-LICENSE.txt`
  - `licenses/dotnet-ThirdPartyNotices.txt`

## WPF-UI 4.3.0

- 项目：https://github.com/lepoco/wpfui
- 版权：Copyright (c) 2021-2025 Leszek Pomianowski and WPF UI Contributors
- 许可：MIT License
- 包内文件：
  - `licenses/WPF-UI-LICENSE.md`
  - `licenses/WPF-UI-ThirdPartyNotices.txt`（WPF-UI 自身包含的第三方组件声明）

## 说明

- 上述二进制按原样随自包含发布输出分发，未做修改。
- QuickProxy 不包含或再分发任何用户配置、缓存、测试辅助程序或签名材料。
- 本文件由发布脚本复制到便携包；事实来源为仓库根目录 `THIRD-PARTY-NOTICES.md`。
