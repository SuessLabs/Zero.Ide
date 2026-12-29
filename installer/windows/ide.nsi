# Zero IDE installer
# Created by Damian SuessLabs
# v1.0.0

# Definitions
!define PRODUCT "Ide"
!define VERSION "${IDE_VERSION}"
!define MUI_ICON "${__FILEDIR__}\..\..\source\Zero.Ide\Assets\zero-logo.ico"
!define MUI_UNICON "${MUI_ICON}"
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "Launch Zero IDE"
!define MUI_FINISHPAGE_RUN_FUNCTION LaunchIde
!define IDE_CAPABILITIES "Software\SuessLabs\Zero\Ide\Capabilities"
!define IDE_FILE_ICON_DIR "file-icons"

# LFG!
Name "Zero IDE ${VERSION}"
OutFile "${OUTPUT}"
!include "common.nsh"

Function LaunchIde
  ; Open the Start menu shortcut through Explorer so the IDE can run in the desktop session.
  ClearErrors

  ExecShell "open" "$WINDIR\explorer.exe" '$\"$SMPROGRAMS\SuessLabs Zero\Zero IDE.lnk$\"'

  ${If} ${Errors}
    MessageBox MB_ICONINFORMATION "Zero IDE was installed. Open Zero IDE from the Start menu."
  ${EndIf}
FunctionEnd

!macro RegisterIdeFileType EXTENSION PROGID DESCRIPTION ICON
  File "${__FILEDIR__}\${IDE_FILE_ICON_DIR}\${ICON}"
  WriteRegStr HKLM "Software\Classes\${PROGID}" "" "${DESCRIPTION}"
  WriteRegStr HKLM "Software\Classes\${PROGID}\DefaultIcon" "" '$\"$INSTDIR\ide\FileIcons\${ICON}$\",0'
  WriteRegStr HKLM "Software\Classes\${PROGID}\shell\open\command" "" '$\"$INSTDIR\ide\Zero.Ide.exe$\" $\"%1$\"'
  WriteRegStr HKLM "Software\Classes\${EXTENSION}\OpenWithProgids" "${PROGID}" ""
  WriteRegStr HKLM "${IDE_CAPABILITIES}\FileAssociations" "${EXTENSION}" "${PROGID}"

  ; Provide a default for unclaimed extensions. Windows manages per-user choices.
  ReadRegStr $0 HKCR "${EXTENSION}" ""
  ${If} $0 == ""
    WriteRegStr HKLM "Software\Classes\${EXTENSION}" "" "${PROGID}"
  ${EndIf}
!macroend

!macro UnregisterIdeFileType EXTENSION PROGID ICON
  ReadRegStr $0 HKLM "Software\Classes\${EXTENSION}" ""
  ${If} $0 == "${PROGID}"
    DeleteRegValue HKLM "Software\Classes\${EXTENSION}" ""
  ${EndIf}

  DeleteRegValue HKLM "Software\Classes\${EXTENSION}\OpenWithProgids" "${PROGID}"
  DeleteRegKey /ifempty HKLM "Software\Classes\${EXTENSION}\OpenWithProgids"
  DeleteRegKey /ifempty HKLM "Software\Classes\${EXTENSION}"
  DeleteRegKey HKLM "Software\Classes\${PROGID}"
  Delete "$INSTDIR\ide\FileIcons\${ICON}"
!macroend

; The running IDE starts setup with /WAITPID before closing. Wait before the
; wizard can install either product, so loaded DLLs cannot be replaced too soon.
Function WaitForIdeExit
  ClearErrors
  ${GetParameters} $0
  ${GetOptions} $0 "/WAITPID=" $1

  IfErrors done
  IntOp $0 $1 + 0

  ${If} $0 <= 0
    MessageBox MB_ICONSTOP "The IDE process identifier is invalid." /SD IDOK
    SetErrorLevel 1
    Quit
  ${EndIf}
  
  System::Call 'kernel32::OpenProcess(i 0x100000, i 0, i r0) p.r1 ?e'
  Pop $2
  
  ${If} $1 == 0
    ${If} $2 == 87
      Return ; The IDE has already exited (ERROR_INVALID_PARAMETER).
    ${EndIf}
    MessageBox MB_ICONSTOP "Unable to wait for Zero IDE to close. Close it and run this installer again." /SD IDOK
    SetErrorLevel 1
    Quit
  ${EndIf}

  System::Call 'kernel32::WaitForSingleObject(p r1, i 120000) i.r2'
  System::Call 'kernel32::CloseHandle(p r1)'

  ${If} $2 != 0
    MessageBox MB_ICONSTOP "Zero IDE did not close. Close it and run this installer again." /SD IDOK
    SetErrorLevel 1
    Quit
  ${EndIf}

