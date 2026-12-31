[Setup]
AppId=OneManShow
AppName=CueWeave
AppVersion=0.1.0
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\OneManShow
OutputDir=out
OutputBaseFilename=OneManShow-Setup
Compression=lzma2
SolidCompression=yes
[Files]
Source: "out\win-x64\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
[Icons]
Name: "{autoprograms}\CueWeave"; Filename: "{app}\OneManShow.Tray.exe"; WorkingDir: "{app}"
