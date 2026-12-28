@echo off
setlocal EnableDelayedExpansion
title BloodDispatch - chay demo
rem =====================================================================
rem  CHAY DEMO: bam dup tep nay de mo API + may ao + app.
rem
rem  1. Kiem tra cong cu va SQL Server.
rem  2. Hoi co dua du lieu ve trang thai demo khong (CHUAN-BI-DEMO.sql).
rem  3. Mo API o cua so rieng, cho den khi API tra loi.
rem  4. Mo may ao Android neu chua mo, cho khoi dong xong.
rem  5. flutter run (lan dau build lau, cac lan sau nhanh hon).
rem  Khong sua ma nguon, khong day gi len GitHub.
rem =====================================================================

cd /d "%~dp0"
set "MAYCHU=localhost\SQLEXPRESS01"
set "DICHVU=MSSQL$SQLEXPRESS01"
set "API=http://localhost:5057/swagger/index.html"

set "SDK=%LOCALAPPDATA%\Android\Sdk"
if defined ANDROID_HOME if exist "%ANDROID_HOME%\platform-tools\adb.exe" set "SDK=%ANDROID_HOME%"
set "PATH=%SDK%\platform-tools;%SDK%\emulator;%PATH%"

echo.
echo [1/5] Kiem tra cong cu ...
if not exist "BloodDispatch.Api\BloodDispatch.Api.csproj" ( echo [LOI] Tep nay phai nam o thu muc goc blood-dispatch. & goto :loi )
where dotnet >nul 2>nul
if errorlevel 1 ( echo [LOI] Khong tim thay dotnet. & goto :loi )
where flutter >nul 2>nul
if errorlevel 1 ( echo [LOI] Khong tim thay flutter. & goto :loi )
where adb >nul 2>nul
if errorlevel 1 ( echo [LOI] Khong tim thay adb trong %SDK% & goto :loi )
where emulator >nul 2>nul
if errorlevel 1 ( echo [LOI] Khong tim thay emulator trong %SDK% & goto :loi )
if not exist "BloodDispatch.Mobile\android\app\google-services.json" ( echo [LOI] Thieu BloodDispatch.Mobile\android\app\google-services.json & goto :loi )

rem Chi kiem dich vu khi may co dung ten nay (may khac co the dat ten khac).
sc query "%DICHVU%" >nul 2>nul
if errorlevel 1 goto :sql_xong
sc query "%DICHVU%" | find "RUNNING" >nul
if not errorlevel 1 goto :sql_xong
echo       SQL Server dang tat, thu bat len ...
net start "%DICHVU%" >nul 2>nul
if not errorlevel 1 goto :sql_xong
echo [LOI] Khong bat duoc SQL Server. Mo Services, tim "SQL Server (SQLEXPRESS01)",
echo       bam Start roi chay lai tep nay.
goto :loi
:sql_xong

echo.
echo [2/5] Du lieu demo
where sqlcmd >nul 2>nul
if errorlevel 1 (
  echo       May khong co sqlcmd: neu can, tu chay tools\demo\CHUAN-BI-DEMO.sql trong SSMS.
  goto :dulieu_xong
)
echo       Dua du lieu ve trang thai demo: dong loi goi cu, nguoi hien san sang lai.
set "TRALOI="
set /p "TRALOI=      Go C roi Enter = co. Chi Enter = bo qua (vua chay trong SSMS roi): "
if /i not "%TRALOI%"=="C" goto :dulieu_xong
sqlcmd -S "%MAYCHU%" -E -C -I -b -W -i "tools\demo\CHUAN-BI-DEMO.sql"
if errorlevel 1 (
  echo [CHU Y] Khong chay duoc bang sqlcmd. Mo tools\demo\CHUAN-BI-DEMO.sql trong SSMS
  echo         va bam Execute, roi bam phim bat ky de chay tiep.
  pause >nul
)
:dulieu_xong

