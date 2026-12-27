BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219055218_DonorCancelCall'
)
BEGIN
    ALTER TABLE [Calls] ADD [CancelReason] nvarchar(20) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219055218_DonorCancelCall'
)
BEGIN
    ALTER TABLE [Calls] ADD [CancelledAt] datetimeoffset NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219055218_DonorCancelCall'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261219055218_DonorCancelCall', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219060156_OneLiveCallPerDonor'
)
BEGIN

    UPDATE c SET c.ResponseStatus = 5
    FROM Calls c
    JOIN CallRounds cr ON cr.Id = c.CallRoundId
    JOIN BloodRequests r ON r.Id = cr.BloodRequestId
    WHERE c.ResponseStatus = 1
      AND (c.ExpiresAt < SYSDATETIMEOFFSET() OR r.Status <> 1);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219060156_OneLiveCallPerDonor'
)
BEGIN

    UPDATE c SET c.ResponseStatus = 10
    FROM Calls c
    JOIN CallRounds cr ON cr.Id = c.CallRoundId
    JOIN BloodRequests r ON r.Id = cr.BloodRequestId
    WHERE c.ResponseStatus = 2
      AND (r.Status IN (3, 4)
           OR (r.Status = 2 AND r.ClosedAt IS NOT NULL
               AND r.ClosedAt < DATEADD(HOUR, -6, SYSDATETIMEOFFSET())));
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219060156_OneLiveCallPerDonor'
)
BEGIN

    WITH Ranked AS (
        SELECT c.Id, c.ResponseStatus,
               ROW_NUMBER() OVER (PARTITION BY c.DonorId
                                  ORDER BY CASE WHEN c.ResponseStatus = 2 THEN 0 ELSE 1 END,
                                           c.SentAt DESC) AS rn
        FROM Calls c
        WHERE c.ResponseStatus IN (1, 2)
    )
    UPDATE c SET c.ResponseStatus = CASE WHEN rk.ResponseStatus = 2 THEN 10 ELSE 5 END
    FROM Calls c
    JOIN Ranked rk ON rk.Id = c.Id
    WHERE rk.rn > 1;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219060156_OneLiveCallPerDonor'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_Calls_Donor_Live] ON [Calls] ([DonorId]) WHERE [ResponseStatus] IN (1, 2)');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219060156_OneLiveCallPerDonor'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261219060156_OneLiveCallPerDonor', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219155204_ArrivalPrep'
)
BEGIN
    ALTER TABLE [Calls] ADD [EtaAt] datetimeoffset NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219155204_ArrivalPrep'
)
BEGIN
    CREATE TABLE [PreScreenings] (
        [CallId] uniqueidentifier NOT NULL,
        [FormVersion] nvarchar(20) NOT NULL,
        [AnswersJson] nvarchar(2000) NOT NULL,
        [Flagged] bit NOT NULL,
        [ConsentedAt] datetimeoffset NOT NULL,
        [SubmittedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_PreScreenings] PRIMARY KEY ([CallId]),
        CONSTRAINT [FK_PreScreenings_Calls_CallId] FOREIGN KEY ([CallId]) REFERENCES [Calls] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219155204_ArrivalPrep'
)
BEGIN
    CREATE INDEX [IX_PreScreenings_SubmittedAt] ON [PreScreenings] ([SubmittedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219155204_ArrivalPrep'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261219155204_ArrivalPrep', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219162709_InventoryLotsAndComponents'
)
BEGIN
    DROP INDEX [IX_BloodInventories_HospitalId_BloodGroup_RhFactor] ON [BloodInventories];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219162709_InventoryLotsAndComponents'
)
BEGIN
    ALTER TABLE [Donors] ADD [LastDonationComponent] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219162709_InventoryLotsAndComponents'
)
BEGIN
    ALTER TABLE [Donations] ADD [Component] int NOT NULL DEFAULT 1;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219162709_InventoryLotsAndComponents'
)
BEGIN
    ALTER TABLE [BloodRequests] ADD [Component] int NOT NULL DEFAULT 1;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219162709_InventoryLotsAndComponents'
)
BEGIN
    ALTER TABLE [BloodInventories] ADD [Component] int NOT NULL DEFAULT 1;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219162709_InventoryLotsAndComponents'
)
BEGIN
    ALTER TABLE [BloodInventories] ADD [ExpiryDate] date NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219162709_InventoryLotsAndComponents'
)
BEGIN
    CREATE TABLE [InventoryMovements] (
        [Id] uniqueidentifier NOT NULL,
        [HospitalId] uniqueidentifier NOT NULL,
        [BloodGroup] int NOT NULL,
        [RhFactor] int NOT NULL,
        [Component] int NOT NULL,
        [ExpiryDate] date NULL,
        [Delta] int NOT NULL,
        [Reason] int NOT NULL,
        [BloodRequestId] uniqueidentifier NULL,
        [UserId] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_InventoryMovements] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_InventoryMovements_Hospitals_HospitalId] FOREIGN KEY ([HospitalId]) REFERENCES [Hospitals] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219162709_InventoryLotsAndComponents'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_BloodInventories_HospitalId_BloodGroup_RhFactor_Component_ExpiryDate] ON [BloodInventories] ([HospitalId], [BloodGroup], [RhFactor], [Component], [ExpiryDate]) WHERE [ExpiryDate] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219162709_InventoryLotsAndComponents'
)
BEGIN
    CREATE INDEX [IX_InventoryMovements_HospitalId_CreatedAt] ON [InventoryMovements] ([HospitalId], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219162709_InventoryLotsAndComponents'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261219162709_InventoryLotsAndComponents', N'8.0.11');
END;
GO

COMMIT;
GO

