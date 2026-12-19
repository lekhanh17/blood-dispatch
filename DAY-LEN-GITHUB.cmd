@echo off
rem ĐẨY LÊN GITHUB — bấm đúp để đưa thay đổi của BloodDispatch lên GitHub (kho lekhanh17/blood-dispatch).
rem
rem VÌ SAO có tệp này: Claude không push được từ máy của nó, nên bước cuối chạy trên máy này, nơi Git đã đăng nhập sẵn.
rem Kho dùng chung với Khánh nên thứ tự khác bản Zenith ở hai chỗ:
rem   - Kéo commit mới của Khánh về TRƯỚC khi build (chỉ fast-forward, không bao giờ tự merge) để push không bị từ chối
rem     giữa chừng, và build/test chạy trên đúng code sẽ đẩy lên.
rem   - Đang ở nhánh main thì hỏi lại, vì commit sẽ lên thẳng nhánh chính của cả nhóm.
rem Thứ tự an toàn:
rem   1) fetch; GitHub có commit mới thì pull --ff-only; hai bên đã rẽ nhánh thì DỪNG để xử lý tay;
rem   2) build + test - ĐỎ thì dừng, không commit gì;
rem   3) git add -A rồi quet-khoa.ps1 chặn theo TÊN TỆP (khoá Firebase, google-services.json, keystore...) và theo
rem      NỘI DUNG các dòng VỪA THÊM. Không quét cả lịch sử như Zenith: appsettings.json trong lịch sử đã có sẵn Jwt:Key,
rem      quét lịch sử thì lần nào cũng bị chặn. Khoá cũ đó cần đổi riêng;
rem   4) commit (lời commit lấy từ loi-commit.txt nếu Claude soạn sẵn, không thì gõ tay), push.
rem Không đụng cơ sở dữ liệu. Log, lời commit và chính các tool này được bỏ qua CỤC BỘ trong .git\info\exclude
rem (không sửa .gitignore chung) để không lọt vào kho của Khánh. Muốn chia sẻ tool thì xoá các dòng đó trong tệp exclude.
chcp 65001 >nul
setlocal
cd /d "%~dp0"
if not exist "BloodDispatch.sln" ( echo Khong tim thay BloodDispatch.sln - hay de tep nay o thu muc goc blood-dispatch. & pause & exit /b 1 )
if not exist ".git" ( echo Thu muc nay khong phai kho git. & pause & exit /b 1 )
if not exist "quet-khoa.ps1" ( echo Thieu quet-khoa.ps1 canh tep nay - khong push khi chua quet khoa. & pause & exit /b 1 )
where git >nul 2>nul
if errorlevel 1 ( echo Chua cai Git. & pause & exit /b 1 )
where dotnet >nul 2>nul
if errorlevel 1 ( echo Chua cai .NET SDK. & pause & exit /b 1 )
git config user.name >nul 2>nul
if errorlevel 1 ( echo Git chua co ten nguoi commit. Chay mot lan: git config --global user.name "Ten cua ban" va git config --global user.email "email GitHub cua ban" & pause & exit /b 1 )
echo Thu muc: %CD%

rem Chặn chạy chồng: testhost.exe của lần chạy trước (hoặc Visual Studio đang chạy test) giữ DLL trong bin, build lần
rem sau báo MSB3027 "file is locked" - trông như lỗi code nhưng không phải. Kiểm TRƯỚC khi ghi đè log-push.txt.
tasklist /fi "imagename eq testhost.exe" 2>nul | findstr /i "testhost.exe" >nul
if not errorlevel 1 ( echo DANG CO TIEN TRINH TEST KHAC CHAY - testhost.exe. Doi no xong hoac tat trong Task Manager roi chay lai. & pause & exit /b 1 )

call :bo_qua_cuc_bo
echo bat dau %DATE% %TIME% > log-push.txt

