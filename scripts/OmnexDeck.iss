#define Version "0.8.1"
[Setup]
AppId=akingurel.OmnexDeck
AppName=Omnex Deck
AppVersion={#Version}
AppPublisher=akingurel
AppPublisherURL=https://github.com/akingurel/OmnexDeck
DefaultDirName={localappdata}\Programs\Omnex Deck
PrivilegesRequired=lowest
ArchitecturesAllowed=x64
DisableProgramGroupPage=yes
OutputDir=..\outputs\release
OutputBaseFilename=OmnexDeck-Setup-{#Version}-win-x64
UninstallDisplayIcon={app}\OmnexDeck.exe
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
CloseApplications=no

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\outputs\windows-root-publish\OmnexDeck.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\platform-tools\adb.exe"; DestDir: "{app}\platform-tools"; Flags: ignoreversion
Source: "..\platform-tools\AdbWinApi.dll"; DestDir: "{app}\platform-tools"; Flags: ignoreversion
Source: "..\platform-tools\AdbWinUsbApi.dll"; DestDir: "{app}\platform-tools"; Flags: ignoreversion
Source: "..\platform-tools\NOTICE.txt"; DestDir: "{app}\platform-tools"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Omnex Deck"; Filename: "{app}\OmnexDeck.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\Omnex Deck"; Filename: "{app}\OmnexDeck.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\OmnexDeck.exe"; Description: "{cm:LaunchProgram,Omnex Deck}"; Flags: nowait postinstall skipifsilent
