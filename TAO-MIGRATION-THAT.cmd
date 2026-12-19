@echo off
rem TẠO MIGRATION THẬT — sinh migration bằng chính dotnet ef (không viết tay), áp vào CSDL rồi kiểm lại tất cả.
rem
rem VÌ SAO: để EF tự sinh thì cả .Designer.cs lẫn AppDbContextModelSnapshot.cs đều do EF viết, khớp từng dòng với mô
rem hình. Bài học mang từ Zenith:
rem   - build ĐỎ thì dừng: "migrations add --no-build" trên bản dựng CŨ sinh ra migration RỖNG;
rem   - migration sinh ra rỗng ngay sau khi build xanh nghĩa là mô hình không đổi: tự gỡ bản rỗng, không để rác lại;
rem   - chống chạy hai cửa sổ cùng lúc bằng tệp .dang-chay.lock (hai lệnh build tranh nhau DLL).
rem Khác Zenith: tên migration GÕ LÚC CHẠY thay vì sửa trong tệp. Gõ lại đúng tên vừa tạo thì được sinh lại, nhưng CHỈ
rem khi đó là migration MỚI NHẤT và CHƯA commit: "migrations remove" luôn gỡ migration cuối, và migration đã commit là
rem của cả nhóm (máy Khánh có thể đã áp vào CSDL) - gỡ nó là làm lệch CSDL hai máy.
rem Không đụng appsettings*.json.
chcp 65001 >nul
setlocal
cd /d "%~dp0"
if not exist "BloodDispatch.sln" ( echo Khong tim thay BloodDispatch.sln - hay de tep nay o thu muc goc blood-dispatch. & pause & exit /b 1 )
echo Thu muc: %CD%
set "MIG=BloodDispatch.Infrastructure\Migrations"
set "EF=--project BloodDispatch.Infrastructure --startup-project BloodDispatch.Api --no-build"
rem User Secrets chỉ được nạp ở môi trường Development. Đặt sẵn để lệnh ef dùng chuỗi kết nối riêng của máy này nếu đã
rem đặt bằng "dotnet user-secrets" - appsettings.json đang trỏ tới SQL Server YUNGLUXX của máy Khánh.
set "ASPNETCORE_ENVIRONMENT=Development"

where git >nul 2>nul
if errorlevel 1 ( echo Chua cai Git. & pause & exit /b 1 )
where dotnet >nul 2>nul
if errorlevel 1 ( echo Chua cai .NET SDK. & pause & exit /b 1 )
dotnet ef --version >nul 2>nul
if errorlevel 1 ( echo Chua cai dotnet-ef. Chay mot lan: dotnet tool install --global dotnet-ef --version 8.0.11 & pause & exit /b 1 )

if exist ".dang-chay.lock" (
  echo DANG CO MOT CUA SO KHAC CHAY TOOL - doi no xong.
  echo Neu chac chan khong co cua so nao, xoa tep .dang-chay.lock roi chay lai.
  pause
  exit /b 1
)

set "TEN="
set /p "TEN=Ten migration - chu cai khong dau va so, vi du ThemHuyLoiGoi: "
if not defined TEN ( echo Da huy. & pause & exit /b 1 )
call :kiem_ten
if errorlevel 1 ( echo Ten vua go khong hop le - chi dung chu cai khong dau, so, gach duoi va bat dau bang chu cai. & pause & exit /b 1 )

call :bo_qua_cuc_bo
echo khoa > .dang-chay.lock
del /q log-build.txt log-build2.txt log-ef-add.txt log-ef-remove.txt log-ef.txt log-ef-model.txt log-test.txt 2>nul

echo [1/6] dotnet build ...
dotnet build BloodDispatch.sln > log-build.txt 2>&1
if errorlevel 1 ( echo BUILD LOI - dung lai, khong sinh gi. Xem log-build.txt & goto :loi )

echo [2/6] kiem tra trung ten ...
call :tim_migration
if "%CO_TRUNG%"=="0" goto :them
if /i not "%CUOI_TEN%"=="%TEN%" ( echo Ten %TEN% trung voi mot migration CU, khong phai migration moi nhat - chon ten khac. & goto :loi )
git ls-files --error-unmatch "%MIG%\%CUOI%.cs" >nul 2>nul
if not errorlevel 1 ( echo Migration %TEN% DA COMMIT - la cua ca nhom, khong go. Chon ten khac cho migration moi. & goto :loi )
echo     %TEN% la migration moi nhat va chua commit - go no de sinh lai ...
set "DICH=0"
if defined TRUOC_CUOI set "DICH=%TRUOC_CUOI%"
rem Lùi CSDL về migration đứng trước phòng khi bản cũ đã lỡ áp, rồi gỡ bằng EF để snapshot cũng được trả lại đúng.
dotnet ef database update %DICH% %EF% > log-ef-remove.txt 2>&1
dotnet ef migrations remove %EF% >> log-ef-remove.txt 2>&1
if not errorlevel 1 goto :da_go
rem EF không gỡ được: chỉ tự xoá tệp khi bản cũ RỖNG (không có lệnh migrationBuilder nào) - khi đó snapshot chưa đổi.
findstr /m /l /c:"migrationBuilder." "%MIG%\%CUOI%.cs" >nul
if not errorlevel 1 ( echo KHONG GO DUOC migration %TEN% co noi dung - xem log-ef-remove.txt & goto :loi )
del /q "%MIG%\%CUOI%.cs" "%MIG%\%CUOI%.Designer.cs"
echo     da xoa tay migration rong %CUOI% >> log-ef-remove.txt
:da_go
dotnet build BloodDispatch.sln > log-build.txt 2>&1
if errorlevel 1 ( echo BUILD LOI sau khi go - dung lai. Xem log-build.txt & goto :loi )

