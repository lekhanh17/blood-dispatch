-- =====================================================================
-- CHUAN BI DU LIEU DEMO - BloodDispatch
-- CHI DUNG TREN MAY DEMO / MAY CA NHAN. Khong chay tren may chu that.
--
-- Mo file trong SSMS roi bam Execute. KHONG can dien gi, khong can chon
-- database (file tu USE BloodDispatch). Chay lai bao nhieu lan cung duoc.
--
-- Phan 1 - MOI tai khoan nguoi hien dang ky qua app (tai khoan khong gan
--   benh vien) duoc dua ve trang thai goi duoc ngay: san sang, du suc khoe,
--   khong tam hoan, chua hien gan day, nha cach benh vien cua dieu phoi
--   vien khoang 1 km; loi goi cu con dang cho / da nhan ma chua den cua ho
--   duoc dong (muc 6.1 chi cho 1 loi goi dang mo), lich hen hien cu bi huy. Bat luon "cho phep benh vien goi / nhan
--   truc tiep" de nut Goi / SMS / Zalo hien ra khi ho chua tra loi.
--   1504 nguoi hien mau khong co tai khoan thi giu nguyen.
--   -> Tao yeu cau DUNG NHOM MAU cua nguoi hien (in ra o cuoi) roi dieu phoi.
--
-- Phan 2 - Lich su dung mau 28 ngay qua (muc 6.8) cho benh vien cua dieu
--   phoi vien:
--     nhom O : con khoang 3 ngay  -> Sap thieu
--     nhom A : con khoang 10 ngay -> Can theo doi
--     nhom B : con khoang 25 ngay -> On
--     nhom AB: khong dung
--   Go bo phan 2: chay khoi "GO DU LIEU DEMO" o cuoi file.
-- =====================================================================
USE [BloodDispatch];
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

-- De trong = tu tim. Chi dien khi co dieu phoi vien o nhieu benh vien.
DECLARE @DispatcherEmail nvarchar(256) = N'';

-- Dau nhan dien dong demo cua phan 2 (gio:phut:giay.ms trong ngay)
DECLARE @Marker time(3) = '10:00:07.777';
DECLARE @MarkerMs int = 36007777;                -- = 10:00:07.777 tinh bang ms

-- Benh vien cua dieu phoi vien
DECLARE @HospitalId uniqueidentifier;
IF @DispatcherEmail <> N''
    SELECT TOP 1 @HospitalId = HospitalId
    FROM dbo.AspNetUsers WHERE NormalizedEmail = UPPER(@DispatcherEmail);
ELSE
BEGIN
    IF (SELECT COUNT(DISTINCT HospitalId) FROM dbo.AspNetUsers WHERE HospitalId IS NOT NULL) > 1
    BEGIN
        RAISERROR(N'Co dieu phoi vien o nhieu benh vien - dien @DispatcherEmail o dau file.', 16, 1);
        RETURN;
    END;
    SELECT TOP 1 @HospitalId = HospitalId
    FROM dbo.AspNetUsers WHERE HospitalId IS NOT NULL;
END;

IF @HospitalId IS NULL
BEGIN
    RAISERROR(N'Khong tim thay dieu phoi vien nao da gan benh vien.', 16, 1);
    RETURN;
END;

-- Tai khoan nguoi hien (khong gan benh vien) co ho so nguoi hien
DECLARE @Donors TABLE (UserId uniqueidentifier PRIMARY KEY, Email nvarchar(256), Rn int);
INSERT @Donors (UserId, Email, Rn)
SELECT u.Id, u.Email, ROW_NUMBER() OVER (ORDER BY u.Email)
FROM dbo.AspNetUsers u
WHERE u.HospitalId IS NULL
  AND EXISTS (SELECT 1 FROM dbo.Donors d WHERE d.UserId = u.Id);

IF NOT EXISTS (SELECT 1 FROM @Donors)
BEGIN
    RAISERROR(N'Khong co tai khoan nguoi hien nao. Dang ky mot tai khoan trong app truoc.', 16, 1);
    RETURN;
END;

DECLARE @Today date = CAST(SYSDATETIMEOFFSET() AS date);

BEGIN TRAN;

-- ---------------------------------------------------------------------
-- Phan 1
-- ---------------------------------------------------------------------
UPDATE c SET ResponseStatus = 5                    -- Pending -> Expired
FROM dbo.Calls c
JOIN dbo.Donors d ON d.Id = c.DonorId
JOIN @Donors x ON x.UserId = d.UserId
WHERE c.ResponseStatus = 1;

-- Lan demo truoc da bam Dong y ma chua ai bam Da hien / Khong den: nguoi nay
-- van bi coi la "dang tren duong" nen khong duoc goi. Accepted -> RequestClosed.
UPDATE c SET ResponseStatus = 10
FROM dbo.Calls c
JOIN dbo.Donors d ON d.Id = c.DonorId
JOIN @Donors x ON x.UserId = d.UserId
WHERE c.ResponseStatus = 2;

