; Island's setup, for Inno Setup 7. scripts\package.ps1 builds it and passes Version, Source and Output.
; The other names can be replaced to try a setup without touching a real installation.
#ifndef Id
  #define Id "Island"
#endif
#ifndef Data
  #define Data "{localappdata}\Island"
#endif
#ifndef RunKey
  #define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"
#endif
#ifndef Compression
  #define Compression "lzma2/max"
#endif
#define Program "Island.Desktop.exe"

[Setup]
AppId={#Id}
AppName=Island
AppVersion={#Version}
AppVerName=Island {#Version}
AppPublisher=Island
VersionInfoVersion={#Version}
VersionInfoProductName=Island
VersionInfoDescription=Island Setup
; For the current user only, so it needs no administrator rights.
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\Island
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
MinVersion=10.0.22000
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; The code below closes Island the same way as its own Exit command.
CloseApplications=no
OutputDir={#Output}
OutputBaseFilename={#Id}-Setup-{#Version}
SetupIconFile=..\assets\island.ico
WizardStyle=modern dynamic
WizardImageFile=..\assets\setup.png
WizardImageFileDynamicDark=..\assets\setup.png
WizardSmallImageFile=..\assets\island.png
WizardSmallImageFileDynamicDark=..\assets\island.png
UninstallDisplayName=Island
UninstallDisplayIcon={app}\{#Program}
Compression={#Compression}
SolidCompression=yes

[Messages]
WizardSelectTasks=Install Island
SelectTasksDesc=It is installed for you only and needs no administrator rights.
SelectTasksLabel2=Island is always in the Start menu. Would you also like it here?
FinishedHeadingLabel=Island is ready
FinishedLabel=Island is installed. It sits at the top of your screen, and its icon is near the clock.
FinishedLabelNoIcons=Island is installed. It sits at the top of your screen, and its icon is near the clock.
ClickFinish=Starting with Windows, music, Claude Code and everything else are choices in Island's settings.

[Tasks]
Name: desktop; Description: "Put Island on the desktop"; Flags: unchecked

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\{#Id}"; Filename: "{app}\{#Program}"
Name: "{userdesktop}\{#Id}"; Filename: "{app}\{#Program}"; Tasks: desktop

[Run]
Filename: "{app}\{#Program}"; Description: "Open Island"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurPageChanged(Page: Integer);
begin
  if Page = wpSelectTasks then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
end;

const
  WM_CLOSE = $10;
  StillOpen = 'Island is still open. Exit it with its icon near the clock, then try again.';

{ The names come from ShellWindow.cs and SingleInstance.cs. }
function CloseIsland: Boolean;
var
  Tries: Integer;
begin
  Tries := 0;
  while CheckForMutexes('Local\Island.Desktop.Instance') and (Tries < 100) do
  begin
    if Tries mod 20 = 0 then
      PostMessage(FindWindowByWindowName('Island.Shell'), WM_CLOSE, 0, 0);
    Sleep(100);
    Tries := Tries + 1;
  end;
  Result := Tries < 100;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  if not CloseIsland then
    Result := StillOpen;
end;

procedure RemoveData;
var
  Folder: String;
  Names: TArrayOfString;
  I: Integer;
begin
  Folder := ExpandConstant('{#Data}');
  Names := ['settings.json', 'settings.previous.json', 'settings.invalid.json', 'reminders.bin', 'notes.bin', 'clips.bin', 'calendar.bin'];
  for I := 0 to GetArrayLength(Names) - 1 do
    DeleteFile(Folder + '\' + Names[I]);
  DelTree(Folder + '\player', True, True, True);
  DelTree(Folder + '\blocker', True, True, True);
  RemoveDir(Folder); { Only when nothing else is in it. }
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Code: Integer;
  Entry: String;
begin
  if Step = usUninstall then
  begin
    if not CloseIsland then
    begin
      SuppressibleMsgBox(StillOpen, mbError, MB_OK, IDOK);
      Abort;
    end;

    { Hooks that start a removed program would fail in every Claude Code session. }
    if not Exec(ExpandConstant('{app}\island.exe'), 'claude --uninstall', '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
      if SuppressibleMsgBox('Island could not take itself out of Claude Code''s settings file. Claude Code would then try to start a program that is gone.'
        + #13#10#13#10 + 'Remove Island anyway?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) <> IDYES then
        Abort;

    if RegQueryStringValue(HKEY_CURRENT_USER, '{#RunKey}', 'Island', Entry)
      and (CompareText(Entry, ExpandConstant('"{app}\{#Program}"')) = 0) then
      RegDeleteValue(HKEY_CURRENT_USER, '{#RunKey}', 'Island');
  end;

  if Step = usPostUninstall then
    if (ExpandConstant('{param:RemoveData|no}') = 'yes') or
      (SuppressibleMsgBox('Also delete your Island settings, notes, reminders, saved clips and the sign-in of the music players?',
        mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES) then
      RemoveData;
end;