:them
echo [3/6] dotnet ef migrations add %TEN% ...
dotnet ef migrations add %TEN% %EF% > log-ef-add.txt 2>&1
if errorlevel 1 ( echo SINH MIGRATION LOI - xem log-ef-add.txt & goto :loi )
call :tim_migration
if /i not "%CUOI_TEN%"=="%TEN%" ( echo Khong thay tep migration %TEN% vua sinh - xem log-ef-add.txt & goto :loi )
findstr /m /l /c:"migrationBuilder." "%MIG%\%CUOI%.cs" >nul
if not errorlevel 1 goto :co_noi_dung
rem Rỗng ngay sau khi build xanh nghĩa là mô hình không đổi - gỡ bản rỗng để không đẩy rác lên GitHub.
dotnet ef migrations remove %EF% >> log-ef-add.txt 2>&1
if errorlevel 1 del /q "%MIG%\%CUOI%.cs" "%MIG%\%CUOI%.Designer.cs"
echo MO HINH KHONG DOI - khong can migration, da go ban rong %TEN%.
goto :loi

:co_noi_dung
echo [4/6] build lai voi migration moi ...
dotnet build BloodDispatch.sln > log-build2.txt 2>&1
if errorlevel 1 ( echo BUILD LOI - dung lai. Xem log-build2.txt & goto :loi )

echo [5/6] ap vao CSDL + kiem mo hinh ...
set "LOI_CSDL=0"
dotnet ef database update %EF% > log-ef.txt 2>&1
if errorlevel 1 set "LOI_CSDL=1"
set "MO_HINH=Mo hinh khop voi migration."
dotnet ef migrations has-pending-model-changes %EF% > log-ef-model.txt 2>&1
if errorlevel 1 set "MO_HINH=CON THAY DOI MO HINH CHUA CO MIGRATION - xem log-ef-model.txt"

echo [6/6] dotnet test ...
set "TEST=Test xanh."
dotnet test BloodDispatch.sln --no-build > log-test.txt 2>&1
if errorlevel 1 set "TEST=TEST DO - xem log-test.txt"

echo.
echo Da tao migration:
dir /b "%MIG%\%CUOI%*.cs"
echo %MO_HINH%
echo %TEST%
if "%LOI_CSDL%"=="1" (
  echo.
  echo AP VAO CSDL LOI - migration DA tao xong, chi chua ap vao CSDL. Xem log-ef.txt.
  echo Neu may nay khong phai may co SQL Server ten YUNGLUXX, dat chuoi ket noi rieng MOT LAN, vi du:
  echo   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost\SQLEXPRESS;Database=BloodDispatch;Trusted_Connection=True;TrustServerCertificate=True" --project BloodDispatch.Api
  echo roi chay: dotnet ef database update --project BloodDispatch.Infrastructure --startup-project BloodDispatch.Api
)
echo.
echo Xong. Kiem tra xong thi chay DAY-LEN-GITHUB.cmd de dua migration len GitHub.
del /q .dang-chay.lock 2>nul
pause
exit /b 0

:loi
del /q .dang-chay.lock 2>nul
pause
exit /b 1

rem Kiểm tên: ghi ra tệp tạm bằng delayed expansion (ký tự đặc biệt của cmd không bị chạy) rồi so cả dòng.
rem Tên migration thành tên lớp C# nên chỉ nhận chữ cái, số, gạch dưới và phải bắt đầu bằng chữ cái.
:kiem_ten
setlocal EnableDelayedExpansion
> "%TEMP%\bd-ten.txt" echo(!TEN!
endlocal
findstr /r /x /c:"[A-Za-z][A-Za-z0-9_]*" "%TEMP%\bd-ten.txt" >nul
exit /b %ERRORLEVEL%

rem Tìm migration mới nhất (CUOI, phần tên sau mốc giờ là CUOI_TEN), migration đứng trước nó (TRUOC_CUOI) và xem đã có
rem migration trùng tên vừa gõ chưa. Tên tệp bắt đầu bằng mốc yyyyMMddHHmmss nên sắp theo tên là đúng thứ tự thời gian.
:tim_migration
setlocal EnableDelayedExpansion
set "C="
set "T="
set "N="
set "TRUNG=0"
for /f "delims=" %%F in ('dir /b /on "%MIG%\*_*.cs" 2^>nul ^| findstr /v /i /l /c:".Designer.cs" /c:"ModelSnapshot"') do (
  set "T=!C!"
  set "C=%%~nF"
  for /f "tokens=1,* delims=_" %%a in ("%%~nF") do if /i "%%b"=="%TEN%" set "TRUNG=1"
)
if defined C for /f "tokens=1,* delims=_" %%a in ("!C!") do set "N=%%b"
endlocal & set "CUOI=%C%" & set "TRUOC_CUOI=%T%" & set "CO_TRUNG=%TRUNG%" & set "CUOI_TEN=%N%"
exit /b 0

rem Bỏ qua CỤC BỘ (không sửa .gitignore chung): log và khoá chạy không bao giờ lọt vào commit.
:bo_qua_cuc_bo
if not exist ".git\info" exit /b 0
findstr /x /l /c:"# blood-dispatch-tool" ".git\info\exclude" >nul 2>nul
if not errorlevel 1 exit /b 0
>> ".git\info\exclude" echo # blood-dispatch-tool
>> ".git\info\exclude" echo log-*.txt
>> ".git\info\exclude" echo .dang-chay.lock
>> ".git\info\exclude" echo loi-commit.txt
>> ".git\info\exclude" echo DAY-LEN-GITHUB.cmd
>> ".git\info\exclude" echo TAO-MIGRATION-THAT.cmd
>> ".git\info\exclude" echo quet-khoa.ps1
exit /b 0
