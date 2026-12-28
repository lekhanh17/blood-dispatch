-- =====================================================================
-- 04 - CAP NHAT CSDL CHO 4 TINH NANG MOI (chay SAU 03_cap_nhat.sql)
--
--   20261222032242_DirectContact           lien he truc tiep Goi / SMS / Zalo
--   20261222035022_BloodGroupVerification  nhom mau xac minh bang xet nghiem
--   20261222041850_DonationOffers          nguoi hien chu dong dang ky hien
--   (Ma QR ky so va tiep nhan nguoi tu den khong doi cau truc CSDL.)
--
-- Chay lai nhieu lan khong sao: migration nao da co thi bo qua. May da chay
-- "dotnet ef database update" cung chay duoc, chi con phan ten benh vien.
-- =====================================================================
USE [BloodDispatch];
GO

-- Chot chan: khong co bang Donors nghia la dang o NHAM database / may chu.
-- Bo qua toan bo phan con lai, khong ghi gi vao database do.
IF OBJECT_ID(N'dbo.Donors') IS NULL
BEGIN
    RAISERROR(N'Database nay khong phai BloodDispatch (khong co bang Donors). Khong thay doi gi. Hay ket noi dung may chu roi chay lai.', 16, 1);
    SET NOEXEC ON;
END;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222032242_DirectContact'
)
BEGIN
    ALTER TABLE [Donors] ADD [DirectContactConsentAt] datetimeoffset NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222032242_DirectContact'
)
BEGIN
    ALTER TABLE [Calls] ADD [LastContactAt] datetimeoffset NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222032242_DirectContact'
)
BEGIN
    ALTER TABLE [Calls] ADD [LastContactByUserId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222032242_DirectContact'
)
BEGIN
    ALTER TABLE [Calls] ADD [LastContactChannel] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222032242_DirectContact'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261222032242_DirectContact', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222035022_BloodGroupVerification'
)
BEGIN
    ALTER TABLE [Donors] ADD [BloodGroupVerifiedAt] datetimeoffset NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222035022_BloodGroupVerification'
)
BEGIN
    ALTER TABLE [Donors] ADD [BloodGroupVerifiedHospitalId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222035022_BloodGroupVerification'
)
BEGIN
    ALTER TABLE [Donations] ADD [DeclaredBloodGroup] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222035022_BloodGroupVerification'
)
BEGIN
    ALTER TABLE [Donations] ADD [DeclaredRhFactor] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222035022_BloodGroupVerification'
)
BEGIN
    ALTER TABLE [Donations] ADD [ExcludedFromRequest] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222035022_BloodGroupVerification'
)
BEGIN
    ALTER TABLE [Donations] ADD [TestedAt] datetimeoffset NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222035022_BloodGroupVerification'
)
BEGIN
    ALTER TABLE [Donations] ADD [TestedBloodGroup] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222035022_BloodGroupVerification'
)
BEGIN
    ALTER TABLE [Donations] ADD [TestedByUserId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222035022_BloodGroupVerification'
)
BEGIN
    ALTER TABLE [Donations] ADD [TestedRhFactor] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222035022_BloodGroupVerification'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261222035022_BloodGroupVerification', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222041850_DonationOffers'
)
BEGIN
    CREATE TABLE [DonationOffers] (
        [Id] uniqueidentifier NOT NULL,
        [DonorId] uniqueidentifier NOT NULL,
        [HospitalId] uniqueidentifier NOT NULL,
        [PreferredDate] date NOT NULL,
        [Slot] int NOT NULL,
        [WindowStart] datetimeoffset NOT NULL,
        [WindowEnd] datetimeoffset NOT NULL,
        [Status] int NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [ScheduledAt] datetimeoffset NULL,
        [RespondedAt] datetimeoffset NULL,
        [RespondedByUserId] uniqueidentifier NULL,
        [DeclineReason] nvarchar(32) NULL,
        [ClosedAt] datetimeoffset NULL,
        [DonationId] uniqueidentifier NULL,
        [BloodRequestId] uniqueidentifier NULL,
        CONSTRAINT [PK_DonationOffers] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DonationOffers_Donors_DonorId] FOREIGN KEY ([DonorId]) REFERENCES [Donors] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_DonationOffers_Hospitals_HospitalId] FOREIGN KEY ([HospitalId]) REFERENCES [Hospitals] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222041850_DonationOffers'
)
BEGIN
    CREATE INDEX [IX_DonationOffers_DonorId_Status] ON [DonationOffers] ([DonorId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222041850_DonationOffers'
)
BEGIN
    CREATE INDEX [IX_DonationOffers_HospitalId_Status] ON [DonationOffers] ([HospitalId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222041850_DonationOffers'
)
BEGIN
    CREATE INDEX [IX_DonationOffers_Status_WindowEnd] ON [DonationOffers] ([Status], [WindowEnd]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222041850_DonationOffers'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_DonationOffers_ActivePerDonor] ON [DonationOffers] ([DonorId]) WHERE [Status] IN (1, 2)');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222041850_DonationOffers'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261222041850_DonationOffers', N'8.0.11');
END;
GO

COMMIT;
GO

-- ---------------------------------------------------------------------
-- Ten va dia chi benh vien co dau, cho CSDL tao tu ban 02_data.sql cu.
-- Chi doi khi con dung chu cu, khong dung toi ten da tu sua.
-- ---------------------------------------------------------------------
UPDATE [Hospitals] SET [Name] = N'Bệnh viện Từ Dũ', [AddressText] = N'284 Cống Quỳnh, Quận 1'
WHERE [Id] = 'e3543225-04af-447e-9754-56e6901f39d4' AND [Name] = N'Benh vien Tu Du' AND [AddressText] = N'284 Cong Quynh, Quan 1';
UPDATE [Hospitals] SET [Name] = N'Bệnh viện Quân y 175', [AddressText] = N'786 Nguyễn Kiệm, Gò Vấp'
WHERE [Id] = 'f15d6f4a-48d4-4f73-8794-70fd4aca3cc5' AND [Name] = N'Benh vien Quan y 175' AND [AddressText] = N'786 Nguyen Kiem, Go Vap';
UPDATE [Hospitals] SET [Name] = N'Bệnh viện Chợ Rẫy', [AddressText] = N'201B Nguyễn Chí Thanh, Q.5'
WHERE [Id] = 'fe828320-1446-417b-9315-a5302b622474' AND [Name] = N'Benh vien Cho Ray' AND [AddressText] = N'201B Nguyen Chi Thanh, Q.5';
UPDATE [Hospitals] SET [Name] = N'Bệnh viện Nhân dân 115', [AddressText] = N'527 Sư Vạn Hạnh, Quận 10'
WHERE [Id] = 'b0d3b545-b7a9-4f8e-80d8-f3a0e148715e' AND [Name] = N'Benh vien Nhan dan 115' AND [AddressText] = N'527 Su Van Hanh, Quan 10';
UPDATE [Hospitals] SET [Name] = N'Bệnh viện Truyền máu Huyết học TP.HCM', [AddressText] = N'118 Hồng Bàng, Quận 5'
WHERE [Id] = '7811d307-7598-49eb-9235-f55d3e25c16c' AND [Name] = N'Benh vien Truyen mau Huyet hoc TP.HCM' AND [AddressText] = N'118 Hong Bang, Quan 5';
GO

SET NOEXEC OFF;
GO
