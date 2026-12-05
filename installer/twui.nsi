; twui installer (NSIS 3.x, per-user, no admin rights)
; Stage the distribution layout into ..\dist\ first:
;   dist\twui.exe, dist\twui.exe.config, dist\README.md,
;   dist\config\cpt-settings.json, dist\system\*.*
; then:  makensis twui.nsi

Unicode true

!define VERSION "vbeta-25"
!define APPNAME "twui"

Name "${APPNAME} ${VERSION}"
OutFile "..\twui-setup-${VERSION}.exe"
InstallDir "$LOCALAPPDATA\Programs\twui"
InstallDirRegKey HKCU "Software\twui" "InstallDir"
RequestExecutionLevel user
SetCompressor /SOLID lzma

!include "MUI2.nsh"
!define MUI_ICON "..\twui.ico"
!define MUI_UNICON "..\twui.ico"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Japanese"
!insertmacro MUI_LANGUAGE "English"

Section "twui (required)"
    SectionIn RO
    SetOutPath "$INSTDIR"
    File "..\dist\twui.exe"
    File "..\dist\twui.exe.config"
    File "..\dist\README.md"

    ; The user's own CPT settings seed: never
    ; overwrite an existing one on upgrade.
    SetOutPath "$INSTDIR\config"
    SetOverwrite off
    File "..\dist\config\cpt-settings.json"
    SetOverwrite on

    SetOutPath "$INSTDIR\system"
    File /r "..\dist\system\*.*"

    WriteUninstaller "$INSTDIR\uninstall.exe"
    WriteRegStr HKCU "Software\twui" "InstallDir" "$INSTDIR"

    CreateDirectory "$SMPROGRAMS\twui"
    CreateShortcut "$SMPROGRAMS\twui\twui.lnk" "$INSTDIR\twui.exe"
    CreateShortcut "$SMPROGRAMS\twui\Uninstall twui.lnk" "$INSTDIR\uninstall.exe"

    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\twui" "DisplayName" "twui"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\twui" "DisplayVersion" "${VERSION}"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\twui" "Publisher" "ruka9dx"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\twui" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\twui" "DisplayIcon" "$INSTDIR\twui.exe"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\twui" "UninstallString" "$INSTDIR\uninstall.exe"
    WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\twui" "NoModify" 1
    WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\twui" "NoRepair" 1
SectionEnd

Section "Desktop shortcut"
    CreateShortcut "$DESKTOP\twui.lnk" "$INSTDIR\twui.exe"
SectionEnd

Section "Uninstall"
    Delete "$DESKTOP\twui.lnk"
    Delete "$SMPROGRAMS\twui\twui.lnk"
    Delete "$SMPROGRAMS\twui\Uninstall twui.lnk"
    RMDir "$SMPROGRAMS\twui"
    ; The app profile in %LOCALAPPDATA%\twui (login
    ; session and CPT config) is kept on purpose.
    RMDir /r "$INSTDIR"
    DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\twui"
    DeleteRegKey HKCU "Software\twui"
SectionEnd
