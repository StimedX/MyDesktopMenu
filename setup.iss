#define MyAppName "MyDesktopMenu"
#ifndef MyAppVersion
  #define MyAppVersion "1.7.5"
#endif
#define MyAppExeName "MyDesktopMenu.exe"
#define WinUIOut "winui\bin\Release\net8.0-windows10.0.19041.0\win-x64"

[Setup]
AppId={{D3A7B9C4-5E21-4F6A-9C8D-1B2E3F4A5B6C}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher=MyDesktopMenu
DefaultDirName={localappdata}\Programs\MyDesktopMenu
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
UsePreviousAppDir=yes
OutputDir=dist
OutputBaseFilename=MyDesktopMenu-Setup-{#MyAppVersion}
SetupIconFile=assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
MinVersion=10.0.17764
CloseApplications=no
RestartApplications=no

[Languages]
Name: "chs"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Files]
Source: "{#WinUIOut}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"

[InstallDelete]
Type: filesandordirs; Name: "{localappdata}\Programs\DesktopOrganizer"
Type: files; Name: "{autoprograms}\桌面收纳.lnk"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "DesktopOrganizer"; Flags: deletevalue

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: postinstall nowait skipifsilent shellexec
Filename: "{app}\{#MyAppExeName}"; Flags: nowait shellexec; Check: WantRestartApp

[UninstallRun]
Filename: "{cmd}"; Parameters: "/c reg delete ""HKCU\Software\Microsoft\Windows\CurrentVersion\Run"" /v MyDesktopMenu /f"; Flags: runhidden; RunOnceId: DelAutoStart
Filename: "{cmd}"; Parameters: "/c reg delete ""HKCU\Software\Microsoft\Windows\CurrentVersion\Run"" /v DesktopOrganizer /f"; Flags: runhidden; RunOnceId: DelAutoStartLegacy
Filename: "{cmd}"; Parameters: "/c reg add ""HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"" /v HideIcons /t REG_DWORD /d 0 /f"; Flags: runhidden; RunOnceId: ResetHideIcons

[Code]
function OpenEvent(dwDesiredAccess: DWORD; bInheritHandle: LongBool; lpName: AnsiString): THandle;
  external 'OpenEventA@kernel32.dll stdcall';
function SetEvent(hEvent: THandle): LongBool;
  external 'SetEvent@kernel32.dll stdcall';
function CloseHandle(hObject: THandle): LongBool;
  external 'CloseHandle@kernel32.dll stdcall';

procedure CloseRunningApp();
var
  H: THandle;
begin
  H := OpenEvent($0002, False, 'Local\DesktopOrganizer.Exit');
  if H <> 0 then
  begin
    SetEvent(H);
    CloseHandle(H);
    Sleep(2000);
  end;
end;

function HasDotNet8Desktop(): Boolean;
var
  Names: TArrayOfString;
  I: Integer;
  Rec: TFindRec;
begin
  Result := False;
  if RegGetValueNames(HKLM64, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App', Names) then
    for I := 0 to GetArrayLength(Names) - 1 do
      if Copy(Names[I], 1, 2) = '8.' then
      begin
        Result := True;
        Exit;
      end;
  if FindFirst('C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App\8.0.*', Rec) then
  begin
    FindClose(Rec);
    Result := True;
  end;
end;

function HasWasdk27(): Boolean;
var
  Tmp, Content: AnsiString;
  Code: Integer;
begin
  Result := False;
  Tmp := ExpandConstant('{tmp}\wasdkchk.txt');
  if Exec('powershell.exe',
    '-NoProfile -Command "$p = Get-AppxPackage -Name Microsoft.WindowsAppRuntime.2 | Where-Object { ([version]$_.Version).Major -eq 2 -and ([version]$_.Version).Minor -ge 7 }; Set-Content -Path ''' + Tmp + ''' -Value ([bool]$p)"',
    '', SW_HIDE, ewWaitUntilTerminated, Code) then
    if LoadStringFromFile(Tmp, Content) then
      Result := Trim(String(Content)) = 'True';
end;

function FetchAndRun(const Url, FileName, Args: String): Boolean;
var
  Path: String;
  Code: Integer;
begin
  Result := False;
  Path := ExpandConstant('{tmp}\') + FileName;
  if not Exec('curl.exe', '-L --retry 2 -o "' + Path + '" "' + Url + '"', '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Exit;
  if Code <> 0 then
    Exit;
  if not Exec(Path, Args, '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Exit;
  Result := Code = 0;
end;

function EnsureRuntimes(): Boolean;
begin
  Result := True;
  if not HasDotNet8Desktop() then
  begin
    if not WizardSilent() then
      if MsgBox('本机缺少 .NET 8 桌面运行时，安装程序需要联网下载并安装（约 60 MB）。是否继续？', mbConfirmation, MB_YESNO) <> IDYES then
      begin
        Result := False;
        Exit;
      end;
    FetchAndRun('https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe', 'windowsdesktop-runtime-8.0-win-x64.exe', '/install /quiet /norestart');
    if not HasDotNet8Desktop() then
    begin
      MsgBox('未能安装 .NET 8 桌面运行时。请联网后重试，或手动安装该运行时后再运行本安装程序。', mbError, MB_OK);
      Result := False;
      Exit;
    end;
  end;
  if not HasWasdk27() then
  begin
    if not WizardSilent() then
      if MsgBox('本机缺少 Windows App SDK 2.7 运行时，安装程序需要联网下载并安装（约 70 MB）。是否继续？', mbConfirmation, MB_YESNO) <> IDYES then
      begin
        Result := False;
        Exit;
      end;
    FetchAndRun('https://aka.ms/windowsappsdk/2.7/2.7.0/windowsappruntimeinstall-x64.exe', 'WindowsAppRuntimeInstall-x64.exe', '/quiet /norestart');
    if not HasWasdk27() then
    begin
      MsgBox('未能安装 Windows App SDK 2.7 运行时。请联网后重试，或手动安装该运行时后再运行本安装程序。', mbError, MB_OK);
      Result := False;
      Exit;
    end;
  end;
end;

function InitializeSetup(): Boolean;
begin
  CloseRunningApp();
  Result := EnsureRuntimes();
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    CloseRunningApp();
end;

function WantRestartApp(): Boolean;
begin
  Result := ExpandConstant('{param:restartapp|0}') = '1';
end;