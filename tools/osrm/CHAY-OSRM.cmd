@echo off
setlocal
rem =====================================================================
rem  CHAY MAY CHU DINH TUYEN OSRM (XE MAY) TREN MAY - BloodDispatch muc 6.6
rem
rem  Can: Docker Desktop dang chay.
rem  Lan dau: tai ban do Viet Nam (vai tram MB) va xu ly mat mot luc.
rem  Cac lan sau: chay ngay.
rem  Doi xe_may.lua thi xoa thu muc data\ roi chay lai de xu ly lai.
rem =====================================================================

cd /d "%~dp0"
set "IMG=ghcr.io/project-osrm/osrm-backend:v6.0.0"
set "PORT=5050"
set "PBF=data\vietnam-latest.osm.pbf"

where docker >nul 2>nul
if errorlevel 1 (
  echo [LOI] Khong tim thay lenh docker. Cai va mo Docker Desktop truoc.
  goto :loi
)
docker info >nul 2>nul
if errorlevel 1 (
  echo [LOI] Docker Desktop chua chay. Mo Docker Desktop, doi no bao "running" roi chay lai.
  goto :loi
)

if not exist data mkdir data

if not exist "%PBF%" (
  echo [1/4] Tai ban do Viet Nam tu Geofabrik...
  curl -L --fail -o "%PBF%.tmp" https://download.geofabrik.de/asia/vietnam-latest.osm.pbf
  if errorlevel 1 (
    del /q "%PBF%.tmp" 2>nul
    echo [LOI] Tai that bai. Kiem tra mang roi chay lai.
    goto :loi
  )
  move /y "%PBF%.tmp" "%PBF%" >nul
)

if not exist "data\vietnam-latest.osrm.cell_metrics" (
  echo [2/4] osrm-extract voi ho so xe may...
  docker run --rm -t -v "%CD%\data:/data" -v "%CD%\xe_may.lua:/opt/xe_may.lua" %IMG% osrm-extract -p /opt/xe_may.lua /data/vietnam-latest.osm.pbf
  if errorlevel 1 (
    echo [LOI] osrm-extract that bai. Neu bao "Killed": tang RAM cho Docker Desktop
    echo       ^(Settings - Resources^) roi chay lai.
    goto :loi
  )
  echo [3/4] osrm-partition...
  docker run --rm -t -v "%CD%\data:/data" %IMG% osrm-partition /data/vietnam-latest.osrm
  if errorlevel 1 goto :loi
  echo [4/4] osrm-customize...
  docker run --rm -t -v "%CD%\data:/data" %IMG% osrm-customize /data/vietnam-latest.osrm
  if errorlevel 1 goto :loi
)

echo.
echo OSRM dang chay tai http://localhost:%PORT%/  - Ctrl+C de dung.
echo Thu: http://localhost:%PORT%/table/v1/driving/106.66,10.757;106.70,10.78?sources=0
echo.
docker run --rm -t -p %PORT%:5000 -v "%CD%\data:/data" %IMG% osrm-routed --algorithm mld --max-table-size 1000 /data/vietnam-latest.osrm
goto :eof

:loi
echo.
pause
exit /b 1
