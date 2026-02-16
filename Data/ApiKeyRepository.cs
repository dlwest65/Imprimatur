using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Fabric.Imprimatur.Models;

namespace Fabric.Imprimatur.Data;

public class ApiKeyRepository
{
    private readonly string _connectionString;
    private bool _initialized;
    private readonly SemaphoreSlim _initLock = new(1, 1);

    public ApiKeyRepository(IConfiguration configuration)
    {
        _connectionString = configuration["Fabric:DatabaseConnectionString"]
            ?? throw new InvalidOperationException(
                "Fabric:DatabaseConnectionString not found in configuration.");
    }

    private async Task EnsureTablesAsync()
    {
        if (_initialized) return;

        await _initLock.WaitAsync();
        try
        {
            if (_initialized) return;

            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            // Create ApiKeys table if it doesn't exist
            const string createApiKeysTable = @"
                IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'ApiKeys')
                BEGIN
                    CREATE TABLE ApiKeys (
                        Id                  UNIQUEIDENTIFIER NOT NULL PRIMARY KEY DEFAULT NEWID(),
                        TenantId            NVARCHAR(50)     NOT NULL,
                        SecretHash          NVARCHAR(200)    NOT NULL,
                        HashSalt            NVARCHAR(100)    NOT NULL,
                        Label               NVARCHAR(200)    NOT NULL DEFAULT '',
                        Status              NVARCHAR(20)     NOT NULL DEFAULT 'Active',
                        CreatedBy           NVARCHAR(100)    NOT NULL,
                        CreatedAt           DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
                        LastUsedAt          DATETIME2        NULL,
                        DeactivatedAt       DATETIME2        NULL,
                        DeactivatedBy       NVARCHAR(100)    NULL,
                        Notes               NVARCHAR(MAX)    NULL,
                        INDEX IX_ApiKeys_TenantId_Status (TenantId, Status)
                    );
                END";

            using var cmd1 = new SqlCommand(createApiKeysTable, connection);
            await cmd1.ExecuteNonQueryAsync();

            // Create ApiKeysAudit table if it doesn't exist
            const string createAuditTable = @"
                IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'ApiKeysAudit')
                BEGIN
                    CREATE TABLE ApiKeysAudit (
                        AuditId             BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        ArchivedAt          DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
                        Id                  UNIQUEIDENTIFIER NOT NULL,
                        TenantId            NVARCHAR(50)     NOT NULL,
                        SecretHash          NVARCHAR(200)    NOT NULL,
                        HashSalt            NVARCHAR(100)    NOT NULL,
                        Label               NVARCHAR(200)    NOT NULL,
                        Status              NVARCHAR(20)     NOT NULL,
                        CreatedBy           NVARCHAR(100)    NOT NULL,
                        CreatedAt           DATETIME2        NOT NULL,
                        LastUsedAt          DATETIME2        NULL,
                        DeactivatedAt       DATETIME2        NULL,
                        DeactivatedBy       NVARCHAR(100)    NULL,
                        Notes               NVARCHAR(MAX)    NULL,
                        INDEX IX_ApiKeysAudit_ApiKeyId (Id, ArchivedAt),
                        CONSTRAINT FK_ApiKeysAudit_ApiKeys FOREIGN KEY (Id) REFERENCES ApiKeys(Id)
                    );
                END";

            using var cmd2 = new SqlCommand(createAuditTable, connection);
            await cmd2.ExecuteNonQueryAsync();

            _initialized = true;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async Task<Guid> InsertAsync(ApiKeyRecord key)
    {
        await EnsureTablesAsync();

        const string sql = @"
            INSERT INTO ApiKeys
                (Id, TenantId, SecretHash, HashSalt, Label, Status,
                 CreatedBy, CreatedAt, Notes)
            VALUES
                (@Id, @TenantId, @SecretHash, @HashSalt, @Label, @Status,
                 @CreatedBy, @CreatedAt, @Notes)";

        key.Id = Guid.NewGuid();
        key.CreatedAt = DateTime.UtcNow;

        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Id", key.Id);
        command.Parameters.AddWithValue("@TenantId", key.TenantId);
        command.Parameters.AddWithValue("@SecretHash", key.SecretHash);
        command.Parameters.AddWithValue("@HashSalt", key.HashSalt);
        command.Parameters.AddWithValue("@Label", key.Label);
        command.Parameters.AddWithValue("@Status", StatusToString(key.Status));
        command.Parameters.AddWithValue("@CreatedBy", key.CreatedBy);
        command.Parameters.AddWithValue("@CreatedAt", key.CreatedAt);
        command.Parameters.AddWithValue("@Notes", (object?)key.Notes ?? DBNull.Value);

        await connection.OpenAsync();
        await command.ExecuteNonQueryAsync();
        return key.Id;
    }

