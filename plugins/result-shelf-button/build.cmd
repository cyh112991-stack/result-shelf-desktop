@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo .NET Framework 4.8 x64 compiler required.
  popd
  exit /b 1
)
if not exist "bin" mkdir "bin"
"%CSC%" /nologo /codepage:65001 /optimize+ /r:System.Web.Extensions.dll /lib:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF" /r:WindowsBase.dll /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /target:winexe /main:FloatButton /out:bin\ResultShelfButton.exe src\*.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /codepage:65001 /optimize+ /r:System.Web.Extensions.dll /lib:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF" /r:WindowsBase.dll /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /target:exe /main:Snapshot /out:bin\ResultShelfSnapshot.exe src\*.cs
if errorlevel 1 goto failed
popd
exit /b 0
:failed
popd
exit /b 1
