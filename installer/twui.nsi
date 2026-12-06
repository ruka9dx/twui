; twui installer (NSIS 3.x, per-user, no admin rights)
; Stage the distribution layout into ..\dist\ first:
;   dist\twui.exe, dist\twui.exe.config, dist\README.md,
;   dist\system\*.*
; then:  makensis twui.nsi

Unicode true

!define VERSION "vbeta-31"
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
; Finish page: "launch twui" checkbox (checked by
; default). Also covers the update flow: the app
; exits, the installer replaces the files, and this
; relaunches twui.
!define MUI_FINISHPAGE_RUN "$INSTDIR\twui.exe"
!define MUI_FINISHPAGE_RUN_TEXT "twui を起動する"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Japanese"
!insertmacro MUI_LANGUAGE "English"

Section "twui 本体" SecMain
    SectionIn RO
    ; twui may be running: a manual install over a
    ; running copy fails on the locked exe, and in
    ; the updater flow the process can linger after
    ; the app exits. Close it politely first, then
    ; force it if it is still around. twui keeps no
    ; unsaved state (settings persist the moment
    ; they change), so this is safe.
    nsExec::Exec 'taskkill /IM twui.exe'
    Sleep 700
    nsExec::Exec 'taskkill /IM twui.exe /F'
    Sleep 300
    SetOutPath "$INSTDIR"
    File "..\dist\twui.exe"
    File "..\dist\twui.exe.config"
    File "..\dist\README.md"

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

Section "デスクトップにショートカット" SecDesktop
    CreateShortcut "$DESKTOP\twui.lnk" "$INSTDIR\twui.exe"
SectionEnd

Section /o "スタートアップに登録" SecStartup
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "twui" "$INSTDIR\twui.exe"
SectionEnd

LangString DESC_Desktop ${LANG_JAPANESE} "デスクトップに twui のショートカットを作成します。"
LangString DESC_Startup ${LANG_JAPANESE} "Windows の起動時に twui を自動で起動します（現在のユーザーのみ）。"
LangString DESC_Desktop ${LANG_ENGLISH} "Create a twui shortcut on the desktop."
LangString DESC_Startup ${LANG_ENGLISH} "Start twui automatically when Windows starts (current user only)."

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
    !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} $(DESC_Desktop)
    !insertmacro MUI_DESCRIPTION_TEXT ${SecStartup} $(DESC_Startup)
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "Uninstall"
    nsExec::Exec 'taskkill /IM twui.exe'
    Sleep 700
    nsExec::Exec 'taskkill /IM twui.exe /F'
    Sleep 300
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "twui"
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
