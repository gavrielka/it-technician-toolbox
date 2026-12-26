Unicode true
Target amd64-unicode
RequestExecutionLevel user
!include "MUI2.nsh"
!define APP "IT Technician Toolbox"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\ITTechnicianToolbox"
Name "${APP} 1.0.0"
OutFile "${OUT}\Toolbox-1.0.0-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\IT Technician Toolbox"
SetCompressor /SOLID lzma
VIProductVersion "1.0.0.0"
VIAddVersionKey "ProductName" "${APP}"
VIAddVersionKey "FileDescription" "${APP} Setup"
VIAddVersionKey "FileVersion" "1.0.0"
VIAddVersionKey "CompanyName" "${APP} Project"
VIAddVersionKey "LegalCopyright" "${APP} Project"
!define MUI_ICON "..\assets\Toolbox.ico"
!define MUI_UNICON "..\assets\Toolbox.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TEXT "Install IT Technician Toolbox for your Windows account. Close any running copies before continuing. The .NET desktop runtime is included.$\r$\n$\r$\nLocation: $LOCALAPPDATA\Programs\IT Technician Toolbox"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!define MUI_UNCONFIRMPAGE_TEXT_TOP "Remove the installed application and its shortcuts? Close Toolbox first. Saved reports, settings and exported files will be kept."
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!ifdef SIGN_ID
!uninstfinalize 'signtool sign /sha1 ${SIGN_ID} /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 "%1"' = 0
!endif

Section "Toolbox and Start menu shortcut" Main
 SectionIn RO
 SetShellVarContext current
 StrCpy $INSTDIR "$LOCALAPPDATA\Programs\IT Technician Toolbox"
 SetOutPath "$INSTDIR"
 SetOverwrite on
 !include "${OUT}\payload.nsh"
 SetOutPath "$INSTDIR"
 WriteUninstaller "$INSTDIR\Uninstall.exe"
 CreateShortcut "$SMPROGRAMS\${APP}.lnk" "$INSTDIR\Toolbox.exe"
 WriteRegStr HKCU "${KEY}" "DisplayName" "${APP}"
 WriteRegStr HKCU "${KEY}" "DisplayVersion" "1.0.0"
 WriteRegStr HKCU "${KEY}" "Publisher" "${APP} Project"
 WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
 WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\Toolbox.exe"
 WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
 WriteRegDWORD HKCU "${KEY}" "NoModify" 1
 WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
SectionEnd

Section /o "Desktop shortcut" Desktop
 CreateShortcut "$DESKTOP\${APP}.lnk" "$INSTDIR\Toolbox.exe"
 WriteRegDWORD HKCU "${KEY}" "DesktopShortcut" 1
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
 !insertmacro MUI_DESCRIPTION_TEXT ${Main} "Windows x64 application, offline runtime, user guide and Start menu shortcut."
 !insertmacro MUI_DESCRIPTION_TEXT ${Desktop} "Add a shortcut for your Windows account."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "Uninstall"
 SetShellVarContext current
 StrCpy $INSTDIR "$LOCALAPPDATA\Programs\IT Technician Toolbox"
 ClearErrors
 Delete "$INSTDIR\Toolbox.exe"
 IfErrors 0 +3
 MessageBox MB_OK|MB_ICONSTOP "Close Toolbox and try uninstalling again."
 Abort
 !include "${OUT}\remove.nsh"
 Delete "$SMPROGRAMS\${APP}.lnk"
 ReadRegDWORD $0 HKCU "${KEY}" "DesktopShortcut"
 StrCmp $0 1 0 +2
 Delete "$DESKTOP\${APP}.lnk"
 DeleteRegKey HKCU "${KEY}"
 Delete "$INSTDIR\Uninstall.exe"
 RMDir "$INSTDIR"
SectionEnd
