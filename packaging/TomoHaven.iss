#ifndef BuildVersion
  #define BuildVersion "0.1.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\app"
#endif
#ifndef OutputFolder
  #define OutputFolder "..\artifacts\dist"
#endif

[Setup]
AppId=TomoHaven.Janicxz.Windows
AppName=TomoHaven
AppVersion={#BuildVersion}
AppPublisher=TomoHaven
AppPublisherURL=https://github.com/Janicxz/TomoHaven
DefaultDirName={localappdata}\Programs\TomoHaven
DefaultGroupName=TomoHaven
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
OutputDir={#OutputFolder}
OutputBaseFilename=TomoHaven-Windows-Setup
UninstallDisplayIcon={app}\TomoHaven.exe
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\TomoHaven"; Filename: "{app}\TomoHaven.exe"; WorkingDir: "{app}"

[Run]
Filename: "{app}\TomoHaven.exe"; Description: "Start TomoHaven"; Flags: nowait postinstall unchecked skipifsilent