-- Lich hen hien da nhan cung lam ho ban (bang co tu ban cap nhat "DonationOffers").
-- Pending / Accepted -> Cancelled.
IF OBJECT_ID('dbo.DonationOffers') IS NOT NULL
    EXEC (N'UPDATE o SET Status = 4, ClosedAt = SYSDATETIMEOFFSET()
            FROM dbo.DonationOffers o JOIN dbo.Donors d ON d.Id = o.DonorId
            JOIN dbo.AspNetUsers u ON u.Id = d.UserId
            WHERE u.HospitalId IS NULL AND o.Status IN (1, 2);');

-- Moi nguoi mot cho, cach benh vien 0,9 - 1,5 km ve phia bac
UPDATE d SET
    IsAvailable      = 1,
    HealthEligible   = 1,
    DeferredUntil    = NULL,
    LastDonationDate = NULL,
    Location         = geography::Point(h.Location.Lat + 0.006 + 0.003 * x.Rn, h.Location.Long, 4326),
    UpdatedAt        = SYSDATETIMEOFFSET()
FROM dbo.Donors d
JOIN @Donors x ON x.UserId = d.UserId
CROSS JOIN dbo.Hospitals h
WHERE h.Id = @HospitalId;

-- Cho phep lien he truc tiep (giu moc dong y cu neu da bat). Cot nay co tu
-- ban cap nhat CSDL "DirectContact": chua co thi bo qua, khong lam hong ca file.
IF COL_LENGTH('dbo.Donors', 'DirectContactConsentAt') IS NOT NULL
    EXEC (N'UPDATE d SET DirectContactConsentAt = COALESCE(d.DirectContactConsentAt, SYSDATETIMEOFFSET())
            FROM dbo.Donors d JOIN dbo.AspNetUsers u ON u.Id = d.UserId
            WHERE u.HospitalId IS NULL;');
ELSE
    PRINT N'Chua co cot DirectContactConsentAt: chay "dotnet ef database update" roi chay lai file nay.';

-- ---------------------------------------------------------------------
-- Phan 2
-- ---------------------------------------------------------------------
DELETE FROM dbo.InventoryMovements
WHERE HospitalId = @HospitalId AND Reason = 2
  AND UserId IS NULL AND BloodRequestId IS NULL
  AND CAST(CreatedAt AS time(3)) = @Marker;

;WITH Ton AS (
    SELECT BloodGroup, RhFactor, Component, SUM(UnitsAvailable) AS Units
    FROM dbo.BloodInventories
    WHERE HospitalId = @HospitalId
      AND UnitsAvailable > 0
      AND (ExpiryDate IS NULL OR ExpiryDate >= @Today)
    GROUP BY BloodGroup, RhFactor, Component
), Muc AS (
    SELECT *,
           CASE BloodGroup WHEN 4 THEN 3.0      -- O
                           WHEN 1 THEN 10.0     -- A
                           WHEN 2 THEN 25.0     -- B
                           ELSE NULL END AS SoNgay
    FROM Ton
), Ngay AS (
    SELECT TOP (28) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS d
    FROM sys.all_objects
)
INSERT dbo.InventoryMovements
    (Id, HospitalId, BloodGroup, RhFactor, Component, ExpiryDate, Delta, Reason, BloodRequestId, UserId, CreatedAt)
SELECT NEWID(), @HospitalId, m.BloodGroup, m.RhFactor, m.Component, NULL,
       -CAST(CEILING(m.Units / m.SoNgay) AS int),
       2,                                          -- Issued
       NULL, NULL,
       TODATETIMEOFFSET(DATEADD(millisecond, @MarkerMs,
                                DATEADD(day, -n.d, CAST(@Today AS datetime2(3)))), '+07:00')
FROM Muc m
CROSS JOIN Ngay n
WHERE m.SoNgay IS NOT NULL;

COMMIT;

-- ---------------------------------------------------------------------
-- Ket qua
-- ---------------------------------------------------------------------
SELECT (SELECT Name FROM dbo.Hospitals WHERE Id = @HospitalId) AS BenhVienCuaDieuPhoiVien;

SELECT x.Email AS NguoiHienDaSanSang,
       CASE d.BloodGroup WHEN 1 THEN 'A' WHEN 2 THEN 'B' WHEN 3 THEN 'AB' ELSE 'O' END
         + CASE d.RhFactor WHEN 1 THEN '+' ELSE '-' END AS NhomMau,
       N'Tao yeu cau dung nhom mau nay roi dieu phoi' AS GhiChu
FROM @Donors x
JOIN dbo.Donors d ON d.UserId = x.UserId
ORDER BY x.Rn;

SELECT CASE BloodGroup WHEN 1 THEN 'A' WHEN 2 THEN 'B' WHEN 3 THEN 'AB' ELSE 'O' END
         + CASE RhFactor WHEN 1 THEN '+' ELSE '-' END AS Nhom,
       Component AS ChePham,
       COUNT(*) AS SoNgayCoDung,
       MIN(-Delta) AS DungMoiNgay
FROM dbo.InventoryMovements
WHERE HospitalId = @HospitalId AND CAST(CreatedAt AS time(3)) = @Marker
GROUP BY BloodGroup, RhFactor, Component
ORDER BY BloodGroup, RhFactor;
GO

/* =====================================================================
   GO DU LIEU DEMO PHAN 2 - boi den tu USE toi het roi Execute:

USE [BloodDispatch];
DELETE FROM dbo.InventoryMovements
WHERE Reason = 2 AND UserId IS NULL AND BloodRequestId IS NULL
  AND CAST(CreatedAt AS time(3)) = '10:00:07.777';

   ===================================================================== */
