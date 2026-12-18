@ECHO OFF
SETLOCAL

SET "ROOT=%~dp0"
SET "BIN=%ROOT%bin\Installer\"
SET "OBJ=%ROOT%obj\Installer\"
SET "SRC=%ROOT%msix\"
SET "EXE=%ROOT%bin\Release\net10.0-windows\win-x64\publish\VivendiRemoteApp.exe"
SET "MSIX=%BIN%VivendiRemoteApp.msix"

SET /P "SIGNARGS="<"%ROOT%SignTool.private.opts" || GOTO :ERROR

IF NOT EXIST "%BIN%" MKDIR "%BIN%" || GOTO :ERROR
IF NOT EXIST "%OBJ%" MKDIR "%OBJ%" || GOTO :ERROR
IF EXIST "%MSIX%" DEL /Q "%MSIX%" || GOTO :ERROR

PUSHD "%ROOT%" || GOTO :ERROR
dotnet publish -c Release -r win-x64 || GOTO :INNER_ERROR
signtool sign %SIGNARGS% "%EXE%" || GOTO :INNER_ERROR
POPD

PUSHD "%SRC%" || GOTO :ERROR
makepri.exe new /ConfigXml "%SRC%PriConfig.xml" /ProjectRoot "%SRC%." /Manifest "%SRC%AppxManifest.xml" /OutputFile "%OBJ%Resources.pri" /Overwrite || GOTO :INNER_ERROR
makeappx.exe build /v /o /id VivendiRemoteApp /nbp /f "%SRC%PackagingLayout.xml" /op "%BIN%." || GOTO :INNER_ERROR
signtool sign %SIGNARGS% "%MSIX%" || GOTO :INNER_ERROR
POPD

EXIT /B 0

:INNER_ERROR
SET "RESULT=%ERRORLEVEL%"
POPD
EXIT /B %RESULT%

:ERROR
EXIT /B %ERRORLEVEL%
