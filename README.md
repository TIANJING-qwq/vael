<div align="center">

<img src="Assets/app.png" width="140" alt="Vael Logo" />

# Vael

**轻量多功能系统工具箱 · 桌面小组件 · 系统优化**

[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Avalonia UI](https://img.shields.io/badge/Avalonia-11.3-8A2BE2)](https://avaloniaui.net/)
[![FluentAvalonia](https://img.shields.io/badge/FluentAvalonia-2.2-0078D4)](https://github.com/amwx/FluentAvalonia)
[![WebView2](https://img.shields.io/badge/WebView2-1.0-0078D4)](https://developer.microsoft.com/microsoft-edge/webview2/)
[![Platform](https://img.shields.io/badge/platform-Windows-lightgrey)](#)
[![License](https://img.shields.io/badge/license-BSD--3-green)](LICENSE)

**简体中文** | [English](README_EN.md)

</div>

---

> 🤖 **AI 声明**：本项目大部分代码、界面与文档由 AI（DeepSeek）完成，人工负责需求、审核与发布。

> ⚠️ **注意**：**大多数功能目前还没有验证完毕，请谨慎使用**——尤其是会修改注册表 / 服务的系统优化项。

## 简介

**Vael** 是一款基于 **C# / .NET 8 + Avalonia UI** 的 Windows 桌面工具箱，Fluent Design 风格。

一个程序装下：**17 款桌面小组件**（时钟 / 倒计时 / 性能监控 / 抛硬币 / 随机点名 / 番茄钟 / 计算器……）、**114 项系统优化**、**115 条 Windows 问题自动修复**、CCTV 定时直播、梗图合集、通知系统、插件生态、网页访问限制、自动更新、多语言界面（简体中文 / English），以及更多实用小功能。

> 纯客户端工具，不收集任何用户数据，敏感凭据 AES 加密存储在本地。

## 文档

| 文档 | 说明 |
|------|------|
| [架构说明](docs/ARCHITECTURE.md) | 技术架构、模块划分、更新 / 插件 / 网页限制 / i18n 流程 |
| [贡献指南](docs/CONTRIBUTING.md) | 环境要求、构建发布命令、代码规范、AI 贡献说明 |
| [安全与隐私](docs/SECURITY.md) | 本地数据、AES 凭据、无遥测、插件与代理边界、漏洞报告 |
| [常见问题](docs/FAQ.md) | 安装、更新、杀软误报、管理员权限、网页限制、多语言等 |
| [更新日志](docs/CHANGELOG.md) | 版本变更历史 |
| [插件开发](docs/PLUGIN_DEVELOPMENT.md) | 插件 API 完整指南 |

---

## 功能总览

### 桌面小组件（v0.7 重写 v2）

独立小窗悬浮桌面，**点击开启 / 再次点击关闭**。管理页是**分类画廊**：选分类 → 点卡片即开；悬浮卡片**悬停才显示关闭按钮**，**右键菜单**：设置 / 置顶 / 关闭。

| 类别 | 组件（共 17 款） |
|------|------|
| 时间 | 数字时钟、高考倒计时（可改目标）、自定义倒计时、番茄钟（25 分钟专注）、休息提醒 |
| 系统 | 性能监控（CPU / 内存 / 网速，自动换单位）、电池、磁盘余量、内存 60 秒曲线图 |
| 趣味 | 骰子（右键改面数）、抛硬币（**上抛 + 空中旋转动画**）、一言卡片、随机梗图（上一张 / 中键回退） |
| 工具 | 按键式计算器、随机点名 / 抽号（**老虎机滚动动画**）、随机题号、Aqua Dock 程序坞 |

特性：

- **材质胶囊**：云母 / 亚克力 / **液态玻璃**（SKSL 着色器采样壁纸折射），实时切换全部组件
- **会话记忆**：退出自动保存，重启后所有小组件原位置原样恢复（含置顶状态）
- **非线性动画**：开窗淡入缩放、关窗淡出缩退、抽奖平方减速
- 每个组件独立**置顶开关**、位置记忆、右键参数配置
- 插件可通过 API 注册额外小组件卡片

### 系统优化大全（114 项）

一键或逐项执行的深度优化，覆盖：

- **界面**：动画加速、菜单延迟、任务栏透明、小组件禁用……
- **网络**：TCP 吞吐、网卡节能、DNS、网络限流解除……
- **性能**：后台应用、游戏调度、内存压缩、存储感知……
- **安全/隐私**：LSASS 保护、遥测、广告 ID、活动历史……

每项带说明与风险提示，可一键还原。

### Windows 问题自查修复（115 条）

电脑卡顿 / 无声 / 断网 / 蓝屏 / U 盘读不出……115 条常见问题：

- 按症状关键词搜索
- **手动修复步骤**说明
- **一键自动修复**（服务重启 / 注册表 / 网络栈重置等）

### 网页访问限制（v0.7.0 新增）

需要专注 / 公共机器防乱上网时：

- 本地 **HTTP/HTTPS MITM 代理**（`127.0.0.1:18899`，自签根证书 + 按域名叶子证书），**所有网页 302 跳转到拦截页**（左 33% 图 + 英文大标题）
- **只给浏览器配代理**（Chrome/Edge/Brave/Vivaldi/Opera 走策略注册表，Firefox 走 user.js）——**不动系统代理，微信等完全不受影响**
- 需管理员权限；开关后需**重开浏览器**生效；可一键预览拦截页；关闭时自动清理代理配置与根证书

### CCTV 定时直播

- 基于 **Edge WebView2** 打开央视官方直播页（`tv.cctv.com`），复用官方播放器与 CDN，稳定不卡
- CCTV-1 综合 / CCTV-13 新闻
- 每日定时（支持跨午夜），到点自动全屏纯净播放

### 通知系统

- 亚克力半透明背景，自适应主题
- 非线性动画，多通知自动堆叠
- 主窗口隐藏时独立置顶显示

### 梗图合集

- 图片资源**不打包进程序**，从 GitHub Releases 按需下载（zip 流式读取，不占双倍空间）
- JPG / PNG / **GIF 动图** / WebP 等格式
- 网格缩略图 + 大图预览 + 小组件随机悬浮
- 支持代理下载

### 插件系统

- 第三方 .NET 8 类库动态加载
- 完整 API：日志、通知、系统操作、配置持久化、事件订阅
- 每插件独立数据目录，内置管理页
- 详见 **[插件开发文档](docs/PLUGIN_DEVELOPMENT.md)**

### 浏览器插件联动

- 内置 Chrome 扩展（`Extensions/browser-plugin/`，chrome://extensions 加载即用）
- 命中关键词 → 本地 IPC（`127.0.0.1:18520`）通知 Vael 弹 Toast
- 可选自动动作：**播放所选提醒音频**（v0.7.0 起不再开浏览器窗口）；可设密码确认——密码错误 / 超时才执行

### 自动更新

- GitHub Releases + 安装包静默升级（Inno Setup，就地覆盖当前目录）
- **自动检测最佳线路**：直连 + 4 个 gh-proxy 镜像并行测速，自动选最快（可手动检测）
- **GitHub API 限流兜底**：`api.github.com` 被限流（60 次/时）时改走 `releases/latest` 302 跳转 + Releases Atom 拿版本与更新说明
- 下载进度 + 实时速度 + 可取消，支持代理
- 独立「更新」页：版本、代号、版本日志时间线

### 界面与个性化

- **播放器式关于页 / 设置页**（v0.7.0）：居中品牌头 + 信息行卡片；设置页 7 个分类 Tab（常规 / 外观 / 音效 / 更新 / 网络 / 通知与联动 / 安全）
- **多语言**：简体中文 / English，设置里一键切换（词典式 i18n）
- **云母 / 亚克力**窗口材质（与小组件同源实现）
- 浅色 / 深色 / 跟随系统主题
- 全局点击音效（自定义 `.wav`）
- 非线性动画体系：启动、弹窗、下拉框、小组件开关
- 自定义标题栏、托盘、开机自启、单实例

### 网络工具（附）

- 网络连通性检测、本地 / 公网 IP 显示
- Portal 自动认证（支持 ikuai8 等常见网关，一键 / 全自动）

---

## 快速开始

### 环境要求

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Windows 10 1809+（CCTV 需 Edge WebView2 运行时）

### 从源码运行

```bash
git clone https://github.com/TIANJING-qwq/Vael.git
cd Vael
dotnet restore
dotnet run
```

### 发布独立可执行文件

```powershell
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -o ./publish/win-x64
```

> CI 推送 tag 即自动构建并发布 Release（`.github/workflows/release.yml`）：
> - **Windows**：`Vael_Setup_*.exe`（Inno Setup 安装包）+ `Vael_win-x64_*.zip`（便携）
> - **Linux**：`Vael_linux-x64_*.deb` 安装包（`packaging/linux/build-deb.sh`；含 desktop 入口 / 图标 / 依赖）
> - **macOS**：`Vael_osx-arm64_*.dmg` / `Vael_osx-x64_*.dmg`（`packaging/macos/build-dmg.sh`；Vael.app 拖到 Applications）
> - Linux / macOS 为 framework-dependent，需要系统已装 **.NET 8 运行时**；macOS 包未签名，首次需右键 → 打开

---

## 项目结构（核心）

```text
Vael/
├── Services/
│   ├── SystemOptimizer.cs            # 系统优化大全（114 项）
│   ├── WindowsProblemCatalog.cs      # 问题自查修复（115 条）
│   ├── GalleryService.cs             # 图库（zip 流式读取）
│   ├── UpdateService.cs              # 自动更新（最佳线路 + API 限流兜底）
│   ├── WebBlockService.cs            # 网页访问限制（本地 MITM 代理）
│   ├── LocalizationService.cs        # 多语言（zh-CN / en-US）
│   └── LocalIpcServer.cs             # 浏览器插件 IPC
├── Views/
│   ├── WidgetView.axaml(.cs)         # 小组件管理页（v2 分类画廊，17 款）
│   ├── SimpleWidgetWindow.axaml.cs   # 通用小组件窗（材质/会话/动画/右键菜单）
│   ├── UpdateView.axaml              # 更新页（版本日志时间线）
│   ├── GalleryView.axaml             # 梗图合集
│   └── OptimizationView.axaml        # 系统优化
├── Assets/i18n/                      # 多语言词典（en.json）
├── Extensions/browser-plugin/        # 内置浏览器扩展
├── Plugins/                          # 插件系统
└── .github/workflows/release.yml     # 一键发布流水线
```

---

## 配置文件位置

| 平台 | 路径 |
|------|------|
| Windows | `%APPDATA%\SchoolBusytools\` |

包含：`config.json`（含小组件会话）、`secure.key`、`logs/`、`gallery/`、`cover_cache/`、`plugins/{id}/`、`pending_update/`、`webblock-ca.pfx`。`%APPDATA%` 不可写时自动回退到程序目录。

---

## 技术栈

| 分类 | 技术 | 版本 |
|------|------|------|
| 语言 | C# | 12 |
| 运行时 | .NET | 8 |
| UI 框架 | Avalonia UI | 11.3 |
| 设计风格 | FluentAvalonia | 2.2 |
| 视频播放 | WebView2（Edge） | 1.0 |
| JSON | Newtonsoft.Json | 13.0 |
| 自动更新 | Updatum | 1.4 |
| 材质 | DWM（云母/亚克力）+ ACCENT 模糊 + SKSL 液态玻璃 | - |
| 多语言 | 内置词典（`Assets/i18n/en.json`） | - |

---

## 常见问题

> 更多问题（网页限制、管理员权限、多语言、数据重置等）见 **[docs/FAQ.md](docs/FAQ.md)**。

**Q: 首次运行较慢？**
A: 单文件 exe 首次需解压，约 2～5 秒，之后正常。

**Q: CCTV 无法播放？**
A: 依赖 Edge WebView2 运行时，Win11 自带，Win10 到微软官网装 Evergreen。

**Q: 杀毒软件报毒？**
A: 未签名程序会被启发式误报。**火绒对 `SBtools.dll` 报 `HEUR:Trojan/Distool.a` 是误报**：
v0.5.8 曾由火绒官方解除误报（2026-11-05 论坛回复），但每次发新版本哈希变化后会再次命中
——更新时 DLL 被隔离 → 安装器 MoveFile 失败 → 自动回滚。处理方式（二选一）：
1. **火绒 → 安全设置 → 信任区 → 添加文件夹**：把 Vael 安装目录（如 `K:\Vael`）加入信任区，再更新/重装；
2. 到火绒论坛「病毒查杀问题反馈」提交样本 `SBtools.dll` 申请复核，写明 `HEUR:Trojan/Distool.a`。
更新失败时可查看 `%APPDATA%\SchoolBusytools\logs\setup_update.log`，下次启动也会提示「更新未完成」。

**Q: 小组件没恢复 / 没动画？**
A: 会话每 10 秒自动保存，退出后重启 3 秒内恢复；动画需要系统未关闭视觉特效。

**Q: 云母/亚克力没效果？**
A: 亚克力走 ACCENT 合成模糊（Win10 1803+ 可用），云母需 Win11；浅色模式自动回退。

**Q: 自动更新失败？**
A: 设置页选代理（gh-proxy.com 等），或检查 GitHub 连通性。

---

## 更新日志（节选）

### v0.7.1
- 更新兜底：GitHub API 限流时改走 releases/latest 302 + Releases Atom（检查 / 日志 / 线路检测 / 下载全覆盖）
- 界面多语言（简体中文 / English）；新增全套文档与英文 README；「涩图合集」更名「梗图合集」

### v0.7.0
- 小组件 v2 重写：分类画廊、新卡片、悬停关闭、右键菜单（设置 / 置顶 / 关闭）
- 关于页 / 设置页播放器式改版；设置 7 个分类 Tab
- 更新自动检测最佳线路；插件联动改播提醒音频；网页访问限制（MITM 拦截页）

### v0.6.x
- 修复自动更新必失败（AppMutex）；更新前杀软提示；关于页重设计与响应式修复

完整历史见 **[更新日志](docs/CHANGELOG.md)**。

---

## 贡献

欢迎 Issue / PR：Fork → 特性分支 → 提交 → Pull Request。请先阅读 **[贡献指南](docs/CONTRIBUTING.md)**（含 AI 贡献说明：欢迎 AI 生成的代码，但必须经人工审核）。

## 许可证

**BSD-3 License**。

---

<div align="center">

**Vael · tianjing & deepseek**

⭐ 如果这个项目对你有帮助，欢迎点一个 Star！

</div>
