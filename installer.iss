; 版本号：CI 传 /DAppVersion=x.y.z；本地构建默认值
#ifndef AppVersion
  #define AppVersion "0.10.0"
#endif

[Setup]
AppName=Vael
AppVersion={#AppVersion}
AppPublisher=Vael
DefaultDirName={autopf}\Vael
DefaultGroupName=Vael
UninstallDisplayIcon={app}\SBtools.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
LicenseFile=LICENSE.txt
PrivilegesRequired=lowest
OutputDir=.\publish\installer
OutputBaseFilename=Vael_Setup_v{#AppVersion}
SetupIconFile=Assets\app.ico
ArchitecturesInstallIn64BitMode=x64
; ★ 始终显示「选择安装位置」页。Inno 默认 DisableDirPage=auto：检测到已安装旧版本时
;   会把路径页藏掉（升级就改不了目录）→ 这里强制显示，手动装/换盘装/便携装都能自己选路径。
DisableDirPage=no
; 注：曾经加过 AppMutex=Vael_SingleInstance_Mutex 想"等旧进程退出"，实测反效果：
;   安装器启动时会话检测到互斥体仍存在 → 弹"Vael is currently running" → 静默模式下
;   默认选 Cancel 直接退出（exit 1），自动更新 100% 失败。已在 UpdateService 里让本进程
;   启动安装器后 300ms 内退出（早于安装器写文件），不再需要 AppMutex。

[Languages]
; 注：CI 的 choco Inno 不带中文语言文件，用自带 Default.isl 保证可编译
; （静默升级 /VERYSILENT 下语言界面用户不可见；自定义中文字符串仍生效）
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加图标:"

[Files]
Source: "publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Vael"; Filename: "{app}\SBtools.exe"
Name: "{group}\卸载Vael"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Vael"; Filename: "{app}\SBtools.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\SBtools.exe"; Description: "立即启动"; Flags: nowait postinstall skipifsilent

[Code]
var
  AvNoticePage: TWizardPage;

// ★ 安装前提示页：先关闭杀毒软件/加信任区，否则火绒会在安装中隔离 SBtools.dll 导致回滚
procedure InitializeWizard;
var
  Lbl: TNewStaticText;
begin
  AvNoticePage := CreateCustomPage(wpWelcome, '安装前请先关闭杀毒软件',
    '火绒等安全软件会把 SBtools.dll 误判为病毒，安装时隔离它会导致安装失败并回滚');

  Lbl := TNewStaticText.Create(AvNoticePage);
  Lbl.Parent := AvNoticePage.Surface;
  Lbl.AutoSize := False;
  Lbl.Width := AvNoticePage.SurfaceWidth;
  Lbl.Height := 210;
  Lbl.WordWrap := True;
  Lbl.Caption :=
    '火绒等安全软件会把 SBtools.dll 误判为 HEUR:Trojan/Distool.a。' + #13#10 +
    '安装过程中它一旦被隔离，安装会失败并自动回滚（旧版本仍会保留）。' + #13#10 + #13#10 +
    '请任选其一后再继续：' + #13#10 +
    '  1) 暂时退出火绒：托盘右键火绒图标 → 退出' + #13#10 +
    '  2) 把 Vael 加入信任区：火绒 → 安全设置 → 信任区 → 添加文件夹' + #13#10 +
    '     （选下一步「选择安装位置」里要安装到的目录）' + #13#10 + #13#10 +
    '下一步「选择安装位置」可以自己选安装目录（默认沿用上次位置）。';
end;

function GetRelaunchArgs(): String;
var
  ArgFile: String;
  S: AnsiString;
begin
  Result := '';
  ArgFile := ExpandConstant('{userappdata}\SchoolBusytools\relaunch_args.txt');
  if FileExists(ArgFile) then
  begin
    if LoadStringFromFile(ArgFile, S) then
      Result := Trim(String(S));
    DeleteFile(ArgFile);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
  RelaunchArgs: String;
begin
  // ★ 更新器流程：静默升级（/SILENT 进度条 或 /VERYSILENT 全后台）安装完成后自动重启程序，
  //   并沿用原启动模式（开机静默启动的实例更新后仍静默，不弹主窗口）
  if (CurStep = ssPostInstall) and WizardSilent() then
  begin
    RelaunchArgs := GetRelaunchArgs();
    Exec(ExpandConstant('{app}\SBtools.exe'), RelaunchArgs, '', SW_SHOW, ewNoWait, ResultCode);
  end;
end;

[UninstallDelete]
Type: filesandordirs; Name: "{app}"