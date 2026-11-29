@echo off
rem Builds DisplayProfiles.exe with the C# compiler that ships with Windows (.NET Framework 4.8). No SDK needed.
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /out:DisplayProfiles.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Xml.dll /r:System.Core.dll /r:System.Web.Extensions.dll *.cs
