-- Run against the 'fabric' database on nextpro-fabric-sql
CREATE TABLE ReachInstances (
    Id              UNIQUEIDENTIFIER    NOT NULL DEFAULT NEWID() PRIMARY KEY,
    TenantId        NVARCHAR(100)       NOT NULL,
    SecretHash      NVARCHAR(128)       NOT NULL,
    HashSalt        NVARCHAR(64)        NOT NULL,
    MachineName     NVARCHAR(255)       NULL,
    RegisteredBy    NVARCHAR(255)       NOT NULL,
    RegisteredAt    DATETIME2           NOT NULL DEFAULT SYSUTCDATETIME(),
    LastSeenAt      DATETIME2           NULL,
    IsActive        BIT                 NOT NULL DEFAULT 1,
    DeactivatedAt   DATETIME2           NULL,
    DeactivatedBy   NVARCHAR(255)       NULL,
    Notes           NVARCHAR(500)       NULL
);

CREATE UNIQUE INDEX IX_ReachInstances_TenantId_SecretHash
    ON ReachInstances (TenantId, SecretHash);
