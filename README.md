<p align="center">
  <img src="src/QuickProxy.App/Assets/quickproxy-enabled.png" alt="QuickProxy" width="96" height="96" />
</p>

<h1 align="center">QuickProxy</h1>

<p align="center">
  <a href="LICENSE.txt"><img src="https://img.shields.io/badge/license-MIT-yellow.svg" alt="License: MIT" /></a>
  <a href="https://github.com/5239KuroNeko/QuickProxy/releases"><img src="https://img.shields.io/badge/platform-Windows%20x64-0078D4?logo=windows&logoColor=white" alt="Platform" /></a>
  <a href="https://dotnet.microsoft.com/"><img src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white" alt=".NET" /></a>
  <a href="https://github.com/5239KuroNeko/QuickProxy/releases/latest"><img src="https://img.shields.io/github/v/release/5239KuroNeko/QuickProxy?include_prereleases&label=release" alt="Release" /></a>
  <a href="https://github.com/5239KuroNeko/QuickProxy/releases"><img src="https://img.shields.io/github/downloads/5239KuroNeko/QuickProxy/total?label=downloads" alt="Downloads" /></a>
</p>

<p align="center">
  <a href="README.md">中文</a> · <a href="README.en.md">English</a> · <a href="README.ja.md">日本語</a>
</p>

Windows 托盘小工具：一键开关**当前用户**的系统 HTTP 代理，复制带代理环境的终端命令，并按配置启动常用软件。

它**不提供**代理服务，也不劫持全局流量——只帮你切换系统代理、给进程注入环境变量。

## 下载

到 [Releases](https://github.com/5239KuroNeko/QuickProxy/releases) 按需要选择：

| 包 | 说明 |
| --- | --- |
| **绿色版** `QuickProxy-*-win-x64-portable.zip` / `QuickProxy.App.exe` | 解压或拷贝到任意**可写**目录即可运行 |
| **Setup.exe** `QuickProxy-Setup-*.exe` | 安装到 `%LOCALAPPDATA%\Programs\QuickProxy`（无需管理员） |
| **MSI** `QuickProxy-*-x64.msi` | 同上，适合批量 / 企业部署 |

自包含 win-x64，无需预装 .NET。

## 快速开始

1. 下载绿色版或安装版并启动
2. 程序常驻**通知区域**（托盘）
3. 打开设置，填写 HTTP 代理地址并保存

启动约定：

- **单实例**：再次启动只会唤起已有实例
- 启动时只**读取**系统代理状态，**不会自动打开**代理
- 关掉设置窗口只是隐藏；要结束进程请用托盘菜单「退出」

## 托盘

- **左键单击**：开关系统代理
- **右键菜单**：
  - 查看 / 切换系统代理真实状态与地址
  - 复制代理环境变量命令（PowerShell / CMD / Git Bash）
  - 打开带代理环境的终端
  - 启动已配置的常用软件（可带程序自身图标；可选追加 `--proxy-server`）
  - 设置 / 开机自启 / 退出

复制的命令只作用于**当前终端及其子进程**，不会改用户或系统环境变量。

## 设置一览

- **概览**：系统代理状态、已保存配置、快速启动与终端入口
- **代理与直连**：编辑 HTTP 代理地址、直连列表；可检测地址是否可达
- **常用软件**：管理启动列表；可为条目创建桌面 / 开始菜单快捷方式（名称带 `(quickproxy)`，经 QuickProxy 注入代理环境）
- **启动与外观**：开机自启、启动延迟、主题与界面语言（中 / 英 / 日）

系统里当前的代理地址若与已保存配置不一致，切换时会单独询问采用哪一个。

### Chromium 系 Agent / 桌面客户端

ChatGPT 桌面版、Antigravity 等基于 Chromium 的 Agent / 客户端，往往**不走**系统代理环境变量，需要启动参数里的 `--proxy-server`。

在「常用软件」里为对应条目勾选 **启动时追加 --proxy-server** 即可：从 QuickProxy（托盘、快捷面板或 `(quickproxy)` 快捷方式）启动时，会按当前保存的代理地址自动追加该参数，无需改系统全局设置，也不改你手写的启动参数文本。

普通只认 `HTTP_PROXY` / `HTTPS_PROXY` 的程序一般不用勾这项。

## 配置文件

`quickproxy.json` 与 `QuickProxy.App.exe` **同一目录**。

请放在当前用户可写的位置（绿色版勿丢进 `Program Files` 等只读目录）。保存失败会明确提示，不会悄悄改存到别处。

## 系统代理行为

- 只改当前用户 Internet Settings 的手动代理（`ProxyEnable` / `ProxyServer`），**不需要管理员权限**
- 不改 `ProxyOverride`、WinHTTP、PAC
- **正常退出会关闭系统代理并保留地址**；被强杀或崩溃时无法保证清理

## 从源码构建

要求：Windows x64、.NET SDK（见 `global.json`）、PowerShell 7。

```powershell
# 测试
dotnet test QuickProxy.sln -c Release

# 绿色单文件 → artifacts/singlefile/
pwsh -NoProfile -File scripts/publish-singlefile.ps1

# Setup.exe + MSI（需本机已装 Inno Setup、WiX CLI）
pwsh -NoProfile -File scripts/publish-installers.ps1
```

`artifacts/` 已加入 `.gitignore`；对外分发请用 GitHub Releases。

## 许可

MIT。运行时含自包含 .NET 与 [WPF-UI](https://github.com/lepoco/wpfui)。详见 `THIRD-PARTY-NOTICES.md`。
