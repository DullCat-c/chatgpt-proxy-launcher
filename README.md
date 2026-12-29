# ChatGPT 代理启动器

为 Windows 商店版 ChatGPT 单独配置代理。填写地址、端口和协议即可，不改系统代理、DNS 或 hosts，也不需要开启 TUN。由社区维护，与 OpenAI 无隶属关系。

**[下载 Windows x64 安装程序](https://github.com/DullCat-c/chatgpt-proxy-launcher/releases/latest/download/ChatGPT-Proxy-Setup-x64.exe)**　·　[工具包 ZIP](https://github.com/DullCat-c/chatgpt-proxy-launcher/releases/latest/download/ChatGPT-Proxy-Windows-x64.zip)　·　[版本记录与 SHA-256](https://github.com/DullCat-c/chatgpt-proxy-launcher/releases/latest)

![启动器示例，端口 8080 仅供演示](docs/launcher.png)

**升级到 v8.2.1**　v8.2.0 开启自动更新后可直接升级。v8.1.0 用户点「检查更新」，再点「更新至 v8.2.1」并确认一次。旧版检查失败，或使用 v8、v8.0.1 时，请右键托盘图标选择「退出启动器」，再运行上面的安装程序。无需关闭 GPT。

## Tibo 重置提醒

启动器启动时立即检查，此后每 5 分钟一次，最小化到托盘后仍有效。勾选「启动器开机自启」后，登录 Windows 即可开始检查。也可点「检查预告」手动查询。

- 收到有效的 Codex 额度重置预告时，Windows 通知会显示发帖时间和原文摘要。点通知打开主窗口，再点「查看预告」打开 Tibo 在 X 上的原帖。相同帖子只提醒一次，重启后也会去重。
- 数据来自第三方 [Codex Reset](https://codex-reset.com/api/feed)。只处理当前有效的 `@thsottiaux` 预告，忽略已过期、已完成及来源异常的消息。数据源可能延迟或漏报。实际额度请以客户端为准。
- 无需登录 X，不读取账号或额度，也不自动使用重置卡。若未看到通知，请检查 Windows 通知和「请勿打扰」设置。

## 启动器自更新

勾选「自动更新启动器」后，启动时立即检查[本仓库的正式版](https://github.com/DullCat-c/chatgpt-proxy-launcher/releases/latest)，此后每小时一次。发现新版会通过 HTTPS 下载，核对文件大小、SHA-256 和安装包版本。校验通过后自动安装，无需确认。取消勾选后仍可点「检查更新」，再点「更新至…」手动安装。

GitHub API 返回 403 或 429 时，启动器改用本仓库最新正式版的 `SHA256SUMS.txt`。仅接受同一仓库的正式版本标签，从该版本下载并校验安装包。校验失败时不会改用其他来源。

更新只重启启动器，保留窗口或托盘状态，GPT、驱动及分流服务继续运行。如有未保存的代理设置，保存或还原后才会安装。登录时自动打开 GPT、测试连接等操作会先完成。校验失败时保留当前版本。

两项功能默认开启，可分别关闭。v8.1.0 的「自动检查更新」开关沿用为「自动更新启动器」。已有代理配置时通过本机转发访问数据源和 GitHub，未配置时使用 Windows 默认网络设置。网络或代理尚未就绪时，首次失败约 5–10 秒后重试，连续失败会逐步延长间隔。启动器退出后不再检查。提醒记录仅在本机保存最近通知过的帖子 ID 和更新失败的版本号。

## 开始使用

1. 在 Windows x64 上安装商店版 ChatGPT，确认已启用 `chatgpt-desktop.exe` 执行别名。准备可用的代理，本项目不提供节点。
2. 保存工作，双击 `ChatGPT-Proxy-Setup-x64.exe`，按需勾选自启选项并点击「开始安装」。缺少的组件会从 GitHub 和微软官网下载。安装系统组件时需要管理员确认，网络可能短暂中断。
3. 打开启动器，填写代理地址、端口和协议。代理在本机时地址通常是 `127.0.0.1`，端口填代理软件实际监听的端口。点「保存配置」，再点「测试连接」。
4. 若已有旧客户端在运行，请先保存工作并关闭它，再点「开启 GPT」。以后换端口只需修改并保存，新连接会使用新配置。

| 协议 | 适用情况 |
| --- | --- |
| HTTP | HTTP 或兼容 HTTP 的混合端口，支持访问 HTTPS 网站 |
| HTTPS | 代理服务器本身通过 TLS 接入 |
| SOCKS5 | 免认证 SOCKS5，上游支持时可转发 UDP |

HTTP 和 HTTPS 仅支持 TCP。三种协议均不支持账号密码认证。

## 日常操作

- **开机自启**　在 Windows 登录后进入托盘。可选「代理就绪后开启 GPT」，最长等待 3 分钟。手动关闭后不会自动重开。
- **单客户端**　拦截重复启动，保留客户端正常使用的子进程。「关闭 GPT」和「开启 GPT」分开操作。
- **托盘**　最小化或关闭窗口时可移到托盘。右键托盘图标可退出启动器，后台分流独立运行。

## 分流范围与系统改动

v8 使用 ProxiFyre 服务和 Windows Packet Filter 驱动。启动器管理服务，用户无需打开 ProxiFyre 窗口。请保留已安装的服务和驱动。

[分流规则](launcher/app-config.json)匹配 ChatGPT、Codex 应用包及指定运行时路径，保留局域网例外。其他浏览器访问 `chatgpt.com` 不会因域名被接管。规则按应用路径匹配，客户端升级或远程组件路径变化后可能需要更新。测试连接成功只说明测试请求通过，不能证明所有远程功能可用。

`127.0.0.1:31105` 是内部转发入口，请勿填作上游代理端口。启动器将配置保存在 `%LOCALAPPDATA%\ChatGPTProxyLauncher` 下。驱动和服务作用于整台电脑，转发组件随安装账户登录启动。

## 下载失败或转发未就绪

- **依赖下载超时**　下载并解压工具包 ZIP。在该目录用 PowerShell 7 运行 `.\Get-Dependencies.ps1`。需要 HTTP 代理时可运行 `.\Get-Dependencies.ps1 -Proxy http://127.0.0.1:8080`，请替换示例端口。脚本只下载并校验文件。将生成的 `assets` 文件夹和安装程序放在同一目录，再双击安装。也可在能联网的电脑上预先下载。
- **从旧版升级**　使用 v5 的用户先取消「远程连接（免 TUN）」并从托盘退出。v7 升级后如显示「本机转发未就绪」，可注销 Windows 再登录，或运行[修复工具](https://github.com/DullCat-c/chatgpt-proxy-launcher/releases/latest/download/ChatGPT-Proxy-Repair-x64.exe)。工具打开时只检查状态，核实旧版进程后才允许手动切换。远程操作时请先确保有备用连接。
- **服务未运行**　回到启动器点击「启动服务」或「修复分流」。已有自定义 ProxiFyre 规则时，安装程序会保留原配置并停止。
- **卸载**　请参阅[使用说明](launcher/使用说明.txt)。卸载驱动或服务前请确认其他程序不依赖它们。

## 从源码构建

使用 Windows x64、.NET Framework 4.8 和 PowerShell 7，在仓库根目录执行。

```powershell
.\Build.ps1
```

生成的安装程序、修复工具、ZIP 和校验文件位于 `out\`。构建本身无需下载依赖。安装程序与修复工具应来自同一批构建，修复工具会核对转发组件的 SHA-256。

```powershell
.\Build.ps1 -Test
```

测试会获取固定版本的依赖，检查安装包、规则迁移、三种协议、预告过滤与去重、版本校验、替换回滚及旧版转发切换。在隔离目录运行，不安装驱动。

- `.\launcher\Test-News.ps1 -Online` 额外读取真实预告和 GitHub 正式版，下载并校验安装包，不执行安装。
- `.\launcher\Integration.ps1 -HttpPort <端口>` 使用模拟客户端及本机可访问 ChatGPT 的 HTTP 代理验证界面和进程管理。
- 如需复测升级，可将本项目 v8.0.1、v8.1.0 或 v8.2.0 的安装包按版本保存到 `launcher\assets\`，例如 `v8.2.0.exe`。测试核对固定哈希后，在隔离目录验证手动升级，并用其中支持自更新的最新版验证自动替换。

## 文件校验与第三方组件

本项目的安装程序、修复工具和 ProxiFyre 未签名。可将 `Get-FileHash .\ChatGPT-Proxy-Setup-x64.exe -Algorithm SHA256` 的结果与同一版本的 `SHA256SUMS.txt` 对照。安装程序核对第三方文件的大小与 SHA-256，另对驱动和 VC++ 运行库验证 Windows 签名。

[组件版本、上游源码与许可说明](launcher/NOTICE.txt)　·　[依赖下载地址](launcher/Download.cs)　·　[安装校验](launcher/Artifact.cs)
