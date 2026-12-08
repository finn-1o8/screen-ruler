@echo off
rem Builds ..\ScreenRuler.exe with the C# compiler that ships with Windows.
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /win32manifest:"%~dp0app.manifest" /win32icon:"%~dp0ScreenRuler.ico" /resource:"%~dp0ScreenRuler.ico",app.ico /out:"%~dp0..\ScreenRuler.exe" /r:System.Windows.Forms.dll,System.Drawing.dll "%~dp0ScreenRuler.cs"