done:
FunctionEnd

; Evaluate the PATH option before running the embedded CLI setup.
Section "Add Zero CLI to the system PATH (open a new terminal)" Path
SectionEnd

Section "Zero IDE and Zero CLI (required)" Core
  SectionIn RO
  Call ValidateRoot

  InitPluginsDir
  SetOutPath "$PLUGINSDIR"

  File /oname=Zero.Cli-Setup.exe "${CLI_SETUP}"
  
  StrCpy $1 ""
  SectionGetFlags ${Path} $0
  IntOp $0 $0 & ${SF_SELECTED}

  ${If} $0 != 0
    StrCpy $1 "/ADDPATH=1"
  ${EndIf}
  
  ExecWait '$\"$PLUGINSDIR\Zero.Cli-Setup.exe$\" /S $1 /D=$INSTDIR' $0
  
  ${If} $0 != 0
    MessageBox MB_ICONSTOP "CLI installation failed. IDE installation cannot continue." /SD IDOK
    SetErrorLevel 1
    Quit
  ${EndIf}

  IfFileExists "$INSTDIR\bin\zero.exe" +4
    MessageBox MB_ICONSTOP "The required CLI was not found in the selected installation folder." /SD IDOK
    SetErrorLevel 1
    Quit

  SetOutPath "$INSTDIR"
  File /r "${STAGE}\ide\*"

  ; Retire the previous bundled language packages on upgrades to avoid duplicate extensions.
  ReadRegStr $0 HKLM "Software\SuessLabs\Zero\Ide" "InstallLocation"
  ${If} $0 == $INSTDIR
    Delete "$INSTDIR\ide\Nsis.addin.xml"
    Delete "$INSTDIR\ide\ZeroCompiler.addin.xml"
    Delete "$INSTDIR\ide\Zero.Ide.Addins.Nsis.dll"
    Delete "$INSTDIR\ide\Zero.Ide.Addins.ZeroCompiler.dll"
  ${EndIf}

  CreateDirectory "$SMPROGRAMS\SuessLabs Zero"
  SetOutPath "$INSTDIR\ide"
  
  CreateShortcut "$SMPROGRAMS\SuessLabs Zero\Zero IDE.lnk" "$INSTDIR\ide\Zero.Ide.exe"
  !insertmacro RegisterProduct

  WriteRegStr HKLM "${IDE_CAPABILITIES}" "ApplicationName" "Zero IDE"
  WriteRegStr HKLM "${IDE_CAPABILITIES}" "ApplicationDescription" "Open Zero solutions, projects, and source files."

  SetOutPath "$INSTDIR\ide\FileIcons"
  !insertmacro RegisterIdeFileType ".zero" "SuessLabs.Zero.Solution" "Solution file" "zero-solution.ico"
  !insertmacro RegisterIdeFileType ".zproj" "SuessLabs.Zero.Project" "Project file" "zero-project.ico"
  !insertmacro RegisterIdeFileType ".nsisproj" "SuessLabs.Zero.NsisProject" "NSIS project" "zero-project.ico"
  !insertmacro RegisterIdeFileType ".zasm" "SuessLabs.Zero.Assembly" "Zero Assembly Language" "zero-assembly.ico"
  !insertmacro RegisterIdeFileType ".zsrc" "SuessLabs.Zero.Source" "Zero Programming Language" "zero-source.ico"

  WriteRegStr HKLM "Software\RegisteredApplications" "Zero IDE" "${IDE_CAPABILITIES}"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd

Section "Uninstall"

  ; Remove registered files
  !insertmacro UnregisterIdeFileType ".zero" "SuessLabs.Zero.Solution" "zero-solution.ico"
  !insertmacro UnregisterIdeFileType ".zproj" "SuessLabs.Zero.Project" "zero-project.ico"
  !insertmacro UnregisterIdeFileType ".nsisproj" "SuessLabs.Zero.NsisProject" "zero-project.ico"
  !insertmacro UnregisterIdeFileType ".zasm" "SuessLabs.Zero.Assembly" "zero-assembly.ico"
  !insertmacro UnregisterIdeFileType ".zsrc" "SuessLabs.Zero.Source" "zero-source.ico"
  RMDir "$INSTDIR\ide\FileIcons"
  DeleteRegValue HKLM "Software\RegisteredApplications" "Zero IDE"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'

  ; Remove links and installer folders
  Delete "$SMPROGRAMS\SuessLabs Zero\Zero IDE.lnk"
  RMDir "$SMPROGRAMS\SuessLabs Zero"
  !include "${STAGE}\uninstall-ide.nsh"
  !insertmacro UnregisterProduct
SectionEnd