echo.
echo [3/5] API
call :api_ok
if not errorlevel 1 (
  echo       API dang chay san.
  goto :api_xong
)
start "API BloodDispatch - DUNG DONG CUA SO NAY" /d "%~dp0BloodDispatch.Api" cmd /k dotnet run --launch-profile http
echo       Dang cho API khoi dong ...
set /a DEM=0
:api_cho
call :api_ok
if not errorlevel 1 (
  echo       API da chay: http://localhost:5057/swagger
  goto :api_xong
)
set /a DEM+=1
if %DEM% geq 60 (
  echo [LOI] API chua tra loi sau khoang 3 phut. Xem dong loi trong cua so API.
  goto :loi
)
call :nghi
goto :api_cho
:api_xong

echo.
echo [4/5] May ao Android
call :tim_may
if defined MAY goto :cho_khoi_dong

rem Dong thong bao cua emulator co dau cach, ten may ao thi khong: bo dong co dau cach.
set /a SO=0
for /f "delims=" %%V in ('emulator -list-avds 2^>nul') do (
  set "DONG=%%V"
  if "!DONG: =!"=="!DONG!" (
    set /a SO+=1
    set "AVD!SO!=!DONG!"
    echo       !SO!. !DONG!
  )
)
if %SO%==0 (
  echo [LOI] Chua co may ao nao. Android Studio - Device Manager - Create Device.
  goto :loi
)
set "CHON=1"
if %SO% gtr 1 set /p "CHON=      Go so cua may ao muon mo roi Enter (mac dinh 1): "
set "TEN="
call set "TEN=%%AVD%CHON%%%"
if not defined TEN (
  echo [LOI] Khong co may ao so %CHON%.
  goto :loi
)
echo       Mo may ao %TEN% ...
rem -no-snapshot: khoi dong tu dau. Mo tu trang thai da luu hay bi den man hinh.
start "May ao Android - DUNG DONG" /min emulator -avd %TEN% -no-snapshot

:cho_khoi_dong
set /a DEM=0
:may_cho
call :tim_may
if defined MAY (
  set "XONG="
  for /f "delims=" %%B in ('adb -s !MAY! shell getprop sys.boot_completed 2^>nul') do set "XONG=%%B"
  if "!XONG:~0,1!"=="1" goto :may_xong
)
set /a DEM+=1
if %DEM% geq 80 (
  echo [LOI] May ao chua khoi dong xong sau khoang 4 phut. Bam vao cua so may ao xem
  echo       co bao loi khong, doi hien man hinh chinh roi chay lai tep nay.
  goto :loi
)
call :nghi
goto :may_cho
:may_xong
rem Danh thuc man hinh va giu sang trong luc demo.
adb -s %MAY% shell input keyevent KEYCODE_WAKEUP >nul 2>nul
adb -s %MAY% shell wm dismiss-keyguard >nul 2>nul
adb -s %MAY% shell svc power stayon true >nul 2>nul
echo       May ao san sang: %MAY%
echo       Neu man hinh may ao den: dong may ao roi chay lai tep nay.

echo.
echo [5/5] Mo app. Trong cua so nay: r = tai lai, q = thoat app.
cd BloodDispatch.Mobile
call flutter run -d %MAY%
if errorlevel 1 (
  echo.
  echo [LOI] flutter run bao loi. Chup hoac chep tu dong loi dau tien gui lai.
)
cd ..
echo.
echo API van dang chay o cua so rieng, demo xong thi dong cua so do.
pause
exit /b 0

rem ---------------------------------------------------------------------
:api_ok
curl -s -f -o nul --max-time 3 "%API%" >nul 2>nul
exit /b %errorlevel%

:nghi
ping -n 4 127.0.0.1 >nul
exit /b 0

:tim_may
set "MAY="
for /f "tokens=1,2" %%A in ('adb devices 2^>nul') do (
  set "S=%%A"
  if "%%B"=="device" if "!S:~0,9!"=="emulator-" if not defined MAY set "MAY=%%A"
)
exit /b 0

:loi
echo.
pause
exit /b 1
