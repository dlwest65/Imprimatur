using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Fabric.Imprimatur.Models;

namespace Fabric.Imprimatur.Data;

public class ImprimaturRepository
{
    private readonly string _connectionString;

    public ImprimaturRepository(IConfiguration configuration)
    {
        _connectionString = configuration["Fabric:DatabaseConnectionString"]
            ?? throw new InvalidOperationException(
                "Fabric:DatabaseConnectionString not found in configuration.");
    }

    public async Task<Guid> InsertInstanceAsync(ReachInstance instance)
    {
        const string sql = @"
            INSERT INTO ReachInstances
                (Id, TenantId, SecretHash, HashSalt, MachineName,
                 RegisteredBy, RegisteredAt, IsActive, Notes)
            VALUES
                (@Id, @TenantId, @SecretHash, @HashSalt, @MachineName,
                 @RegisteredBy, @RegisteredAt, @IsActive, @Notes)";

        instance.Id = Guid.NewGuid();
        instance.RegisteredAt = DateTime.UtcNow;

        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Id", instance.Id);
        command.Parameters.AddWithValue("@TenantId", instance.TenantId);
        command.Parameters.AddWithValue("@SecretHash", instance.SecretHash);
        command.Parameters.AddWithValue("@HashSalt", instance.HashSalt);
        command.Parameters.AddWithValue("@MachineName", (object?)instance.MachineName ?? DBNull.Value);
        command.Parameters.AddWithValue("@RegisteredBy", instance.RegisteredBy);
        command.Parameters.AddWithValue("@RegisteredAt", instance.RegisteredAt);
        command.Parameters.AddWithValue("@IsActive", instance.IsActive);
        command.Parameters.AddWithValue("@Notes", (object?)instance.Notes ?? DBNull.Value);

        await connection.OpenAsync();
        await command.ExecuteNonQueryAsync();
        return instance.Id;
    }

    public async Task<List<ReachInstance>> GetByTenantAsync(string tenantId, bool activeOnly = true)
    {
        var sql = @"
            SELECT Id, TenantId, SecretHash, HashSalt, MachineName,
                   RegisteredBy, RegisteredAt, LastSeenAt, IsActive,
                   DeactivatedAt, DeactivatedBy, Notes
            FROM ReachInstances
            WHERE TenantId = @TenantId"
            + (activeOnly ? " AND IsActive = 1" : "")
            + " ORDER BY RegisteredAt DESC";

        var results = new List<ReachInstance>();
        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@TenantId", tenantId);

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            results.Add(MapReachInstance(reader));

        return results;
    }

    public async Task UpdateLastSeenAsync(Guid instanceId)
    {
        const string sql = @"
            UPDATE ReachInstances
            SET LastSeenAt = @LastSeenAt
            WHERE Id = @Id";

        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Id", instanceId);
        command.Parameters.AddWithValue("@LastSeenAt", DateTime.UtcNow);

        await connection.OpenAsync();
        await command.ExecuteNonQueryAsync();
    }

    public async Task<bool> DeactivateAsync(Guid instanceId, string deactivatedBy)
    {
        const string sql = @"
            UPDATE ReachInstances
            SET IsActive = 0, DeactivatedAt = @DeactivatedAt, DeactivatedBy = @DeactivatedBy
            WHERE Id = @Id AND IsActive = 1";

        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Id", instanceId);
        command.Parameters.AddWithValue("@DeactivatedAt", DateTime.UtcNow);
        command.Parameters.AddWithValue("@DeactivatedBy", deactivatedBy);

        await connection.OpenAsync();
        return await command.ExecuteNonQueryAsync() > 0;
    }

    public async Task<bool> ReactivateAsync(Guid instanceId)
    {
        const string sql = @"
            UPDATE ReachInstances
            SET IsActive = 1, DeactivatedAt = NULL, DeactivatedBy = NULL
            WHERE Id = @Id AND IsActive = 0";

        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Id", instanceId);

        await connection.OpenAsync();
        return await command.ExecuteNonQueryAsync() > 0;
    }

    private static ReachInstance MapReachInstance(SqlDataReader reader) => new()
    {
        Id = reader.GetGuid(reader.GetOrdinal("Id")),
        TenantId = reader.GetString(reader.GetOrdinal("TenantId")),
        SecretHash = reader.GetString(reader.GetOrdinal("SecretHash")),
        HashSalt = reader.GetString(reader.GetOrdinal("HashSalt")),
        MachineName = reader.IsDBNull(reader.GetOrdinal("MachineName"))
            ? null : reader.GetString(reader.GetOrdinal("MachineName")),
        RegisteredBy = reader.GetString(reader.GetOrdinal("RegisteredBy")),
        RegisteredAt = reader.GetDateTime(reader.GetOrdinal("RegisteredAt")),
        LastSeenAt = reader.IsDBNull(reader.GetOrdinal("LastSeenAt"))
            ? null : reader.GetDateTime(reader.GetOrdinal("LastSeenAt")),
        IsActive = reader.GetBoolean(reader.GetOrdinal("IsActive")),
        DeactivatedAt = reader.IsDBNull(reader.GetOrdinal("DeactivatedAt"))
            ? null : reader.GetDateTime(reader.GetOrdinal("DeactivatedAt")),
        DeactivatedBy = reader.IsDBNull(reader.GetOrdinal("DeactivatedBy"))
            ? null : reader.GetString(reader.GetOrdinal("DeactivatedBy")),
        Notes = reader.IsDBNull(reader.GetOrdinal("Notes"))
            ? null : reader.GetString(reader.GetOrdinal("Notes"))
    };
}
