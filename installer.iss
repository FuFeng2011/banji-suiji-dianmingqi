; MITNC-1.0 (MIT + No Claude), Copyright (c) 2026 扶风
#define AppName "班级随机点名器"
#define AppVersion "1.0.1"
#ifndef SourceRoot
#define SourceRoot "."
#endif
#ifndef RuntimePath
#define RuntimePath SourceRoot + "\.build-runtime\NDP48-x86-x64-AllOS-ENU.exe"
#endif
#ifndef OutputDir
#define OutputDir SourceRoot + "\.build-output"
#endif

[Setup]
AppId={{A9B3E0C8-6C6D-4A7B-9A21-2B5B6E1F4C10}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=扶风
AppPublisherURL=https://github.com/FuFeng2011/banji-suiji-dianmingqi
AppSupportURL=https://github.com/FuFeng2011/banji-suiji-dianmingqi
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
AllowNoIcons=yes
OutputDir={#OutputDir}
OutputBaseFilename={#AppName}_{#AppVersion}_安装程序
SetupIconFile={#SourceRoot}\src\ClassRollCall\Assets\App.ico
UninstallDisplayIcon={app}\ClassRollCall.exe
Compression=lzma2/ultra64
SolidCompression=yes
PrivilegesRequired=admin
LicenseFile={#SourceRoot}\LICENSE
WizardStyle=modern
MinVersion=6.1sp1

[Languages]
Name: "chs"; MessagesFile: "{#SourceRoot}\tools\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加图标："

[Files]
Source: "{#SourceRoot}\dist\{#AppVersion}\ClassRollCall.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceRoot}\dist\{#AppVersion}\ClassRollCall.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceRoot}\dist\{#AppVersion}\HandyControl.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceRoot}\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "{#RuntimePath}"; DestDir: "{tmp}"; DestName: "NDP48-x86-x64-AllOS-ENU.exe"; Flags: nocompression deleteafterinstall; Check: NeedsDotNet48

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\ClassRollCall.exe"
Name: "{group}\卸载 {#AppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\ClassRollCall.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\ClassRollCall.exe"; Description: "立即运行 {#AppName}"; Flags: postinstall nowait skipifsilent

[Code]
function NeedsDotNet48(): Boolean;
var
  V: Cardinal;
begin
  Result := True;
  if RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', V) and (V >= 528040) then
    Result := False
  else if RegQueryDWordValue(HKLM32, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', V) and (V >= 528040) then
    Result := False;
end;

function InitializeSetup(): Boolean;
var
  WV: TWindowsVersion;
begin
  GetWindowsVersionEx(WV);
  if (WV.Major < 6) or ((WV.Major = 6) and (WV.Minor = 1) and (WV.ServicePackMajor < 1)) then begin
    MsgBox('本程序需要 Windows 7 SP1 或更高版本。请先安装系统 Service Pack 1 和最新更新后重试。', mbError, MB_OK);
    Result := False;
    Exit;
  end;
  Result := True;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
begin
  if (CurStep = ssInstall) and NeedsDotNet48 then begin
    if not Exec(ExpandConstant('{tmp}\NDP48-x86-x64-AllOS-ENU.exe'), '/q /norestart /ChainingPackage "ClassRollCallSetup"', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then begin
      MsgBox('无法启动 .NET Framework 4.8 离线安装程序。请确认具有管理员权限后重试。', mbError, MB_OK);
      Abort;
    end;
    if (ResultCode <> 0) and (ResultCode <> 3010) and (ResultCode <> 1641) then begin
      MsgBox('.NET Framework 4.8 安装未完成（返回代码 ' + IntToStr(ResultCode) + '）。请安装 Windows 最新系统更新后重试。', mbError, MB_OK);
      Abort;
    end;
    if (ResultCode = 3010) or (ResultCode = 1641) then
      MsgBox('.NET Framework 4.8 已安装。建议重启电脑后再运行本程序。', mbInformation, MB_OK);
  end;
  if (CurStep = ssPostInstall) and NeedsDotNet48 then begin
    MsgBox('.NET Framework 4.8 没有成功安装，程序文件未部署完成。请重启电脑后重新安装。', mbError, MB_OK);
    Abort;
  end;
end;