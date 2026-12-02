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

Windows のトレイ常駐ツールです。**現在のユーザー**のシステム HTTP プロキシをワンクリックで切り替え、プロキシ環境変数付きのターミナルコマンドをコピーし、設定したアプリをその環境で起動できます。

プロキシサーバー自体は**提供しません**。グローバル通信を乗っ取ることもありません。システムプロキシの切り替えと、起動するプロセスへの環境変数注入だけを行います。

## ダウンロード

[Releases](https://github.com/5239KuroNeko/QuickProxy/releases) から用途に合わせて選んでください。

| パッケージ | 説明 |
| --- | --- |
| **ポータブル版** `QuickProxy-*-win-x64-portable.zip` / `QuickProxy.App.exe` | **書き込み可能な**任意のフォルダーに展開またはコピーして実行 |
| **Setup.exe** `QuickProxy-Setup-*.exe` | `%LOCALAPPDATA%\Programs\QuickProxy` にインストール（管理者権限不要） |
| **MSI** `QuickProxy-*-x64.msi` | 同上。一括 / 企業向け配布向け |

win-x64 自己完結型。.NET の別途インストールは不要です。

## クイックスタート

1. ポータブル版またはインストーラーを入手して起動する
2. アプリは**通知領域**（トレイ）に常駐する
3. 設定を開き、HTTP プロキシアドレスを入力して保存する

起動時の約束：

- **単一インスタンス**：二重起動は既存インスタンスを前面にするだけ
- 起動時はシステムプロキシ状態を**読むだけ**で、**自動では有効化しない**
- 設定ウィンドウを閉じても非表示になるだけ。終了はトレイの「終了」から

## トレイ

- **左クリック**：システムプロキシのオン / オフ
- **右クリックメニュー**：
  - システムプロキシの実状態とアドレスを表示 / 切り替え
  - プロキシ環境変数コマンドをコピー（PowerShell / CMD / Git Bash）
  - プロキシ環境付きターミナルを開く
  - 登録済みアプリを起動（アプリ自身のアイコン表示可。任意で `--proxy-server`）
  - 設定 / サインイン時に起動 / 終了

コピーしたコマンドは**そのターミナルとその子プロセス**にだけ効きます。ユーザー / システム環境変数は変更しません。

## 設定の概要

- **概要**：システムプロキシ状態、保存済み設定、クイック起動とターミナル入口
- **プロキシと直通**：HTTP プロキシアドレスとバイパス一覧の編集。到達確認も可能
- **よく使うソフト**：起動一覧の管理。`(quickproxy)` 付きのデスクトップ / スタートメニューショートカットを作成でき、QuickProxy 経由で起動
- **起動と外観**：自動起動、起動遅延、テーマ、UI 言語（中国語 / 英語 / 日本語）

システムの実際のプロキシアドレスと保存済み設定が違う場合は、どちらを使うか確認します。

### Chromium 系 Agent / デスクトップクライアント

ChatGPT デスクトップ版や Antigravity など Chromium ベースの Agent / クライアントは、システムプロキシの環境変数を**使わない**ことが多く、起動引数の `--proxy-server` が必要です。

該当エントリで **起動時に --proxy-server を追加** をオンにしてください。QuickProxy（トレイ、クイックパネル、`(quickproxy)` ショートカット）から起動すると、保存済みプロキシアドレスから自動で付与します。システムの全体設定は変えず、手書きの起動引数テキストも書き換えません。

`HTTP_PROXY` / `HTTPS_PROXY` だけで足りるアプリでは、通常このオプションは不要です。

## 設定ファイル

`quickproxy.json` は `QuickProxy.App.exe` と**同じフォルダー**に置かれます。

ユーザーが書き込める場所に置いてください（ポータブル版を `Program Files` など読み取り専用パスに置かないでください）。保存失敗時は明示的に通知し、別の場所へ黙って書き込むことはありません。

## システムプロキシの挙動

- 現在のユーザーの Internet Settings 手動プロキシ（`ProxyEnable` / `ProxyServer`）だけを変更。**管理者権限は不要**
- `ProxyOverride`、WinHTTP、PAC は変更しない
- **正常終了時はシステムプロキシをオフにし、アドレスは保持**。強制終了やクラッシュ時の掃除は保証しない

## ソースからビルド

必要条件：Windows x64、.NET SDK（`global.json` 参照）、PowerShell 7。

```powershell
# テスト
dotnet test QuickProxy.sln -c Release

# ポータブル単一ファイル → artifacts/singlefile/
pwsh -NoProfile -File scripts/publish-singlefile.ps1

# Setup.exe + MSI（Inno Setup と WiX CLI が必要）
pwsh -NoProfile -File scripts/publish-installers.ps1
```

`artifacts/` は `.gitignore` 済み。配布は GitHub Releases を使ってください。

## ライセンス

MIT。ランタイムに自己完結型 .NET と [WPF-UI](https://github.com/lepoco/wpfui) を含みます。詳細は `THIRD-PARTY-NOTICES.md`。
