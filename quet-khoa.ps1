# QUÉT KHOÁ TRƯỚC KHI COMMIT — DAY-LEN-GITHUB.cmd gọi sau "git add -A". Thoát 0 = sạch, 1 = bị chặn, 2 = lỗi git.
#
# Hai chốt:
#  1) TÊN TỆP: khoá quản trị Firebase có toàn quyền project; keystore Android lộ ra là người khác ký được app giả mạo;
#     google-services.json, .env, secrets.json là cấu hình riêng từng máy. Chỉ xét tệp thêm/sửa - XOÁ một tệp như vậy
#     khỏi kho là việc tốt, không chặn.
#  2) NỘI DUNG các dòng VỪA THÊM (git diff --cached). VÌ SAO không quét cả lịch sử như bản Zenith: appsettings.json đã
#     có sẵn Jwt:Key trong lịch sử, quét lịch sử thì lần nào cũng chặn. Mục tiêu ở đây là "không THÊM khoá mới"; khoá
#     cũ đã công khai phải đổi riêng. Dòng "thêm" mà y hệt một dòng vừa "xoá" trong cùng tệp (định dạng lại, đổi chỗ)
#     được bỏ qua - nó không đưa thêm gì lên.
# Chỉ in loại khoá, tệp và số dòng — KHÔNG BAO GIỜ in giá trị. Thông báo viết không dấu vì Windows PowerShell 5.1 chạy
# trong cmd không chắc in đúng tiếng Việt có dấu.

$ErrorActionPreference = 'Continue'
Set-Location $PSScriptRoot

$tenCam = @(
    'firebase-admin.*\.json$',
    'google-services\.json$',
    'GoogleService-Info\.plist$',
    '\.(jks|keystore|pfx|p12)$',
    '^key\.properties$',
    '^secrets\.json$',
    '^\.env(\.(?!example$).+)?$'
)

# Mẫu khoá. "Chuoi ket noi co mat khau" bắt buộc có ; hoặc " ngay trước Password/Pwd để không bắt nhầm mã C# kiểu
# "var password = request.Password". "Gia tri bi mat JSON" chỉ bắt giá trị từ 16 ký tự liền, không khoảng trắng.
$mau = [ordered]@{
    'Khoa rieng (private key)'  = '-----BEGIN [A-Z ]*PRIVATE KEY-----'
    'Khoa Firebase Admin'       = '"private_key_id"\s*:'
    'GitHub token'              = 'gh[pousr]_[A-Za-z0-9]{30,}'
    'Google API key'            = 'AIza[0-9A-Za-z_\-]{30,}'
    'OpenAI / OpenRouter'       = 'sk-(or-v1-)?[A-Za-z0-9]{32,}'
    'JWT dang nhap'             = 'eyJ[A-Za-z0-9_\-]{10,}\.eyJ[A-Za-z0-9_\-]{10,}\.'
    'Chuoi ket noi co mat khau' = '[;"]\s*(password|pwd)\s*=\s*[^;"\s]{4,}'
    'Gia tri bi mat JSON'       = '"[A-Za-z_]*(key|secret|password|token)"\s*:\s*"[^"\s]{16,}"'
}

$thay = New-Object System.Collections.Generic.List[string]

# --- Chốt 1: tên tệp ---
$tep = & git -c core.quotepath=off diff --cached --name-only --diff-filter=ACMR
if ($LASTEXITCODE -ne 0) { Write-Host 'LOI: khong doc duoc danh sach tep da add'; exit 2 }
foreach ($t in $tep) {
    $la = ($t -split '/')[-1]
    foreach ($m in $tenCam) {
        if ($la -match $m) { $thay.Add(('{0,-27} {1}' -f 'TEP BI MAT', $t)); break }
    }
}

# --- Chốt 2: nội dung dòng vừa thêm ---
$diff = & git -c core.quotepath=off diff --cached -U0 --no-color --no-ext-diff
if ($LASTEXITCODE -ne 0) { Write-Host 'LOI: khong doc duoc git diff --cached'; exit 2 }

# Lượt 1: gom các dòng bị xoá theo từng tệp.
$xoa = @{}
$tepHienTai = ''
$trongKhoi = $false
foreach ($d in $diff) {
    if ($d.StartsWith('diff --git ')) { $trongKhoi = $false; continue }
    if (-not $trongKhoi -and $d.StartsWith('--- ')) { continue }
    if (-not $trongKhoi -and $d.StartsWith('+++ ')) { $tepHienTai = $d.Substring(4) -replace '^b/', ''; continue }
    if ($d.StartsWith('@@')) { $trongKhoi = $true; continue }
    if ($trongKhoi -and $d.StartsWith('-')) { $xoa[$tepHienTai + '|' + $d.Substring(1).Trim()] = $true }
}

# Lượt 2: soi các dòng được thêm.
$tepHienTai = ''
$trongKhoi = $false
$dongSo = 0
foreach ($d in $diff) {
    if ($d.StartsWith('diff --git ')) { $trongKhoi = $false; continue }
    if (-not $trongKhoi -and $d.StartsWith('--- ')) { continue }
    if (-not $trongKhoi -and $d.StartsWith('+++ ')) { $tepHienTai = $d.Substring(4) -replace '^b/', ''; continue }
    if ($d.StartsWith('@@')) {
        # @@ -a,b +c,d @@ : dòng thêm đầu tiên của khối là dòng c ở tệp mới.
        $trongKhoi = $true
        if ($d -match '\+(\d+)') { $dongSo = [int]$Matches[1] }
        continue
    }
    if ($trongKhoi -and $d.StartsWith('+')) {
        $noiDung = $d.Substring(1)
        if (-not $xoa.ContainsKey($tepHienTai + '|' + $noiDung.Trim())) {
            foreach ($ten in $mau.Keys) {
                if ($noiDung -match $mau[$ten]) { $thay.Add(('{0,-27} {1}:{2}' -f $ten, $tepHienTai, $dongSo)) }
            }
        }
        $dongSo++
    }
}

if ($thay.Count -eq 0) {
    Write-Host 'SACH: khong co tep bi mat, cac dong vua them khong co chuoi giong khoa.'
    exit 0
}
Write-Host 'CO NGHI VAN KHOA (chi in vi tri, khong in gia tri):'
$thay | Sort-Object -Unique | ForEach-Object { Write-Host ('  ' + $_) }
Write-Host ''
Write-Host 'Mo tung vi tri o tren. Khoa THAT thi dua ra User Secrets hoac bien moi truong, tep bi mat thi them vao .gitignore.'
exit 1
