; Makes Culprit-Setup.exe with Inno Setup. GitHub runs this, see .github/workflows/release.yml and tools/make_setup.py.
; It puts one program in one folder and makes a Start menu entry. It needs no admin rights.

#ifndef Version
  #error Say which version it is: /DVersion=1.0.0
#endif

[Setup]
AppId={{CBA0A55F-D331-439E-9193-46E27EAD4E37}
AppName=Culprit
AppVersion={#Version}
AppVerName=Culprit {#Version}
AppPublisher=lwykq
AppPublisherURL=https://github.com/lwykq/culprit
AppSupportURL=https://github.com/lwykq/culprit/issues
AppUpdatesURL=https://github.com/lwykq/culprit/releases
VersionInfoVersion={#Version}
VersionInfoDescription=Culprit setup
DefaultDirName={autopf}\Culprit
DisableWelcomePage=no
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.18362
OutputDir=..\out
OutputBaseFilename=Culprit-Setup
SetupIconFile=..\src\icon.ico
UninstallDisplayIcon={app}\Culprit.exe
UninstallDisplayName=Culprit
LicenseFile=..\LICENSE
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=no

[Messages]
WelcomeLabel2=This puts Culprit on your PC.%n%nIt's one small program in one folder. It needs no admin rights, and you can remove it in the Windows settings like any other app.
FinishedLabel=Done. Culprit sits next to the clock and watches. The next time your PC lags, press Ctrl+Shift+F9.

[Files]
Source: "..\out\Culprit.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Culprit"; Filename: "{app}\Culprit.exe"; Comment: "Your PC lags, you press a key, and it tells you who did it"

[Run]
Filename: "{app}\Culprit.exe"; Description: "Start Culprit now"; Flags: postinstall nowait skipifsilent
; After a quiet update it only comes back if it was running before.
Filename: "{app}\Culprit.exe"; Parameters: "--tray"; Flags: nowait skipifnotsilent; Check: WasRunning

[Code]
var
  Running: Boolean;

function WasRunning: Boolean;
begin
  Result := Running;
end;

{ A program that's still running can't be opened for writing. }
function IsFree(Name: String): Boolean;
var
  Stream: TFileStream;
begin
  Result := not FileExists(Name);
  if Result then
    exit;
  try
    Stream := TFileStream.Create(Name, fmOpenReadWrite);
    Stream.Free;
    Result := True;
  except
  end;
end;

{ It ends by itself when it is asked to. }
function CloseIt: Boolean;
var
  Code, I: Integer;
  Name: String;
begin
  Name := ExpandConstant('{app}\Culprit.exe');
  Running := not IsFree(Name);
  Result := not Running;
  if Result then
    exit;
  Exec(Name, '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Log('Culprit was running, --quit said ' + IntToStr(Code));
  for I := 1 to 40 do
  begin
    Result := IsFree(Name);
    if Result then
      exit;
    Sleep(250);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not CloseIt then
    Result := 'Culprit is still running. Right-click its icon next to the clock, click Quit and try again.';
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Data, Command: String;
begin
  if Step = usUninstall then
  begin
    CloseIt;
    { "Start with Windows", but only when it leads to this folder. }
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Culprit', Command) then
      if Pos(Lowercase(ExpandConstant('{app}')), Lowercase(Command)) > 0 then
      begin
        RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Culprit');
        RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run', 'Culprit');
      end;
  end;
  { Without anybody there to answer, the list stays. }
  Data := ExpandConstant('{userappdata}\Culprit');
  if (Step = usPostUninstall) and DirExists(Data) and not UninstallSilent then
    if SuppressibleMsgBox('Delete the list and the settings too?' + #13#10#13#10 + 'Pick No if you want to install it again later.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
      DelTree(Data, True, True, True);
end;
