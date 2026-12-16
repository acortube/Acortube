@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"
echo ================================================
echo   Acortube 설치 파일 만들기
echo ================================================
echo.
if exist "src\Acortube\Acortube.csproj" goto have_src
echo 프로그램 소스(src 폴더)가 없어요.
echo 압축 파일을 '모두 압축 풀기'로 새 폴더에 전부 푼 다음 다시 실행해 주세요.
goto fail
:have_src

rem ---- 1. .NET SDK ----
where dotnet >nul 2>nul
if not errorlevel 1 goto have_dotnet
echo .NET SDK 가 없어서 설치할게요 (winget)...
winget install --id Microsoft.DotNet.SDK.10 -e --silent --accept-package-agreements --accept-source-agreements
set "PATH=%PATH%;%ProgramFiles%\dotnet"
where dotnet >nul 2>nul
if not errorlevel 1 goto have_dotnet
echo .NET SDK 를 찾지 못했어요. https://dotnet.microsoft.com/download 에서 .NET 10 SDK 를 설치해 주세요.
goto fail
:have_dotnet

rem ---- 2. 테스트 ----
echo [1/4] 테스트 실행 중...
dotnet test tests\Acortube.Tests -c Release --nologo -v q
if errorlevel 1 goto fail

rem ---- 3. 프로그램 빌드 (실행 파일 하나 + 그림 라이브러리 3개, .NET 포함) ----
echo [2/4] 프로그램 빌드 중... (1~2분 걸려요)
if exist "dist\Acortube" rmdir /s /q "dist\Acortube"
dotnet publish src\Acortube\Acortube.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:DebugType=none --nologo -v q -o dist\Acortube
if not exist "dist\Acortube\Acortube.exe" goto fail
rem 브라우저 확장 (설정 → 브라우저 연동 → [확장 프로그램 폴더 열기]) - 설치판·포터블 모두 실행 파일 옆에.
rem 소스는 이 폴더 옆의 Acortube-Extension (빌드 폴더 _build\v버전 에서 돌리면 두 단계 위)
set "EXT="
if exist "..\Acortube-Extension\manifest.json" set "EXT=..\Acortube-Extension"
if not defined EXT if exist "..\..\Acortube-Extension\manifest.json" set "EXT=..\..\Acortube-Extension"
if not defined EXT (
    echo 브라우저 확장 소스^(Acortube-Extension 폴더^)를 찾지 못했어요. 이 폴더 옆에 두세요.
    goto fail
)
xcopy /e /i /q /y "%EXT%" "dist\Acortube\browser-extension" >nul
if exist "dist\Acortube\browser-extension\.git" rmdir /s /q "dist\Acortube\browser-extension\.git"
if not exist "dist\Acortube\browser-extension\manifest.json" goto fail

rem ---- 4. 버전 ----
for /f "usebackq tokens=3 delims=<>" %%v in (`findstr /r /c:"<Version>" Directory.Build.props`) do set "VER=%%v"
if not defined VER (
    echo 버전 정보를 읽지 못했어요.
    goto fail
)

rem ---- 5. 포터블 zip ----
echo [3/4] 포터블 zip 만드는 중... ^(버전 %VER%^)
if exist "dist\Acortube-%VER%-Portable-win64.zip" del "dist\Acortube-%VER%-Portable-win64.zip"
powershell -NoProfile -Command "Compress-Archive -Path 'dist\Acortube\*' -DestinationPath 'dist\Acortube-%VER%-Portable-win64.zip'"
if errorlevel 1 goto fail

rem ---- 6. Inno Setup 찾기 (없으면 winget 으로 설치) ----
call :find_iscc
if defined ISCC goto have_iscc
echo Inno Setup 이 없어서 설치할게요 (winget)...
winget install --id JRSoftware.InnoSetup -e --silent --accept-package-agreements --accept-source-agreements
call :find_iscc
if defined ISCC goto have_iscc
echo.
echo Inno Setup 을 자동으로 설치하지 못했어요.
echo https://jrsoftware.org/isdl.php 에서 Inno Setup 6 을 설치한 뒤 이 파일을 다시 실행해 주세요.
goto fail
:have_iscc

rem ---- 7. 설치 파일 만들기 ----
echo [4/4] 설치 파일 만드는 중...
"%ISCC%" /Q "/DMyAppVersion=%VER%" "installer\Acortube.iss"
if errorlevel 1 goto fail
if not exist "dist\Acortube-Setup-%VER%.exe" goto fail

echo.
echo 완료!
echo   dist\Acortube-Setup-%VER%.exe          설치 마법사
echo   dist\Acortube-%VER%-Portable-win64.zip  포터블
explorer /select,"%CD%\dist\Acortube-Setup-%VER%.exe"
pause
exit /b 0

:find_iscc
set "ISCC="
for /f "delims=" %%i in ('where ISCC.exe 2^>nul') do if not defined ISCC set "ISCC=%%i"
if not defined ISCC if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
exit /b 0

:fail
echo.
echo 실패했어요. 위에 나온 메시지를 확인해 주세요.
pause
exit /b 1
