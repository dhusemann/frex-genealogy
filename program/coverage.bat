@echo off
rem Run coverage.ps1 without changing the machine execution policy.
rem The .ps1 is unsigned, so a plain .\coverage.ps1 is blocked on
rem default Windows settings; Bypass applies to this run only.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0coverage.ps1" %*
exit /b %ERRORLEVEL%
