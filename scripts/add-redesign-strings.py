#!/usr/bin/env python3
"""Adds the redesigned UI strings to all three RESX files and extends the
generated Resources.Designer.cs partial class.

Run from the repository root:  python scripts/add-redesign-strings.py

Why a script instead of hand-editing: the localization tests assert that the
three RESX files expose the SAME key set and that every non-proper-noun English
and Japanese value differs from Chinese. Writing the triples in one table here
makes that invariant checkable at a glance and impossible to half-apply.
"""

from __future__ import annotations

import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PROPS = ROOT / "src" / "QuickProxy.App" / "Properties"

# key: (zh-CN, en, ja)
STRINGS: dict[str, tuple[str, str, str]] = {
    # -------------------------------------------------------------- shared --
    "ProxyEmptyAddressValue": ("（未设置）", "(not set)", "（未設定）"),
    "ProxyModeManualValue": ("手动 HTTP", "Manual HTTP", "手動 HTTP"),
    "ProxyModeUnknownValue": ("未知", "Unknown", "不明"),
    "OverviewBypassLabel": ("直连例外", "Bypass", "バイパス"),
    "StartupDelayHint": (
        "允许 0 到 300 秒。超出范围的值不会被保存。",
        "Allowed range is 0 to 300 seconds. Out-of-range values are not saved.",
        "0 から 300 秒の範囲で指定します。範囲外の値は保存されません。",
    ),
    "StartupDelayInvalid": (
        "启动延迟需为 0 到 300 之间的整数。",
        "The startup delay must be a whole number between 0 and 300.",
        "起動の遅延は 0 から 300 までの整数で指定してください。",
    ),
    "ToggleRetryUnknownAction": ("重试读取", "Retry", "再試行"),
    "NavUnsavedTitle": ("有未保存的更改", "Unsaved changes", "未保存の変更"),
    "NavUnsavedBody": ("当前页有未保存的更改。切换页面前请先决定如何处理。", "The current page has unsaved changes. Decide what to do before switching.", "現在のページに未保存の変更があります。切り替える前に選択してください。"),
    "NavUnsavedSave": ("保存", "Save", "保存"),
    "NavUnsavedDiscard": ("放弃更改", "Discard changes", "変更を破棄"),
    # Compact quick-launch rows reuse the same monogram as the settings list.
    "AppInitialFallback": ("•", "•", "•"),
    # ---------------------------------------------------------------- shell --
    "ShellBrandSubtitle": ("系统代理控制台", "System proxy console", "システムプロキシコンソール"),
    "ShellWorkspaceLabel": ("工作区", "Workspace", "ワークスペース"),
    "ShellRunning": ("QuickProxy 正在运行", "QuickProxy is running", "QuickProxy は実行中です"),
    "ShellFooterHint": (
        "托盘工具 · 配置保存在程序目录",
        "Tray utility · configuration lives next to the executable",
        "トレイツール · 設定はプログラムと同じフォルダーに保存されます",
    ),
    "NavOverview": ("概览", "Overview", "概要"),
    "NavProxy": ("代理与直连", "Proxy & bypass", "プロキシとバイパス"),
    "NavApplications": ("常用软件", "Applications", "よく使うアプリ"),
    "NavStartup": ("启动与外观", "Startup & look", "起動と外観"),
    "NavHelp": ("帮助与限制", "Help & limits", "ヘルプと制限"),
    # ------------------------------------------------------- page headings --
    "OverviewTitle": ("概览", "Overview", "概要"),
    "OverviewSubtitle": (
        "确认当前代理状态，启动已经配置好的工具。",
        "Confirm the current proxy state and launch the tools you configured.",
        "現在のプロキシ状態を確認し、設定済みのツールを起動します。",
    ),
    "ProxyPageTitle": ("代理与直连", "Proxy & bypass", "プロキシとバイパス"),
    "ProxyPageSubtitle": (
        "设置保存给终端命令和启动软件使用的代理地址与绕过范围。",
        "Set the proxy address and bypass ranges that terminal commands and launched applications use.",
        "ターミナルコマンドと起動するアプリが使うプロキシアドレスとバイパス範囲を設定します。",
    ),
    "ApplicationsPageTitle": ("常用软件", "Applications", "よく使うアプリ"),
    "ApplicationsPageSubtitle": (
        "管理从 QuickProxy 启动时要注入代理环境的程序。",
        "Manage the programs that receive the proxy environment when QuickProxy launches them.",
        "QuickProxy から起動するときにプロキシ環境を渡すプログラムを管理します。",
    ),
    "StartupPageTitle": ("启动与外观", "Startup & look", "起動と外観"),
    "StartupPageSubtitle": (
        "控制登录 Windows 后何时启动 QuickProxy，以及界面使用哪种主题和语言。",
        "Control when QuickProxy starts after you sign in, and which theme and language the interface uses.",
        "Windows へのサインイン後に QuickProxy をいつ起動するか、テーマと言語を設定します。",
    ),
    "HelpPageTitle": ("帮助与限制", "Help & limits", "ヘルプと制限"),
    "HelpPageSubtitle": (
        "了解 QuickProxy 管理哪些设置，以及哪些情况仍需要你手动处理。",
        "Learn which settings QuickProxy manages, and which situations you still handle yourself.",
        "QuickProxy が管理する設定と、ご自身で対応が必要な状況を説明します。",
    ),
    "PageEyebrowOverview": ("QUICKPROXY", "QUICKPROXY", "QUICKPROXY"),
    "PageEyebrowConfig": ("配置", "Configuration", "設定"),
    "PageEyebrowPreferences": ("偏好", "Preferences", "環境設定"),
    "PageEyebrowHelp": ("说明", "Reference", "説明"),
    # ------------------------------------------------------ overview page --
    "OverviewStatusLabel": ("系统代理", "System proxy", "システムプロキシ"),
    "OverviewBadgeHealthy": ("运行正常", "Running", "正常に動作中"),
    "OverviewBadgeClosed": ("未开启", "Off", "停止中"),
    "OverviewBadgeUnknown": ("状态未知", "Unknown", "状態不明"),
    "OverviewProxyModeLabel": ("代理模式", "Proxy mode", "プロキシ方式"),
    "OverviewProxyModeManual": ("手动 HTTP", "Manual HTTP", "手動 HTTP"),
    "OverviewAutoConfigLabel": ("自动配置", "Auto config", "自動構成"),
    "OverviewAutoConfigDetected": ("已检测到", "Detected", "検出済み"),
    "OverviewAutoConfigNotDetected": ("未检测到", "Not detected", "未検出"),
    "OverviewSavedConfigTitle": ("保存的配置", "Saved configuration", "保存された設定"),
    "OverviewEditButton": ("编辑", "Edit", "編集"),
    "OverviewProxyAddressLabel": ("HTTP 代理地址", "HTTP proxy address", "HTTP プロキシアドレス"),
    "OverviewSavedAddressHint": (
        "系统代理和启动软件使用同一个保存地址。",
        "The system proxy and launched applications share this saved address.",
        "システムプロキシと起動するアプリは、この保存済みアドレスを共有します。",
    ),
    "OverviewNoProxyTitle": ("直连例外", "Bypass exceptions", "バイパス例外"),
    "OverviewNoProxyHint": (
        "这些目标不会通过已保存的 HTTP 代理。",
        "These targets never use the saved HTTP proxy.",
        "これらの宛先は保存済み HTTP プロキシを使用しません。",
    ),
    "OverviewNoProxyCountFormat": ("{0} 项", "{0} entries", "{0} 件"),
    "OverviewQuickLaunchTitle": ("快速启动", "Quick launch", "クイック起動"),
    "OverviewManageApplicationsButton": ("管理软件", "Manage", "管理"),
    "OverviewLaunchButton": ("启动", "Launch", "起動"),
    "OverviewLaunchInjectionHint": (
        "启动时注入 HTTP_PROXY / HTTPS_PROXY / NO_PROXY",
        "Injects HTTP_PROXY / HTTPS_PROXY / NO_PROXY on launch",
        "起動時に HTTP_PROXY / HTTPS_PROXY / NO_PROXY を設定します",
    ),
    "OverviewAddApplicationButton": ("添加常用软件", "Add an application", "アプリを追加"),
    "OverviewNoApplicationsHint": (
        "还没有配置常用软件。添加后可以从这里和托盘面板直接启动。",
        "No applications configured yet. Add one to launch it from here and from the tray panel.",
        "アプリがまだ設定されていません。追加すると、ここやトレイパネルから起動できます。",
    ),
    "OverviewCommandsTitle": ("代理命令", "Proxy commands", "プロキシコマンド"),
    "OverviewCommandHint": (
        "命令只影响粘贴它的终端及新启动进程，不修改全局环境变量。",
        "A command only affects the terminal you paste it into and processes it starts; global environment variables are left alone.",
        "コマンドは貼り付けたターミナルとそこから起動するプロセスにだけ作用し、全体の環境変数は変更しません。",
    ),
    "OverviewAddressMismatchHint": (
        "系统代理的实际地址与保存地址不同。",
        "The system proxy address differs from the saved one.",
        "システムプロキシの実際のアドレスが保存されたアドレスと異なります。",
    ),
    "OverviewGoToProxyButton": ("选择要使用的地址", "Choose an address", "使用するアドレスを選択"),
    # --------------------------------------------------------- proxy page --
    "ProxyConnectionSectionTitle": ("连接参数", "Connection settings", "接続設定"),
    "ProxyConnectionSectionDescription": (
        "保存后会用于复制命令与启动软件，不会在这里自动切换系统代理。",
        "Saved values are used for copied commands and launched applications; the system proxy is never switched from here.",
        "保存した値はコマンドのコピーとアプリ起動に使われ、ここでシステムプロキシが切り替わることはありません。",
    ),
    "ProxyRequiredBadge": ("必填", "Required", "必須"),
    "ProxyAddressValidFormat": ("格式有效", "Valid format", "形式は有効"),
    "ProxyAddressInvalidFormat": ("格式无效", "Invalid format", "形式が無効"),
    "ProxyNoProxySectionTitle": ("直连地址", "Bypass addresses", "バイパスアドレス"),
    "ProxyNoProxyHint": (
        "命中这些主机时不注入代理环境变量。空白会被忽略，重复项会自动合并。",
        "Proxy variables are not injected for these hosts. Blank entries are ignored and duplicates are merged.",
        "これらのホストではプロキシ環境変数を設定しません。空欄は無視され、重複はまとめられます。",
    ),
    "ProxyAddAddressButton": ("添加地址", "Add address", "アドレスを追加"),
    "ProxyAddAddressPlaceholder": ("host 或 IP", "host or IP", "ホストまたは IP"),
    "ProxyRemoveAddressTooltip": ("移除这个直连地址", "Remove this bypass address", "このバイパスアドレスを削除"),
    "ProxyNoProxyEmpty": (
        "尚未添加直连地址。所有目标都会走代理。",
        "No bypass addresses yet. Every target goes through the proxy.",
        "バイパスアドレスがありません。すべての宛先がプロキシを経由します。",
    ),
    "ProxySystemCurrentTitle": ("系统当前", "Currently active", "現在のシステム状態"),
    "ProxySystemCurrentSubtitle": (
        "来自最近一次实际读取",
        "From the most recent actual read",
        "直近の実測値に基づきます",
    ),
    "ProxyRefreshButton": ("刷新", "Refresh", "更新"),
    "ProxyImpactTitle": ("影响范围", "Scope", "影響範囲"),
    "ProxyImpactSubtitle": (
        "保存配置前请确认这些边界",
        "Confirm these boundaries before saving",
        "保存前にこれらの境界を確認してください",
    ),
    "ProxyImpactTerminal": (
        "终端命令只修改当前粘贴命令的终端及其子进程。",
        "A terminal command only changes the terminal you pasted it into and its child processes.",
        "ターミナルコマンドは貼り付けたターミナルとその子プロセスだけを変更します。",
    ),
    "ProxyImpactLaunch": (
        "启动软件只注入 HTTP_PROXY、HTTPS_PROXY 和 NO_PROXY。",
        "Launched applications only receive HTTP_PROXY, HTTPS_PROXY and NO_PROXY.",
        "起動するアプリには HTTP_PROXY、HTTPS_PROXY、NO_PROXY だけを設定します。",
    ),
    "ProxyImpactNotManaged": (
        "不管理 PAC、自动检测、WinHTTP 或按连接设置的代理。",
        "PAC, auto-detection, WinHTTP and per-connection proxies are not managed.",
        "PAC、自動検出、WinHTTP、接続ごとのプロキシは管理しません。",
    ),
    "ProxyMismatchHint": (
        "系统代理的实际地址可能与这里保存的地址不同。出现差异时，QuickProxy 会单独询问采用哪一个。",
        "The active system address can differ from the one saved here. When that happens QuickProxy asks which one to use.",
        "実際のシステムアドレスはここに保存したものと異なる場合があります。その際は QuickProxy がどちらを使うか確認します。",
    ),
    # ------------------------------------------------------- startup page --
    "StartupSectionTitle": ("启动", "Startup", "起動"),
    "StartupSectionDescription": (
        "只影响 QuickProxy 自身的启动时机，不自动开启系统代理。",
        "Only affects when QuickProxy itself starts; the system proxy is never enabled automatically.",
        "QuickProxy 自体の起動タイミングだけに影響し、システムプロキシは自動では有効になりません。",
    ),
    "StartupAutoStartTitle": ("登录 Windows 后自动启动", "Start automatically after sign-in", "サインイン後に自動起動"),
    "StartupAutoStartDescription": (
        "在通知区域常驻，不在启动时写入系统代理。",
        "Stays in the notification area and never writes the system proxy at startup.",
        "通知領域に常駐し、起動時にシステムプロキシを書き込みません。",
    ),
    "StartupDelayTitle": ("启动延迟", "Startup delay", "起動の遅延"),
    "StartupDelayDescription": (
        "给系统托盘和登录项留出初始化时间。",
        "Gives the tray and sign-in items time to initialize.",
        "タスクトレイとサインイン項目の初期化時間を確保します。",
    ),
    "StartupDelayUnit": ("秒", "seconds", "秒"),
    "ThemeSectionTitle": ("窗口主题", "Window theme", "ウィンドウテーマ"),
    "ThemeSectionDescription": (
        "选“跟随系统”时按当前 Windows 应用主题决定，不会随系统后续切换而实时跟随。",
        "Choosing follow-system resolves the current Windows app theme once; it does not track later system changes live.",
        "「システムに合わせる」は現在の Windows アプリテーマを一度だけ適用し、以降の変更には追従しません。",
    ),
    "ThemeCardSystem": ("跟随系统", "Follow system", "システムに合わせる"),
    "ThemeCardLight": ("浅色", "Light", "ライト"),
    "ThemeCardDark": ("深色", "Dark", "ダーク"),
    "LanguageSectionTitle": ("界面语言", "Interface language", "表示言語"),
    "LanguageSectionDescription": (
        "语言资源随便携包一起提供。",
        "Language resources ship with the portable package.",
        "言語リソースはポータブル版に同梱されています。",
    ),
    "LanguageDisplayLabel": ("显示语言", "Display language", "表示言語"),
    "LanguageCurrentLabel": ("当前选择", "Current choice", "現在の選択"),
    "LanguageRestartNotice": (
        "更改语言并保存后，需要重启 QuickProxy 才会生效。",
        "Changing the language takes effect only after QuickProxy restarts.",
        "言語の変更は QuickProxy を再起動した後に反映されます。",
    ),
    "StartupSummaryTitle": ("当前设置", "Current settings", "現在の設定"),
    "StartupSummaryDescription": (
        "保存后立即应用，语言除外",
        "Applied as soon as you save, except the language",
        "言語を除き、保存するとすぐに反映されます",
    ),
    "StartupSummaryAutoStart": ("自动启动", "Auto start", "自動起動"),
    "StartupSummaryDelay": ("启动等待", "Startup wait", "起動待ち"),
    "StartupSummaryTheme": ("窗口主题", "Window theme", "ウィンドウテーマ"),
    "StartupSummaryLanguage": ("界面语言", "Interface language", "表示言語"),
    "StartupSummaryOn": ("已开启", "On", "オン"),
    "StartupSummaryOff": ("已关闭", "Off", "オフ"),
    "StartupCloseHint": (
        "关闭设置窗口只会隐藏它。需要终止 QuickProxy 时，请使用托盘菜单中的“退出”。",
        "Closing settings only hides the window. To end QuickProxy, use Exit in the tray menu.",
        "設定ウィンドウを閉じても非表示になるだけです。QuickProxy を終了するにはトレイメニューの「終了」を使います。",
    ),
    # ---------------------------------------------------------- apps page --
    "ApplicationsAddButton": ("添加软件", "Add application", "アプリを追加"),
    "ApplicationsListTitle": ("已配置的软件", "Configured applications", "設定済みのアプリ"),
    "ApplicationsCountFormat": ("{0} 个", "{0}", "{0} 件"),
    "ApplicationsEmptyList": (
        "还没有配置软件。点击“添加软件”开始。",
        "No applications configured yet. Choose Add application to begin.",
        "アプリがまだ設定されていません。「アプリを追加」から始めてください。",
    ),
    "ApplicationsAddAnotherTitle": ("添加另一个程序", "Add another program", "別のプログラムを追加"),
    "ApplicationsAddAnotherHint": ("仅支持可直接启动的 .exe 文件", "Only direct .exe files are supported", "直接起動できる .exe のみ対応"),
    "ApplicationsDetailSubtitle": ("编辑启动方式和代理环境", "Edit how it starts and which proxy environment it gets", "起動方法とプロキシ環境を編集します"),
    "ApplicationsStatusConfigured": ("已配置", "Configured", "設定済み"),
    "ApplicationsStatusNeedsCheck": ("需检查", "Check", "要確認"),
    "ApplicationsExecutableHint": (
        "启动器会直接执行该文件，不经过命令解释器。",
        "The launcher executes this file directly, without a command interpreter.",
        "ランチャーはコマンドインタープリターを介さず、このファイルを直接実行します。",
    ),
    "ApplicationsVerifyPathButton": ("验证路径", "Verify path", "パスを確認"),
    "ApplicationsVerifyOk": (
        "路径有效，可以启动。",
        "The path is valid and the application can be launched.",
        "パスは有効で、起動できます。",
    ),
    "ApplicationsVerifyMissing": (
        "找不到这个可执行文件，请重新选择路径。",
        "This executable was not found. Choose the path again.",
        "この実行ファイルが見つかりません。パスを選び直してください。",
    ),
    "ApplicationsRemoveButton": ("移除", "Remove", "削除"),
    "ApplicationsRemoveConfirmTitle": ("移除常用软件", "Remove application", "アプリを削除"),
    "ApplicationsRemoveConfirmBody": (
        "确定要移除“{0}”吗？保存配置后才会生效。",
        "Remove \u201c{0}\u201d? This takes effect after you save.",
        "「{0}」を削除しますか？保存すると反映されます。",
    ),
    "ApplicationsWorkingDirectoryPlaceholder": (
        "默认使用程序所在目录",
        "Defaults to the program folder",
        "既定ではプログラムのフォルダーを使用します",
    ),
    "ApplicationsArgumentsPlaceholder": (
        "可选，按原始 Windows 参数传入",
        "Optional, passed through as raw Windows arguments",
        "任意。Windows の生の引数として渡されます",
    ),
    "BrowseExecutableButton": ("浏览", "Browse", "参照"),
    "BrowseDirectoryButton": ("浏览", "Browse", "参照"),
    # ---------------------------------------------------------- save bar --
    "SaveBarDirty": ("有未保存的更改", "Unsaved changes", "未保存の変更があります"),
    "SaveBarRevertButton": ("撤销更改", "Revert", "変更を元に戻す"),
    "SaveBarSaving": ("正在保存配置…", "Saving…", "設定を保存しています…"),
    "SaveBarSaved": ("配置已保存", "Configuration saved", "設定を保存しました"),
    "SaveBarSaveButton": ("保存配置", "Save configuration", "設定を保存"),
    "SaveBarDiscardTitle": ("放弃未保存的更改？", "Discard unsaved changes?", "未保存の変更を破棄しますか？"),
    "SaveBarDiscardBody": (
        "当前页面有尚未保存的修改。可以保存后关闭，或放弃更改。",
        "This page has changes that are not saved yet. Save them, or discard them.",
        "このページには未保存の変更があります。保存するか、破棄してください。",
    ),
    "SaveBarDiscardSaveAndClose": ("保存并关闭", "Save and close", "保存して閉じる"),
    "SaveBarDiscardChanges": ("放弃更改", "Discard changes", "変更を破棄"),
    # ---------------------------------------------------------- help page --
    "HelpBannerTitle": ("QuickProxy 只管理手动 HTTP 代理状态", "QuickProxy manages manual HTTP proxy state only", "QuickProxy は手動 HTTP プロキシの状態だけを管理します"),
    "HelpBannerBody": (
        "开启系统代理不代表所有流量都会经过它。请结合 PAC、WinHTTP 和已运行进程的实际情况判断。",
        "Enabling the system proxy does not route every request through it. Consider PAC, WinHTTP and already-running processes.",
        "システムプロキシを有効にしても、すべての通信がそこを通るわけではありません。PAC、WinHTTP、実行中のプロセスも考慮してください。",
    ),
    "HelpLimitsTitle": ("已知限制", "Known limits", "既知の制限"),
    "HelpLimitsDescription": (
        "这些说明只保留必要结论，点击问题可展开完整内容。",
        "Only the essential conclusions appear here; expand a question for the full explanation.",
        "ここには要点だけを示します。質問を展開すると詳しい説明が表示されます。",
    ),
    "HelpLimitManualTitle": ("手动代理范围", "Manual proxy scope", "手動プロキシの範囲"),
    "HelpLimitManualBody": (
        "不管理 PAC、自动检测、WinHTTP 或按连接代理。",
        "PAC, auto-detection, WinHTTP and per-connection proxies are not managed.",
        "PAC、自動検出、WinHTTP、接続ごとのプロキシは管理しません。",
    ),
    "HelpLimitTerminalTitle": ("终端环境", "Terminal environment", "ターミナル環境"),
    "HelpLimitTerminalBody": (
        "只影响当前粘贴命令的终端及其子进程。",
        "Only the terminal you pasted into and its child processes are affected.",
        "貼り付けたターミナルとその子プロセスだけに作用します。",
    ),
    "HelpLimitRunningTitle": ("已运行软件", "Running applications", "実行中のアプリ"),
    "HelpLimitRunningBody": (
        "单实例程序可能复用旧进程，忽略新注入的环境变量。",
        "Single-instance programs can reuse an existing process and ignore newly injected variables.",
        "単一インスタンスのプログラムは既存プロセスを再利用し、新しく設定した環境変数を無視することがあります。",
    ),
    "HelpLimitExitTitle": ("退出与清理", "Exit and cleanup", "終了と後片付け"),
    "HelpLimitExitBody": (
        "正常退出会验证关闭代理；强杀、崩溃和断电无法保证清理。",
        "A normal exit verifies the proxy is off; a force-kill, crash or power loss cannot be cleaned up.",
        "通常の終了ではプロキシが無効になったことを確認しますが、強制終了・クラッシュ・停電では保証できません。",
    ),
    "HelpFaqTitle": ("常见问题", "Common questions", "よくある質問"),
    "HelpFaqDescription": ("高频问题的完整解释", "Full explanations for the frequent questions", "よくある質問の詳しい説明"),
    "HelpFaqTrafficTitle": ("为什么开启系统代理后仍有流量不经过它？", "Why does some traffic still bypass the system proxy?", "システムプロキシを有効にしても一部の通信が経由しないのはなぜですか？"),
    "HelpFaqEnvironmentTitle": ("环境变量命令会修改全局环境吗？", "Do the environment commands change global settings?", "環境変数コマンドはグローバル設定を変更しますか？"),
    "HelpFaqRunningTitle": ("启动的软件为什么会忽略代理设置？", "Why does a launched application ignore the proxy settings?", "起動したアプリがプロキシ設定を無視するのはなぜですか？"),
    "HelpFaqExitTitle": ("退出 QuickProxy 时会做什么？", "What happens when QuickProxy exits?", "QuickProxy の終了時には何が行われますか？"),
    "HelpFaqSingleTitle": ("重复启动 QuickProxy 会发生什么？", "What happens if I start QuickProxy twice?", "QuickProxy を二重に起動するとどうなりますか？"),
    "HelpConfigTitle": ("配置文件", "Configuration file", "設定ファイル"),
    "HelpConfigDescription": ("与程序一起便携保存，不写入其他位置", "Stored portably beside the executable, nowhere else", "実行ファイルと同じ場所にポータブルに保存され、他の場所には書き込みません"),
    "HelpConfigPathLabel": ("路径", "Path", "パス"),
    "HelpConfigBackupLabel": ("备份文件", "Backup file", "バックアップ"),
    "HelpConfigWriteLabel": ("保存方式", "Write method", "書き込み方法"),
    "HelpConfigWriteValue": ("临时文件 + 原子替换", "Temporary file plus atomic replace", "一時ファイルとアトミック置換"),
    "HelpConfigSensitiveLabel": ("敏感信息", "Secrets", "機密情報"),
    "HelpConfigSensitiveValue": ("不保存密码", "No passwords stored", "パスワードは保存しません"),
    "HelpConfigUnwritableHint": (
        "配置不可写时不会改存到别处。请把整个便携目录放在当前用户可写的位置。",
        "An unwritable configuration is never relocated. Keep the portable folder somewhere the current user can write.",
        "書き込めない場合でも別の場所に保存し直すことはありません。ポータブルフォルダーは現在のユーザーが書き込める場所に置いてください。",
    ),
    "HelpRecoveryTitle": ("恢复策略", "Recovery policy", "復旧の方針"),
    "HelpRecoveryDescription": ("配置损坏时不会静默重置", "A damaged configuration is never reset silently", "設定が壊れても黙ってリセットしません"),
    "HelpRecoveryStep1": ("优先恢复最近一次有效备份。", "Restore the most recent valid backup first.", "まず直近の有効なバックアップを復元します。"),
    "HelpRecoveryStep2": ("选择重置前，保留损坏原件的独立副本。", "Before resetting, keep an independent copy of the damaged file.", "リセットの前に、破損したファイルの独立したコピーを保持します。"),
    "HelpRecoveryStep3": ("无法恢复时可取消并保留现有文件。", "If recovery fails you can cancel and keep the existing files.", "復旧できない場合は中止し、既存のファイルをそのまま残せます。"),
    # -------------------------------------------------------- quick panel --
    "PanelSubtitleMac": ("系统代理 · 运行中", "System proxy · running", "システムプロキシ · 実行中"),
    "PanelMoreTooltip": ("更多操作", "More actions", "その他の操作"),
    "PanelCurrentStatus": ("当前状态", "Current state", "現在の状態"),
    "PanelBadgeConnected": ("已连接", "Connected", "接続済み"),
    "PanelBadgeClosed": ("已关闭", "Off", "停止中"),
    "PanelBadgeUnknown": ("状态未知", "Unknown", "状態不明"),
    "PanelFrequentApplications": ("常用软件", "Applications", "よく使うアプリ"),
    "PanelManageButton": ("管理", "Manage", "管理"),
    "PanelNoApplicationsHint": (
        "还没有配置常用软件，可在设置中添加。",
        "No applications configured yet. Add them in settings.",
        "アプリがまだ設定されていません。設定から追加できます。",
    ),
    "PanelLaunchInjectionHint": ("带代理环境启动", "Launches with the proxy environment", "プロキシ環境付きで起動"),
    "PanelCopyCommands": ("复制代理命令", "Copy proxy command", "プロキシコマンドをコピー"),
    "PanelViewAllButton": ("查看全部", "View all", "すべて表示"),
    "PanelSettingsButton": ("设置", "Settings", "設定"),
    "PanelRefreshButton": ("刷新状态", "Refresh", "状態を更新"),
    "PanelExitButton": ("退出", "Exit", "終了"),
    "PanelOpenSettingsTooltip": ("打开设置窗口", "Open the settings window", "設定ウィンドウを開く"),
    "PanelPacNotice": (
        "检测到自动配置/PAC，手动代理开关不代表所有流量。",
        "Auto configuration/PAC detected; the manual proxy switch does not cover all traffic.",
        "自動構成/PAC を検出しました。手動プロキシの切り替えはすべての通信を対象にしません。",
    ),
    # ------------------------------------------------------ tray behavior --
    "TrayFirstRunSingleClickHint": (
        "托盘图标：单击打开快速面板，双击打开设置窗口。",
        "Tray icon: single click opens the quick panel, double click opens settings.",
        "トレイアイコン：1 回クリックでクイックパネル、ダブルクリックで設定を開きます。",
    ),
    "MenuQuickPanel": ("打开快速面板", "Open quick panel", "クイックパネルを開く"),
    "MenuSettings": ("设置", "Settings", "設定"),
    # ------------------------------------------------- address confirmation --
    "PromptHeadingTwoAddresses": ("检测到两个不同的代理地址", "Two different proxy addresses detected", "異なるプロキシアドレスが 2 つ検出されました"),
    "PromptExplanationTwoAddresses": (
        "你的系统代理与 QuickProxy 保存的地址不一致。选择要使用的地址后，系统代理才会被启用。",
        "Your system proxy and the address QuickProxy saved do not match. Choose one to enable the system proxy.",
        "システムプロキシと QuickProxy が保存したアドレスが一致しません。どちらを使うかを選ぶとシステムプロキシが有効になります。",
    ),
    "PromptSystemAddressLabel": ("系统当前地址", "Currently active address", "現在のシステムアドレス"),
    "PromptSavedAddressLabel": ("QuickProxy 保存地址", "Address saved by QuickProxy", "QuickProxy が保存したアドレス"),
    "PromptUseSavedChoiceTitle": ("使用 QuickProxy 保存的地址并启用", "Use the saved address and enable", "保存されたアドレスを使って有効化"),
    "PromptUseSavedChoiceBodyFormat": (
        "将系统代理地址改为 {0}，然后开启手动 HTTP 代理。",
        "Sets the system proxy address to {0} and then enables the manual HTTP proxy.",
        "システムプロキシアドレスを {0} に変更し、手動 HTTP プロキシを有効にします。",
    ),
    "PromptUseSavedRestoreTitle": ("恢复 QuickProxy 保存的地址", "Restore the saved address", "保存されたアドレスに戻す"),
    "PromptUseSavedRestoreBodyFormat": (
        "将系统代理地址改回 {0}，启用状态保持不变。",
        "Sets the system proxy address back to {0} without changing whether it is enabled.",
        "システムプロキシアドレスを {0} に戻します。有効・無効の状態は変更しません。",
    ),
    "PromptKeepCurrentChoiceTitle": ("保留系统当前地址并启用", "Keep the current address and enable", "現在のアドレスを保持して有効化"),
    "PromptKeepCurrentChoiceBody": (
        "不修改现有地址，只打开系统代理。QuickProxy 保存的配置保持不变。",
        "Leaves the existing address as is and only enables the system proxy. QuickProxy's saved configuration is unchanged.",
        "既存のアドレスはそのままにし、システムプロキシだけを有効にします。QuickProxy の保存設定は変更されません。",
    ),
    "PromptKeepCurrentRetainBody": (
        "不修改现有地址，也不修改 QuickProxy 配置。",
        "Leaves both the existing address and QuickProxy's configuration unchanged.",
        "既存のアドレスも QuickProxy の設定も変更しません。",
    ),
    "PromptFootnoteTwoAddresses": (
        "在你选择之前不会写入系统设置。关闭窗口或按 Esc 等同于取消。",
        "Nothing is written to system settings until you choose. Closing the window or pressing Esc cancels.",
        "選択するまでシステム設定には書き込みません。ウィンドウを閉じるか Esc を押すとキャンセルになります。",
    ),
}

