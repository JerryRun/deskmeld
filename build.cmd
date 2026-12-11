@echo off
setlocal
pushd "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%CSC%" exit /b 1
"%CSC%" /nologo /out:tools\RestoreTerminal.exe /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll tools\RestoreTerminal.cs
if errorlevel 1 exit /b 1
tools\RestoreTerminal.exe .
if errorlevel 1 exit /b 1
set "MODE=/target:winexe /win32icon:DeskMeld.ico /out:DeskMeld.exe"
set "EXTRA="
if /i "%~1"=="test" (
    set "MODE=/target:exe /main:DeskMeldTests /out:DeskMeldTests.exe"
    set "EXTRA=tests\DeskMeldTests.cs tests\BrowserSmoke.cs tests\FeedbackRegression.cs"
)
"%CSC%" /nologo /platform:x64 %MODE% /resource:DeskMeld-icon.png,DeskMeld.Logo /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll /reference:System.Xaml.dll /reference:System.Web.Extensions.dll /reference:System.Security.dll /reference:System.Net.WebSockets.dll /reference:System.Net.WebSockets.Client.dll /reference:"%FX%\WPF\UIAutomationClient.dll" /reference:"%FX%\WPF\UIAutomationTypes.dll" /reference:"%FX%\WPF\WindowsBase.dll" /reference:"%FX%\WPF\PresentationCore.dll" /reference:"%FX%\WPF\PresentationFramework.dll" /reference:"%FX%\WPF\WindowsFormsIntegration.dll" /reference:runtime\EasyWindowsTerminalControl.dll /reference:runtime\Microsoft.Terminal.Wpf.dll /reference:runtime\System.Memory.dll DeskMeld.cs DeskMeld.Runtime.cs DeskMeld.AgentApprovals.cs DeskMeld.AssemblyInfo.cs DeskMeld.MemoryPressure.cs DeskMeld.TabIcons.cs DeskMeld.TabIconPaths.cs DeskMeld.BrowserLaunchPage.cs DeskMeld.Bookmarks.cs DeskMeld.BookmarkTree.cs DeskMeld.FloeConfig.cs DeskMeld.FloeSsh.cs DeskMeld.Layout.cs DeskMeld.Terminal.cs DeskMeld.TerminalNotifications.cs DeskMeld.WslShell.cs DeskMeld.TerminalLaunch.cs DeskMeld.TerminalPreferences.cs DeskMeld.TerminalProcess.cs DeskMeld.TerminalSession.cs DeskMeld.TerminalView.cs DeskMeld.TerminalScroll.cs DeskMeld.TerminalLifetime.cs DeskMeld.Launcher.cs %EXTRA%
if errorlevel 1 exit /b 1
if /i "%~1"=="test" (
    copy /y DeskMeld.exe.config DeskMeldTests.exe.config >nul
    DeskMeldTests.exe %2 %3 %4
    if errorlevel 1 exit /b 1
    if not errorlevel 0 exit /b 1
)
popd