for /f %%b in ('git rev-parse --abbrev-ref HEAD') do set "NHANH=%%b"
if "%NHANH%"=="HEAD" ( echo Dang o trang thai detached HEAD - chuyen ve mot nhanh roi chay lai. & pause & exit /b 1 )
echo Nhanh: %NHANH%
echo nhanh %NHANH% >> log-push.txt

if /i "%NHANH%"=="main" (
  echo Ban dang o nhanh main - commit se len THANG nhanh chinh cua kho lekhanh17/blood-dispatch.
  choice /c YN /m "Tiep tuc day thang len main"
  if errorlevel 2 ( echo Da huy. Muon lam nhanh rieng: git switch -c ten-nhanh roi chay lai tep nay. & pause & exit /b 1 )
)

echo [1/5] kiem tra GitHub co commit moi khong ...
git fetch -q origin
if errorlevel 1 ( echo FETCH LOI - kiem tra mang roi chay lai. & echo fetch loi >> log-push.txt & pause & exit /b 1 )
set "CO_REMOTE=0"
set "SAU=0"
set "TRUOC=0"
git rev-parse -q --verify "refs/remotes/origin/%NHANH%" >nul
if errorlevel 1 goto da_kiem_remote
set "CO_REMOTE=1"
for /f %%n in ('git rev-list --count HEAD..origin/%NHANH%') do set "SAU=%%n"
for /f %%n in ('git rev-list --count origin/%NHANH%..HEAD') do set "TRUOC=%%n"
if "%SAU%"=="0" goto da_kiem_remote
if not "%TRUOC%"=="0" ( echo Nhanh %NHANH% o may va tren GitHub da RE NHANH: GitHub co %SAU% commit moi, may co %TRUOC% commit chua day. & echo Chay "git pull --rebase" va xu ly xung dot bang tay, roi chay lai. & echo re nhanh >> log-push.txt & pause & exit /b 1 )
echo     GitHub co %SAU% commit moi - keo ve truoc ...
rem --ff-only: chỉ kéo khi máy chưa có commit riêng, không bao giờ tạo commit merge. Không dùng --autostash: thay đổi
rem đang sửa ở tệp Khánh không đụng thì Git tự giữ nguyên; đụng cùng tệp thì Git từ chối kéo và không mất gì - an toàn
rem hơn để autostash tự trộn rồi để lại dấu xung đột trong code.
git pull -q --ff-only origin %NHANH% >> log-push.txt 2>&1
if errorlevel 1 ( echo KEO VE LOI - tep ban dang sua trung tep Khanh vua sua. Xem log-push.txt, commit hoac cat tam thay doi roi chay lai. & pause & exit /b 1 )
:da_kiem_remote

echo [2/5] dotnet build ...
dotnet build BloodDispatch.sln > log-build.txt 2>&1
if errorlevel 1 ( echo BUILD LOI - khong push. Xem log-build.txt & echo build loi >> log-push.txt & pause & exit /b 1 )

echo [3/5] dotnet test ...
dotnet test BloodDispatch.sln --no-build > log-test.txt 2>&1
if errorlevel 1 ( echo TEST DO - khong push. Xem log-test.txt & echo test do >> log-push.txt & pause & exit /b 1 )
findstr /l /c:"Passed!" log-test.txt
findstr /l /c:"Passed!" log-test.txt >> log-push.txt

echo [4/5] git add + quet khoa ...
git add -A
rem Bộ quét chỉ in loại khoá, tệp và số dòng - không bao giờ in giá trị - nên gửi log-quet-khoa.txt cho Claude là an toàn.
powershell -NoProfile -ExecutionPolicy Bypass -File "quet-khoa.ps1" > log-quet-khoa.txt 2>&1
if errorlevel 1 ( git reset -q & type log-quet-khoa.txt & echo BI CHAN - da huy add, khong commit, khong push. Gui log-quet-khoa.txt cho Claude neu can. & echo chan quet khoa >> log-push.txt & pause & exit /b 1 )
type log-quet-khoa.txt
type log-quet-khoa.txt >> log-push.txt