    public async Task<List<ApiKeyRecord>> GetActiveAsync()
    {
        await EnsureTablesAsync();

        const string sql = @"
            SELECT Id, TenantId, SecretHash, HashSalt, Label, Status,
                   CreatedBy, CreatedAt, LastUsedAt,
                   DeactivatedAt, DeactivatedBy, Notes
            FROM ApiKeys
            WHERE Status = 'Active'";

        var results = new List<ApiKeyRecord>();
        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            results.Add(MapApiKeyRecord(reader));

        return results;
    }

    public async Task<List<ApiKeyRecord>> GetByTenantAsync(string tenantId, bool activeOnly = true)
    {
        await EnsureTablesAsync();

        var sql = @"
            SELECT Id, TenantId, SecretHash, HashSalt, Label, Status,
                   CreatedBy, CreatedAt, LastUsedAt,
                   DeactivatedAt, DeactivatedBy, Notes
            FROM ApiKeys
            WHERE TenantId = @TenantId"
            + (activeOnly ? " AND Status = 'Active'" : "")
            + @" ORDER BY
                CASE Status
                    WHEN 'Active' THEN 1
                    WHEN 'Paused' THEN 2
                    WHEN 'Revoked' THEN 3
                END, CreatedAt DESC";

        var results = new List<ApiKeyRecord>();
        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@TenantId", tenantId);

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            results.Add(MapApiKeyRecord(reader));

        return results;
    }

    public async Task UpdateLastUsedAsync(Guid keyId)
    {
        await EnsureTablesAsync();

        const string sql = @"
            UPDATE ApiKeys
            SET LastUsedAt = @LastUsedAt
            WHERE Id = @Id";

        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Id", keyId);
        command.Parameters.AddWithValue("@LastUsedAt", DateTime.UtcNow);

        await connection.OpenAsync();
        await command.ExecuteNonQueryAsync();
    }

    public async Task ArchiveAsync(Guid keyId)
    {
        await EnsureTablesAsync();

        const string sql = @"
            INSERT INTO ApiKeysAudit
                (Id, TenantId, SecretHash, HashSalt, Label, Status,
                 CreatedBy, CreatedAt, LastUsedAt, DeactivatedAt, DeactivatedBy, Notes)
            SELECT Id, TenantId, SecretHash, HashSalt, Label, Status,
                   CreatedBy, CreatedAt, LastUsedAt, DeactivatedAt, DeactivatedBy, Notes
            FROM ApiKeys
            WHERE Id = @Id";

        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Id", keyId);

        await connection.OpenAsync();
        await command.ExecuteNonQueryAsync();
    }

    public async Task ArchiveBulkAsync(List<Guid> keyIds)
    {
        if (keyIds.Count == 0) return;
        await EnsureTablesAsync();

        var idList = string.Join(",", keyIds.Select((_, i) => $"@Id{i}"));
        var sql = $@"
            INSERT INTO ApiKeysAudit
                (Id, TenantId, SecretHash, HashSalt, Label, Status,
                 CreatedBy, CreatedAt, LastUsedAt, DeactivatedAt, DeactivatedBy, Notes)
            SELECT Id, TenantId, SecretHash, HashSalt, Label, Status,
                   CreatedBy, CreatedAt, LastUsedAt, DeactivatedAt, DeactivatedBy, Notes
            FROM ApiKeys
            WHERE Id IN ({idList})";

        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        for (int i = 0; i < keyIds.Count; i++)
            command.Parameters.AddWithValue($"@Id{i}", keyIds[i]);

        await connection.OpenAsync();
        await command.ExecuteNonQueryAsync();
    }

    public async Task<bool> PauseAsync(Guid keyId, string pausedBy)
    {
        await EnsureTablesAsync();

        const string sql = @"
            UPDATE ApiKeys
            SET Status = 'Paused', DeactivatedAt = @DeactivatedAt, DeactivatedBy = @DeactivatedBy
            WHERE Id = @Id AND Status = 'Active'";

        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Id", keyId);
        command.Parameters.AddWithValue("@DeactivatedAt", DateTime.UtcNow);
        command.Parameters.AddWithValue("@DeactivatedBy", pausedBy);

        await connection.OpenAsync();
        return await command.ExecuteNonQueryAsync() > 0;
    }

    public async Task<bool> ResumeAsync(Guid keyId)
    {
        await EnsureTablesAsync();

        const string sql = @"
            UPDATE ApiKeys
            SET Status = 'Active', DeactivatedAt = NULL, DeactivatedBy = NULL
            WHERE Id = @Id AND Status = 'Paused'";

        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Id", keyId);

        await connection.OpenAsync();
        return await command.ExecuteNonQueryAsync() > 0;
    }

    public async Task<bool> RevokeAsync(Guid keyId, string revokedBy)
    {
        await EnsureTablesAsync();

        const string sql = @"
            UPDATE ApiKeys
            SET Status = 'Revoked', DeactivatedAt = @DeactivatedAt, DeactivatedBy = @DeactivatedBy
            WHERE Id = @Id AND Status IN ('Active', 'Paused')";

        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Id", keyId);
        command.Parameters.AddWithValue("@DeactivatedAt", DateTime.UtcNow);
        command.Parameters.AddWithValue("@DeactivatedBy", revokedBy);

        await connection.OpenAsync();
        return await command.ExecuteNonQueryAsync() > 0;
    }

