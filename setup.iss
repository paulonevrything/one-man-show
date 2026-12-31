[Setup]
AppId=StageBraid
AppName=StageBraid
SetupIconFile=Tray\StageBraid.ico
AppVersion=0.1.0
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\StageBraid
OutputDir=out
OutputBaseFilename=StageBraid-Setup
Compression=lzma2
SolidCompression=yes
[Files]
Source: "out\win-x64\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
[Icons]
Name: "{autoprograms}\StageBraid"; Filename: "{app}\StageBraid.Tray.exe"; WorkingDir: "{app}"
