@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe

echo [1/4] Building typer.exe
"%CSC%" /nologo /target:winexe /platform:anycpu /out:typer.exe /win32manifest:typer.manifest /win32icon:typer.ico /r:System.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll Program.cs TypingEngine.cs DesktopGuard.cs
if errorlevel 1 goto fail

echo [2/4] Building EngineCheck.x64.exe
"%CSC%" /nologo /target:exe /platform:x64 /out:EngineCheck.x64.exe /r:System.dll /r:System.Windows.Forms.dll EngineCheck.cs TypingEngine.cs
if errorlevel 1 goto fail

echo [3/4] Building EngineCheck.x86.exe
"%CSC%" /nologo /target:exe /platform:x86 /out:EngineCheck.x86.exe /r:System.dll /r:System.Windows.Forms.dll EngineCheck.cs TypingEngine.cs
if errorlevel 1 goto fail

echo [4/4] Building qa-desktop.exe
"%CSC%" /nologo /target:exe /platform:anycpu /out:qa-desktop.exe /r:System.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll qa-desktop.cs
if errorlevel 1 goto fail

echo.
echo Build complete. Main program: typer.exe
exit /b 0

:fail
echo.
echo Build failed. Check the error messages above.
exit /b 1
