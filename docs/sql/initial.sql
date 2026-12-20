IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219235948_InitialCinema'
)
BEGIN
    CREATE TABLE [BlobCleanups] (
        [BlobFileName] varchar(36) NOT NULL,
        [QueuedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_BlobCleanups] PRIMARY KEY ([BlobFileName])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219235948_InitialCinema'
)
BEGIN
    CREATE TABLE [Movies] (
        [Id] int NOT NULL IDENTITY,
        [Title] nvarchar(120) COLLATE Ukrainian_100_CI_AS NOT NULL,
        [Description] nvarchar(1500) NOT NULL,
        [BlobFileName] varchar(36) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_Movies] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219235948_InitialCinema'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Movies_BlobFileName] ON [Movies] ([BlobFileName]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219235948_InitialCinema'
)
BEGIN
    CREATE INDEX [IX_Movies_CreatedAt] ON [Movies] ([CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219235948_InitialCinema'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261219235948_InitialCinema', N'8.0.28');
END;
GO

COMMIT;
GO