DESIGNER_TEMPLATE = """
        /// <summary>
        ///   Looks up a localized string similar to {preview}.
        /// </summary>
        public static string {name} {{
            get {{
                return ResourceManager.GetString("{name}", resourceCulture)!;
            }}
        }}
"""


def resx_path(culture: str) -> Path:
    return PROPS / ("Resources.resx" if culture == "zh-CN" else f"Resources.{culture}.resx")


def add_to_resx(path: Path, values: dict[str, str]) -> int:
    text = path.read_text(encoding="utf-8")
    existing = set(re.findall(r'<data name="([^"]+)"', text))
    missing = {k: v for k, v in values.items() if k not in existing}
    if not missing:
        return 0

    block = []
    for key in sorted(missing):
        value = (
            missing[key]
            .replace("&", "&amp;")
            .replace("<", "&lt;")
            .replace(">", "&gt;")
        )
        block.append(
            f'  <data name="{key}" xml:space="preserve">\n'
            f"    <value>{value}</value>\n"
            f"  </data>"
        )

    # Insert before the closing root tag, after the last existing <data>.
    marker = text.rindex("</root>")
    path.write_text(text[:marker] + "\n".join(block) + "\n" + text[marker:], encoding="utf-8")
    return len(missing)


def update_designer(keys: list[str]) -> int:
    """Appends strongly typed properties for keys the designer lacks.

    The generated class body is indented by 8 spaces and closes with a 4-space
    ``}`` followed by a 0-space ``}`` for the namespace. New members must land
    immediately BEFORE that 4-space class brace, so the insertion point is the
    LAST line that is exactly four spaces plus a brace -- not the trailing
    character of the file, which may already contain appended members after a
    previous (buggy) run.
    """
    path = PROPS / "Resources.Designer.cs"
    text = path.read_text(encoding="utf-8")
    existing = set(re.findall(r"public static string (\w+) \{", text))
    missing = [k for k in sorted(keys) if k not in existing]
    if not missing:
        return 0

    additions = "".join(
        DESIGNER_TEMPLATE.format(name=key, preview=STRINGS[key][0]) for key in missing
    )

    lines = text.splitlines(keepends=True)

    # Find the class-closing brace: the last line whose content is exactly "    }".
    class_close = None
    for index in range(len(lines) - 1, -1, -1):
        if lines[index].rstrip("\r\n") == "    }":
            class_close = index
            break

    if class_close is None:
        raise SystemExit("Resources.Designer.cs has an unexpected shape (no class close found).")

    # Anything already sitting after that brace was appended by an earlier run
    # and must be re-emitted BEFORE it, so repeated runs stay stable.
    tail = lines[class_close + 1 :]
    lines = lines[:class_close] + [additions] + ["    }\n"] + tail
    path.write_text("".join(lines), encoding="utf-8")
    return len(missing)


def main() -> int:
    if not PROPS.is_dir():
        print(f"Properties directory not found: {PROPS}", file=sys.stderr)
        return 1

    for index, culture in enumerate(("zh-CN", "en", "ja")):
        values = {key: triple[index] for key, triple in STRINGS.items()}
        added = add_to_resx(resx_path(culture), values)
        print(f"{culture}: {added} keys added")

    print(f"designer: {update_designer(list(STRINGS))} properties added")

    # Verify every RESX parses and the key sets match.
    key_sets = {}
    for culture in ("zh-CN", "en", "ja"):
        tree = ET.parse(resx_path(culture))
        key_sets[culture] = {d.get("name") for d in tree.getroot().findall("data")}
    if not (key_sets["zh-CN"] == key_sets["en"] == key_sets["ja"]):
        print("ERROR: RESX key sets differ", file=sys.stderr)
        for a, b in (("zh-CN", "en"), ("en", "ja")):
            diff = key_sets[a] ^ key_sets[b]
            if diff:
                print(f"  {a} vs {b}: {sorted(diff)}", file=sys.stderr)
        return 1

    print(f"total keys: {len(key_sets['zh-CN'])}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
