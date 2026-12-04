@echo off
chcp 65001 >nul
setlocal EnableDelayedExpansion

cd /d "%~dp0"

echo ==================================================
echo   PUSH CODE SERVER LEN GITHUB (projectzola-server)
echo ==================================================
echo.

where git >nul 2>&1
if errorlevel 1 (
    echo [LOI] Khong tim thay Git. Vui long cai dat Git truoc.
    pause
    exit /b 1
)

for /f "delims=" %%b in ('git rev-parse --abbrev-ref HEAD 2^>nul') do set "BRANCH=%%b"
if "%BRANCH%"=="" (
    echo [LOI] Thu muc hien tai khong phai la Git repository.
    pause
    exit /b 1
)

echo Branch hien tai : %BRANCH%
for /f "delims=" %%r in ('git remote get-url origin 2^>nul') do echo Remote origin   : %%r
echo.

echo --- Trang thai thay doi ---
git status --short
echo.

set "HAS_CHANGES="
for /f "delims=" %%s in ('git status --porcelain') do set "HAS_CHANGES=1"

if not defined HAS_CHANGES (
    echo Khong co file nao thay doi de commit.
    set /p "PUSH_ONLY=Ban co muon push cac commit san co len origin/%BRANCH% khong? (y/N): "
    if /i "!PUSH_ONLY!"=="y" (
        echo.
        echo Dang push len origin/%BRANCH%...
        git push origin "%BRANCH%"
        if errorlevel 1 (
            echo.
            echo [LOI] Push that bai. Thu chay: git pull --rebase origin %BRANCH%
        ) else (
            echo.
            echo [OK] Push thanh cong!
        )
    )
    echo.
    pause
    exit /b 0
)

for /f "delims=" %%t in ('powershell -NoProfile -Command "Get-Date -Format 'yyyy-MM-dd HH:mm'"') do set "NOW=%%t"
set "DEFAULT_MSG=Update server (%NOW%)"

set /p "COMMIT_MSG=Nhap commit message (Enter de dung mac dinh: %DEFAULT_MSG%): "
if "!COMMIT_MSG!"=="" set "COMMIT_MSG=%DEFAULT_MSG%"

echo.
echo [1/3] Dang stage toan bo thay doi (git add -A)...
git add -A
if errorlevel 1 (
    echo [LOI] git add that bai.
    pause
    exit /b 1
)

echo [2/3] Dang commit voi noi dung: "!COMMIT_MSG!"
git commit -m "!COMMIT_MSG!"
if errorlevel 1 (
    echo [LOI] git commit that bai.
    pause
    exit /b 1
)

echo [3/3] Dang push len origin/%BRANCH%...
git push origin "%BRANCH%"
if errorlevel 1 (
    echo.
    echo [LOI] Push that bai! Co the remote co commit moi hoac chua dang nhap GitHub.
    echo Goi y: Chay "git pull --rebase origin %BRANCH%" roi thu lai.
    pause
    exit /b 1
)

echo.
echo ==================================================
echo   [OK] DA PUSH CODE LEN GITHUB THANH CONG!
echo ==================================================
echo.
pause
endlocal
