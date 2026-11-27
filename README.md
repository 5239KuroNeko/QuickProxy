# QuickProxy

Windows 托盘小工具：一键切换当前用户的系统 HTTP 代理、复制带代理环境变量的终端命令、按配置启动常用软件。  
它**不提供**代理服务，也不接管全局流量。

## 下载

在 [Releases](https://github.com/5239KuroNeko/QuickProxy/releases) 下载自包含单文件 **`QuickProxy.App.exe`**，拷到任意可写目录即可运行。

## 配置文件在哪

`quickproxy.json` 与 `QuickProxy.App.exe` **同一目录**。

请把程序放在**当前用户可写**的目录（不要放进 `Program Files` 等只读位置）。保存失败时会提示，不会偷偷改存到别处。

## 快速开始

1. 从 Release 下载 `QuickProxy.App.exe`
2. 放到任意可写文件夹并双击启动
3. 程序常驻通知区域；配置首次保存后出现在同目录的 `quickproxy.json`

启动行为：

- **单实例**：重复启动只唤起已运行实例
- 启动只**读取**系统代理状态，**不会自动启用**代理
- 关闭设置窗口只隐藏窗口；退出请用托盘菜单「退出」

## 托盘功能

- **左键**：切换系统代理开/关
- **右键**：
  - 启用/关闭系统代理（显示真实状态与地址）
  - 复制代理环境变量命令（PowerShell / CMD / Git Bash）
  - 启动 CMD（带代理环境）
  - 常用软件（可显示软件自身图标；可选启动时追加 `--proxy-server`）
  - 设置 / 开机自启 / 退出

复制的命令只影响**当前终端及其子进程**，不改用户/系统环境变量。

## 系统代理

- 只改当前用户 Internet Settings 的手动代理（`ProxyEnable` / `ProxyServer`），无需管理员权限
- 不改 `ProxyOverride`、WinHTTP、PAC
- **正常退出会关闭系统代理并保留地址**；强杀/崩溃无法保证清理

## 从源码构建

要求：Windows x64、.NET SDK（见 `global.json`）、PowerShell 7。

```powershell
# 测试
dotnet test QuickProxy.sln -c Release

# 单文件 exe → artifacts/singlefile/
pwsh -NoProfile -File scripts/publish-singlefile.ps1
```

`artifacts/` 已被 `.gitignore` 忽略；正式分发请用 GitHub Releases（仅上传单文件 exe）。

## 许可与第三方

MIT。运行时含自包含 .NET 与 [WPF-UI](https://github.com/lepoco/wpfui)。详见 `THIRD-PARTY-NOTICES.md`。