git diff --cached --quiet
if not errorlevel 1 goto khong_co_gi
git status --short
git status --short >> log-push.txt
call :hoi_loi_commit
if errorlevel 1 ( git reset -q & echo Da huy - chua commit gi. & echo huy o buoc loi commit >> log-push.txt & pause & exit /b 1 )
git commit -q -F "%TEMP%\bd-msg.txt"
if errorlevel 1 ( echo COMMIT LOI - xem thong bao o tren. & echo commit loi >> log-push.txt & pause & exit /b 1 )
goto day_len

:khong_co_gi
if "%CO_REMOTE%"=="0" goto day_len
set "CON_LAI=0"
for /f %%n in ('git rev-list --count origin/%NHANH%..HEAD') do set "CON_LAI=%%n"
if "%CON_LAI%"=="0" ( echo Khong co thay doi nao moi - khong co gi de day. & echo khong co gi moi >> log-push.txt & pause & exit /b 0 )
echo Khong co thay doi moi, nhung con %CON_LAI% commit chua day - day len.

:day_len
echo [5/5] git push ...
git push -u origin %NHANH% > "%TEMP%\bd-push.txt" 2>&1
set "KQ=%ERRORLEVEL%"
type "%TEMP%\bd-push.txt"
type "%TEMP%\bd-push.txt" >> log-push.txt
git log -1 --oneline >> log-push.txt
echo     ma thoat push %KQ% >> log-push.txt
if "%KQ%"=="0" goto thanh_cong
findstr /i /l /c:"403" /c:"denied" /c:"not found" "%TEMP%\bd-push.txt" >nul
if not errorlevel 1 ( echo PUSH BI TU CHOI QUYEN - nho Khanh them tai khoan GitHub cua ban lam collaborator: Settings - Collaborators. Commit van con o may, chay lai tep nay sau khi duoc them. & pause & exit /b 1 )
findstr /i /l /c:"rejected" /c:"fetch first" /c:"non-fast-forward" "%TEMP%\bd-push.txt" >nul
if not errorlevel 1 ( echo PUSH BI TU CHOI - GitHub vua co commit moi trong luc chay. Chay lai tep nay. & pause & exit /b 1 )
echo PUSH LOI - xem thong bao o tren va log-push.txt.
pause
exit /b 1

:thanh_cong
if defined XOA_LOI_COMMIT del /q "loi-commit.txt" 2>nul
echo.
echo DA PUSH nhanh %NHANH% len GitHub.
if /i not "%NHANH%"=="main" echo Mo GitHub de tao Pull Request vao main cho Khanh xem.
pause
exit /b 0

rem Hỏi lời commit. loi-commit.txt (Claude soạn khi giao thay đổi) được hỏi trước; không có thì gõ tay.
rem Ghi lời gõ ra tệp bằng delayed expansion: ký tự đặc biệt của cmd trong lời gõ được ghi nguyên văn, không bị chạy.
:hoi_loi_commit
if exist "loi-commit.txt" (
  echo.
  echo Loi commit soan san trong loi-commit.txt:
  type "loi-commit.txt"
  choice /c YN /m "Dung loi commit nay"
  if not errorlevel 2 ( copy /y "loi-commit.txt" "%TEMP%\bd-msg.txt" >nul & set "XOA_LOI_COMMIT=1" & exit /b 0 )
)
set "MSG="
echo.
echo Nhap mo ta ngan cho lan cap nhat nay, nen go khong dau - de trong roi Enter = huy:
set /p "MSG=> "
if not defined MSG exit /b 1
setlocal EnableDelayedExpansion
> "%TEMP%\bd-msg.txt" echo(!MSG!
endlocal
exit /b 0

rem Bỏ qua CỤC BỘ trên máy này (không sửa .gitignore chung của Khánh): log, khoá chạy, lời commit và chính các tool.
:bo_qua_cuc_bo
if not exist ".git\info" mkdir ".git\info"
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
