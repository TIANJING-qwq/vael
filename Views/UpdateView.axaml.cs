using System;
using System.Collections.Generic;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Media;
using SBtools.Services;

namespace SBtools.Views;

public partial class UpdateView : UserControl
{
    public UpdateView()
    {
        InitializeComponent();

        // 多语：版本行前缀（Run 不参与整树翻译，单独处理）
        if (LocalizationService.IsEnglish)
        {
            try
            {
                if (this.FindControl<TextBlock>("VersionPrefixText") is { } vp) vp.Text = "Version ";
                if (this.FindControl<TextBlock>("CodePrefixText") is { } cp) cp.Text = " · Codename ";
            }
            catch { }
        }
        RefreshInfo();
        Loaded += (_, _) => { RefreshInfo(); _ = LoadChangelogAsync(); };
    }

    private void RefreshInfo()
    {
        try
        {
            var ver = Assembly.GetExecutingAssembly().GetName().Version;
            VerRun.Text = $"{ver?.Major ?? 0}.{ver?.Minor ?? 0}.{ver?.Build ?? 0}";
            CodenameRun.Text = VersionCodename;
        }
        catch (Exception ex)
        {
            LogService.Log($"更新页加载失败: {ex.Message}", "更新");
        }
    }

    /// <summary>版本代号（全球地名 / 小米机型代号体系）</summary>
    public static string VersionCodename => "Umi";

    // ============================================================
    // 版本日志：跟随 GitHub Releases，离线回退内置
    // ============================================================

    private bool _changelogLoaded;

    private async System.Threading.Tasks.Task LoadChangelogAsync()
    {
        if (_changelogLoaded) return;
        _changelogLoaded = true;
        RenderChangelog(FallbackChangelog, online: false);
        try
        {
            var online = await UpdateService.Instance.GetOnlineChangelogAsync();
            if (online.Count > 0)
                RenderChangelog(online, online: true);
        }
        catch { /* 保持内置 */ }
    }

    /// <summary>渲染时间线：最新一版默认展开，更早的版本折叠（点按钮展开，避免长日志变"文字墙"）</summary>
    private void RenderChangelog(List<(string Tag, string Body)> entries, bool online)
    {
        ChangelogPanel.Children.Clear();
        if (entries.Count == 0) return;

        ChangelogPanel.Children.Add(BuildReleaseEntry(entries[0], 0, online));
        if (entries.Count == 1) return;

        var older = new StackPanel { Spacing = 14, IsVisible = false };
        for (int i = 1; i < entries.Count; i++)
            older.Children.Add(BuildReleaseEntry(entries[i], i, online));

        var toggle = new Button
        {
            Content = LocalizationService.IsEnglish ? $"Show {entries.Count - 1} older versions" : $"展开更早的 {entries.Count - 1} 个版本",
            FontSize = 12,
            Padding = new Avalonia.Thickness(14, 6),
            CornerRadius = new Avalonia.CornerRadius(8),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
        };
        toggle.Click += (_, _) =>
        {
            older.IsVisible = !older.IsVisible;
            toggle.Content = older.IsVisible
                ? "收起更早的版本"
                : (LocalizationService.IsEnglish ? $"Show {entries.Count - 1} older versions" : $"展开更早的 {entries.Count - 1} 个版本");
        };

        ChangelogPanel.Children.Add(toggle);
        ChangelogPanel.Children.Add(older);
    }

    private static Control BuildReleaseEntry((string Tag, string Body) entry, int index, bool online)
    {
        var (tag, body) = entry;
        var header = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 10 };
        header.Children.Add(new Ellipse
        {
            Width = 8, Height = 8, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Fill = new SolidColorBrush(index == 0
                ? Avalonia.Media.Color.Parse("#0078D4")
                : Avalonia.Media.Color.Parse("#999999")),
        });
        header.Children.Add(new TextBlock
        {
            Text = "v" + tag, FontSize = 15, FontWeight = FontWeight.SemiBold,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        });
        if (index == 0)
            header.Children.Add(new TextBlock
            {
                Text = online ? "GitHub" : "内置",
                FontSize = 11, Opacity = 0.5,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            });