    public async Task<int> PauseBulkAsync(List<Guid> keyIds, string pausedBy)
    {
        if (keyIds.Count == 0) return 0;
        await EnsureTablesAsync();

        var idList = string.Join(",", keyIds.Select((_, i) => $"@Id{i}"));
        var sql = $@"
            UPDATE ApiKeys
            SET Status = 'Paused', DeactivatedAt = @DeactivatedAt, DeactivatedBy = @DeactivatedBy
            WHERE Id IN ({idList}) AND Status = 'Active'";

        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@DeactivatedAt", DateTime.UtcNow);
        command.Parameters.AddWithValue("@DeactivatedBy", pausedBy);
        for (int i = 0; i < keyIds.Count; i++)
            command.Parameters.AddWithValue($"@Id{i}", keyIds[i]);

        await connection.OpenAsync();
        return await command.ExecuteNonQueryAsync();
    }

    public async Task<int> ResumeBulkAsync(List<Guid> keyIds)
    {
        if (keyIds.Count == 0) return 0;
        await EnsureTablesAsync();

        var idList = string.Join(",", keyIds.Select((_, i) => $"@Id{i}"));
        var sql = $@"
            UPDATE ApiKeys
            SET Status = 'Active', DeactivatedAt = NULL, DeactivatedBy = NULL
            WHERE Id IN ({idList}) AND Status = 'Paused'";

        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        for (int i = 0; i < keyIds.Count; i++)
            command.Parameters.AddWithValue($"@Id{i}", keyIds[i]);

        await connection.OpenAsync();
        return await command.ExecuteNonQueryAsync();
    }

    public async Task<int> RevokeBulkAsync(List<Guid> keyIds, string revokedBy)
    {
        if (keyIds.Count == 0) return 0;
        await EnsureTablesAsync();

        var idList = string.Join(",", keyIds.Select((_, i) => $"@Id{i}"));
        var sql = $@"
            UPDATE ApiKeys
            SET Status = 'Revoked', DeactivatedAt = @DeactivatedAt, DeactivatedBy = @DeactivatedBy
            WHERE Id IN ({idList}) AND Status IN ('Active', 'Paused')";

        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@DeactivatedAt", DateTime.UtcNow);
        command.Parameters.AddWithValue("@DeactivatedBy", revokedBy);
        for (int i = 0; i < keyIds.Count; i++)
            command.Parameters.AddWithValue($"@Id{i}", keyIds[i]);

        await connection.OpenAsync();
        return await command.ExecuteNonQueryAsync();
    }

    private static ApiKeyRecord MapApiKeyRecord(SqlDataReader reader) => new()
    {
        Id = reader.GetGuid(reader.GetOrdinal("Id")),
        TenantId = reader.GetString(reader.GetOrdinal("TenantId")),
        SecretHash = reader.GetString(reader.GetOrdinal("SecretHash")),
        HashSalt = reader.GetString(reader.GetOrdinal("HashSalt")),
        Label = reader.GetString(reader.GetOrdinal("Label")),
        Status = ParseStatus(reader.GetString(reader.GetOrdinal("Status"))),
        CreatedBy = reader.GetString(reader.GetOrdinal("CreatedBy")),
        CreatedAt = reader.GetDateTime(reader.GetOrdinal("CreatedAt")),
        LastUsedAt = reader.IsDBNull(reader.GetOrdinal("LastUsedAt"))
            ? null : reader.GetDateTime(reader.GetOrdinal("LastUsedAt")),
        DeactivatedAt = reader.IsDBNull(reader.GetOrdinal("DeactivatedAt"))
            ? null : reader.GetDateTime(reader.GetOrdinal("DeactivatedAt")),
        DeactivatedBy = reader.IsDBNull(reader.GetOrdinal("DeactivatedBy"))
            ? null : reader.GetString(reader.GetOrdinal("DeactivatedBy")),
        Notes = reader.IsDBNull(reader.GetOrdinal("Notes"))
            ? null : reader.GetString(reader.GetOrdinal("Notes"))
    };

    private static string StatusToString(ApiKeyStatus status) => status switch
    {
        ApiKeyStatus.Active => "Active",
        ApiKeyStatus.Paused => "Paused",
        ApiKeyStatus.Revoked => "Revoked",
        _ => "Active"
    };

    private static ApiKeyStatus ParseStatus(string status) => status switch
    {
        "Active" => ApiKeyStatus.Active,
        "Paused" => ApiKeyStatus.Paused,
        "Revoked" => ApiKeyStatus.Revoked,
        _ => ApiKeyStatus.Active
    };
}
