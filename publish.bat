@echo off
setlocal
echo Publishing DualSenseFlow standalone single-file Windows executable (win-x64)...
if exist dist rmdir /s /q dist
dotnet publish src\DualSenseFlow\DualSenseFlow.csproj ^
  -c Release ^
  -r win-x64 ^
  --self-contained true ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:IncludeAllContentForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true ^
  -p:DebugType=none ^
  -p:DebugSymbols=false ^
  -o dist

if %ERRORLEVEL% NEQ 0 (
  echo Publish failed with exit code %ERRORLEVEL%.
  exit /b %ERRORLEVEL%
)

echo.
echo Done! Output: dist\DualSenseFlow.exe
echo Run with "dist\DualSenseFlow.exe --minimized" to boot silently in the System Tray.
endlocal