        var item = new StackPanel { Spacing = 4 };
        item.Children.Add(header);
        if (!string.IsNullOrWhiteSpace(body))
            item.Children.Add(new TextBlock
            {
                Text = body, FontSize = 13, Opacity = 0.75,
                Margin = new Avalonia.Thickness(18, 0, 0, 0),
                TextWrapping = TextWrapping.Wrap,
            });
        return item;
    }

    /// <summary>离线回退：内置版本日志（在线获取失败时显示）</summary>
    private static List<(string Tag, string Body)> FallbackChangelog { get; } = new()
    {
        ("0.12.1", """
            • 后台静默更新后保持后台：0.12.1 由 0.12.0 的更新器执行，会按隐藏状态写 --background 重启参数 → 不再弹主窗口
              （0.11→0.12 那次由旧版更新器执行，所以仍会弹窗）
            • 其余同 v0.12.0：底端更新进度条 · 更新完成右下角提示 · 后台更新保持后台
            """),
        ("0.12.0", """
            • 主界面最底端更新进度条：蓝条 + 右侧小字（下载 % / 速度 / 完成 / 失败），自动·手动·强制更新共用
            • 静默更新完成重启后：桌面右下角淡入「更新完成」小卡片（3 秒后淡出，不抢焦点）
            • 后台静默更新后保持后台：新增 --background 重启参数，重启后不再弹主窗口
            • 修「强制测试更新」不发 DownloadCompleted；进度条显示时水印自动让位
            """),
        ("0.11.0", """
            • 所有页面入场动画：与「关于」同款逐块浮入（标题/卡片依次淡入上浮）；所有 TabControl 切换分类同样逐块浮入（网络 / 实验室 / 设置）
            • Win11 绕过配置要求页重做：四步状态机（选择 ISO → 挂载 → 启动 → 卸载）+ 按系统实际状态恢复
            • Win11 页抽成独立页面：用标准返回箭头（不再页内「← 返回」），走全局入场动画
            • 设置页入场动画；修 Get-DiskImage 缺 -ImagePath 报错（旧「卸载所有 ISO」坏）、挂载盘符轮询、换 ISO 先卸旧、非管理员提示常驻
            • Linux 用 .deb、macOS 用 .dmg 安装包（不再 zip）：Vael_linux-x64_*.deb / Vael_osx-{arm64,x64}_*.dmg
            """),
        ("0.10.0", """
            • Aqua Dock 重写（参照 OpenDock, MIT）：raised-cosine 悬停放大 + 邻居让位、点击运行中应用=前台/最小化、启动弹跳、运行指示点、256px 大图标、高度贴合图标、Y 轴悬停
            • 网页限制后台守护：主程序退出后仍监听 127.0.0.1:18899 提供拦截页（不再只剩代理服务器报错）；关闭限制自动退出
            • 小组件右键菜单改用 MenuFlyout（ContextMenu 0×0 看不见）；菜单英文化
            • 液态玻璃：修 SKSL SDF 高亮 bug + 全幅玻璃层 + 去 SCA；白边真因 = Win11 默认窗口描边 → DWMWA_BORDER_COLOR=NONE
            • 小组件开关动画改用卡片内渐隐遮罩（不再露白底/透明方块）
            • 骰子改 3×3 点数模型 + 抖动；17 个小组件图标改真 emoji 图标；新 Vael 图标 app.png + 多尺寸 app.ico
            """),
        ("0.9.3", """
            • 液态玻璃真正修好：SKSL 圆角矩形 SDF 写错（内部整片 edge=1 → 全被提亮成灰白边），重写 SDF + 缩小折射/高光带；玻璃层改全幅（padding 挪到内容层）、去掉 SCA accent
            • 骰子改成真实 3×3 点数骰面模型 + 滚动抖动动画（不再只有数字在跳）
            • 17 个小组件图标从坏掉的 Segoe 字形（好几个渲染成白点/白方块）换成真 emoji 图标
            • 多语收尾：Update 页「当前版本/代号」「展开更早 N 个版本」、About 状态、Network 本地/公网 IP 英文化
            """),
        ("0.9.2", """
            • 小组件画廊卡片宽 232px：三列排布（240px 时内容区排不下 3 列，英文长名仍被压缩）
            """),
        ("0.9.1", """
            • 多语大补全：英文词典 977 → 1958 条——补齐 Windows 常见问题目录（456 条）、系统优化项目（250 条）、服务/弹窗/状态动态文案（507 条）
            • 英文模式每 800ms 重译整窗：覆盖动态赋值、虚拟化列表滚动新生成的条目；修复 FAQ 分类/计数、系统优化计数、状态日志等代码拼串
            • 小组件材质重做：自绘「渐变玻璃卡片」（云母 深灰蓝 / 亚克力 深蓝 / 液态玻璃 紫蓝）——不再依赖 DWM/SCA/SKSL，无白边框/灰块/标题裁切
            • 小组件画廊卡片加宽到 240px（英文长名不再截断，一行 3 个）；英文模式时钟日期显示为 "dddd, MMMM d, yyyy"
            """),
        ("0.9.0", """
            • 更新测速改为实测下载速度：每条线路（直连 + 4 个 gh-proxy 镜像）并发下载 2MB 样本，按 MB/s 选最快；每次下载前自动测速并直接选用
            • 下载失败自动换线路：按测速排名依次重试（最多 4 条），避免选中的线路中途断流导致更新失败
            • 手动「检测最佳线路」显示各线路 MB/s 实测速度并同步到代理下拉
            • 首页「功能」界面重做：品牌头 + 版本胶囊 + 4 个数据卡（17 小组件 / 114 系统优化 / 115 常见问题 / 2 界面语言）+ 2 列彩色图标快捷功能卡 + 重排的更新/一言卡片
            """),
        ("0.8.1", """
            • 全新开屏动画（参考 ClassIsland）：图标 + Vael 名称 + 旋转加载圈 + 当前步骤状态（正在…（n））+ 底部版本信息 + 贴底细进度条
            • 去掉旧版光带 / 环形描边 / 模块 chips / 逐字入场等花哨动画
            • 修复启动时序：主窗口不再在开屏还在播放时提前出现，开屏淡出关闭后才显示主窗口
            • 启动流程分步进行（先让启动页画出首帧，再构建主窗口）
            """),
        ("0.8.0", """
            • 全局多语：设置 → 常规 → 界面语言（简体中文 / English），切换立即生效（界面 967 条文案按词典整树翻译）
            • 「涩图合集」更名为「梗图合集」（小组件「随机梗图」及文案同步）
            • 修复小组件材质：云母 / 亚克力改用与主窗口同源的 Avalonia 材质管线，不再出现灰白块、文字看不清；卡片底色加深；液态玻璃恢复暗底
            • Windows 常见问题页改为 ListBox 虚拟化列表（115 条只渲染可见项），切换页面不再卡顿
            • 系统优化 / Windows 常见问题 加入「多数功能目前还没有验证完毕」提示
            • 新增英文 README（README_EN.md）与文档：ARCHITECTURE / CONTRIBUTING / SECURITY / FAQ、CHANGELOG 更新
            • 文档声明：本项目大部分由 AI 完成；多数功能尚未验证完毕
            """),
        ("0.7.1", """
            • 修复：GitHub API 未登录限流（60 次/小时，共享出口 IP 容易 403）时「检查更新」直接失败、无法更新
            • 新增网页通道兜底：走 github.com/…/releases/latest 的 302 拿最新版本号，按固定命名拼安装包地址，不再依赖 API 额度
            • 在线版本日志 / 更新说明在 API 限流时自动改用 Releases Atom feed 获取
            • 线路检测、强制测试更新、下载 同样走兜底
            """),
        ("0.7.0", """
            • 小组件重写：管理页改为分类画廊（时间 / 系统 / 趣味 / 工具）+ 材质胶囊 + 已开启状态点；去掉随机封面图
            • 浮动小组件：圆角 18 新卡片、悬停才显示关闭按钮、右键菜单（设置… / 置顶 / 关闭）；时钟读数放大
            • 关于页重设计（原音HQ播放器式）：居中品牌头 + 信息行卡片（应用信息/制作人员可展开、许可、版本与更新、日志、设置文件）
            • 设置页重做：7 个分类 Tab（常规/外观/音效/更新/网络/通知与联动/安全）+ 行卡片
            • 更新：自动检测最佳线路（直连 + 4 个 gh-proxy 镜像并行测速，自动选最快；也可手动检测）
            • 通知与联动：插件通知的自动动作改为播放音频（可选 Sounds 音频 + 试听），移除旧的开窗/音量/遮罩项
            • 网页限制：浏览器打开任何网页都跳转到拦截页（本地 MITM 代理 + 仅浏览器代理，微信等不受影响）；
              拦截页 favicon 用哒咩 jpg、英文标题放大、左侧 33% 图；需管理员，改完需重开浏览器
            • 首页隐藏返回箭头（仅子页显示）；更新日志默认只展开最新版，旧版本折叠可展开
            • 插件页标题统一 28px；被禁用插件显示「已禁用」而非「失败」；材质说明补液态玻璃；若干文案更正
            """),
        ("0.6.3", """
            • 关于页响应式修复：窗口缩到最小宽度(800)时，标题/描述自动换行、元信息条换行、
              三张成员卡改为等分网格，不再被右侧裁切
            · 同时把插件页「已禁用」徽标、关于页 v0.6.3 版本号带进此版
            """),
        ("0.6.2", """
            • 关于页全新设计：极光主视觉（径向光斑 6s 缓慢漂移）、字标逐字上浮、成员卡悬停轻抬 / 头像放大光晕、
              底部 GitHub + 检查更新操作区、页脚版权；全页入场按主视觉→字标→标牌→成员卡→操作区错峰，Cubic/Exponential 无过冲缓动
            • 关于页修复：版本显示 v0.6.2（原来 Dev0.6.0）；彩蛋跳完字标恢复白色（之前会一直彩虹）；补回「检查更新」按钮
            • 网络页：定时播放日期说明改为「点亮 = 当天播放；全不选 = 每天」（原“排除”文案与逻辑相反）
            • 小组件页材质说明补上液态玻璃；首页/小组件副标题文案更新
            • 插件页：被禁用插件显示灰色「已禁用」，不再误显示红色「失败」（有报错才算失败）
            """),
        ("0.6.1", """
            • 更新前新增「安装前请先关闭杀毒软件」确认弹窗：列出火绒退出/信任区步骤并显示当前安装目录，
              勾选「我已关闭杀毒软件 / 已加入信任区」后才能点「继续安装」；取消则本次不下载不安装
            • 安装器新增「安装前请先关闭杀毒软件」提示页（手动双击安装包时显示）
            • 安装器现在始终显示「选择安装位置」页，可自选安装目录（升级时也能改路径）
            """),
        ("0.6.0", """
            • 修复自动更新必失败：v0.5.9 安装器误加 AppMutex，安装器检测到 Vael 正在运行 →
              静默模式默认「取消」直接退出；已移除 AppMutex，启动安装器后本进程提前退出释放文件锁
            • 更新可诊断：安装器写 setup_update.log；手动更新保留错误提示；
              下次启动若发现上次更新未完成，会提示「被安全软件拦截」并给出加信任区指引
            • 修复 CCTV 定时播放「生效日期/排除」按钮完全无效：星期选择从未保存（现在保存并真正生效）
            • 修复网络页「自动连接 / 自动验证」两个假开关：合并为「断网自动认证」，真驱动后台并持久化
            • 修复「退出安全码」未设码也能开启；清理异常的旧配置
            • 修复开机自启 / 管理员自启：以系统真实状态为准、失败回滚、两者互斥不再登录启动两次
            • 修复首页进「梗图合集 / 桌面小组件」后侧栏选中态错乱、返回键常亮；小组件加入侧栏菜单
            • 删除旧版性能悬浮窗死代码；小组件再次点击可关掉「会话恢复」出来的窗；材质重启后保留
            • 修复小组件/休息提醒计时器关窗后泄漏；GitHub 版本日志 Markdown 转纯文本显示；统一页标题
            """),
        ("0.5.9", """
            • 修复开机自启动后桌面小组件不跟随恢复的问题
            • 触摸屏适配：小组件与 Dock 支持触摸/触控笔拖动、点击、换图
            • 液态玻璃回归：小组件第三材质与 Dock 真折射（采样壁纸 + 边缘弯折 + RGB 色散），
              按 Windows 壁纸填充方式对齐，异常自动降级不崩溃
            • 自动更新大修：全后台更新（托盘/自启状态不弹任何窗口），装完按原启动模式重启，
              便携版就地覆盖当前目录；修复「检查更新」不实际下载的问题
            • 安装器版本号随 tag 修正（此前一直显示 0.5.0），升级前等旧进程退出
            • 杀软误报缓解：删除 bat/xcopy/taskkill 更新脚本死代码；安装包完整性校验 + 清除网络标记
            • 关于页动画修复：横幅整卡与元信息条整体浮入，不再只有文字动
            """),
        ("0.5.8", """
            • 更新器：下载后启动带进度条的更新器，装完自动重启程序
            • 版本日志跟随 GitHub Releases（更新页 + 主页本次更新卡片）
            • 主窗口右下角「早期测试版本」水印；主页加测试版徽章
            • LICENSE 附无病毒声明与免责条款
            """),
        ("0.5.7", """
            • 强制测试更新重做：无视版本比较直拉最新安装包，完整走升级流程
            • 修复启动崩溃与示例插件页重复注册
            • 更新页徽章改为测试版
            """),
        ("0.5.6", """
            • 插件系统全面开放：可创建侧边栏选项卡、注册小组件卡片、弹独立窗口
            • 插件页一键启用/禁用（立即生效并持久化，UI 同步增删）
            • 内置示例插件演示全部 API；插件文档 2.0 重写
            • 全新开屏动画
            """),
        ("0.5.5", """
            • 小组件全面进化：统一窗体 + 会话记忆（位置/置顶/参数）
            • 抛硬币上抛旋转动画、点名/抽号老虎机减速动画
            • 开关窗非线性淡入淡出；梗图历史回退（中键/按钮）
            • 云母/亚克力材质与主界面同源，下拉实时切换
            • 内存 60 秒曲线 · 网速自动换单位 · 按键式计算器
            """),
        ("0.5.4", """
            • 小组件管理页：16 项自实现桌面小组件
            • 点击开启 / 再次点击关闭 / 右键详细配置
            • 常见问题 115 条 · 优化大全 114 项
            """),
        ("0.5.2", """
            • Windows 更新改用安装包静默升级
            • CI 产出安装包；程序集元数据补全
            """),
        ("0.5.1", """
            • 关于页隐藏彩蛋
            • 下拉框非线性动画
            """),
    };

    private async void CheckUpdateButton_Click(object? sender, RoutedEventArgs e)
        => await RunUpdateAsync(false);

    private async void ForceUpdateButton_Click(object? sender, RoutedEventArgs e)
    {
        // ★ 强制测试更新：无视版本比较，直接下载最新 Release 安装包并静默安装
        StatusText.Text = "强制测试更新：获取最新版本…";
        CheckUpdateButton.IsEnabled = ForceUpdateButton.IsEnabled = false;
        void OnProgress(int p) => StatusText.Text = $"强制下载最新版… {p}%";
        UpdateService.Instance.DownloadProgressChanged += OnProgress;
        try
        {
            if (!await MainWindow.ConfirmInstallBeforeUpdateAsync())
            {
                StatusText.Text = "已取消更新（请关闭杀毒软件后重试）";
                return;
            }

            var ok = await UpdateService.Instance.ForceLatestSetupAsync();
            if (!ok)
                StatusText.Text = $"强制更新失败：{UpdateService.Instance.LastError ?? "未知错误"}";
            else
                StatusText.Text = "安装包已启动，程序即将退出完成升级…";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"强制更新失败: {ex.Message}";
            LogService.Log($"强制测试更新异常: {ex.Message}", "更新");
        }
        finally
        {
            UpdateService.Instance.DownloadProgressChanged -= OnProgress;
            CheckUpdateButton.IsEnabled = ForceUpdateButton.IsEnabled = true;
        }
    }

    private async System.Threading.Tasks.Task RunUpdateAsync(bool force)
    {
        try
        {
            StatusText.Text = force ? "强制测试更新：检查中…" : "检查更新中…";
            CheckUpdateButton.IsEnabled = ForceUpdateButton.IsEnabled = false;

            var has = await UpdateService.Instance.CheckForUpdatesAsync(force);
            if (!has)
            {
                StatusText.Text = force
                    ? "强制测试：远端 Release 可用但无更新动作，或无资产"
                    : "当前已是最新版本";
                return;
            }

            StatusText.Text = $"发现新版本 {UpdateService.Instance.LatestVersion}，开始下载…";

            // ★ 安装（下载）前先提醒关闭杀毒软件，避免又被火绒隔离 SBtools.dll 导致回滚
            if (!await MainWindow.ConfirmInstallBeforeUpdateAsync())
            {
                StatusText.Text = "已取消更新（请关闭杀毒软件后重试）";
                return;
            }

            // ★ 旧 bug：这里只调 InstallAsync（不下载任何东西），Windows 上永远"没反应"。
            //   正确流程：下载安装包（带进度显示），Windows 下下载完由安装器接管并自动重启。
            void OnProgress(int p) => StatusText.Text = $"下载中… {p}%";
            UpdateService.Instance.DownloadProgressChanged += OnProgress;
            try
            {
                var ok = await UpdateService.Instance.DownloadAsync(silentInstall: false);
                if (!ok)
                    StatusText.Text = $"更新失败：{UpdateService.Instance.LastError ?? "未知错误"}";
                else if (!OperatingSystem.IsWindows())
                    StatusText.Text = "当前平台请到发布页手动安装";
                // Windows：安装器已启动，进程即将退出
            }
            finally { UpdateService.Instance.DownloadProgressChanged -= OnProgress; }
        }
        catch (Exception ex)
        {
            StatusText.Text = $"更新失败: {ex.Message}";
            LogService.Log($"更新页更新失败: {ex.Message}", "更新");
        }
        finally
        {
            CheckUpdateButton.IsEnabled = ForceUpdateButton.IsEnabled = true;
        }
    }
}
