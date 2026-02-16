using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Fabric.Imprimatur.Data;
using Fabric.Imprimatur.Hashing;
using Fabric.Imprimatur.Models;
using Fabric.Telemetry;

namespace Fabric.Imprimatur.Services;

public class ApiKeyService : IApiKeyService
{
    private readonly ApiKeyRepository _repository;
    private readonly ITelemetrySink? _telemetry;
    private readonly ConcurrentDictionary<string, CachedValidation> _validationCache;

    private class CachedValidation
    {
        public ApiKeyValidationResult Result { get; set; } = null!;
        public DateTime CachedAt { get; set; }
    }

    public ApiKeyService(ApiKeyRepository repository, ITelemetrySink? telemetry = null)
    {
        _repository = repository;
        _telemetry = telemetry;
        _validationCache = new ConcurrentDictionary<string, CachedValidation>();
    }

    public async Task<ApiKeyCreateResult> CreateKeyAsync(
        string tenantId,
        string label,
        string createdBy,
        string? notes = null)
    {
        // Generate 32-byte random key and Base64Url encode
        var randomBytes = RandomNumberGenerator.GetBytes(32);
        var plaintextKey = Convert.ToBase64String(randomBytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        // Hash the key for secure storage
        var (hash, salt) = SecretHasher.HashSecret(plaintextKey);

        // Build record and insert
        var record = new ApiKeyRecord
        {
            TenantId = tenantId,
            SecretHash = hash,
            HashSalt = salt,
            Label = label,
            CreatedBy = createdBy,
            Notes = notes,
            Status = ApiKeyStatus.Active
        };

        var keyId = await _repository.InsertAsync(record);

        // Emit telemetry
        _telemetry?.Send(new FabricTelemetryEnvelope
        {
            Module = FabricModule.Imprimatur,
            TenantId = tenantId,
            EventType = TelemetryEventType.Usage,
            EventName = "ApiKeyCreated",
            Properties = new Dictionary<string, string>
            {
                ["KeyId"] = keyId.ToString(),
                ["Label"] = label,
                ["CreatedBy"] = createdBy
            }
        });

        return new ApiKeyCreateResult
        {
            KeyId = keyId,
            PlaintextKey = plaintextKey,
            TenantId = tenantId
        };
    }

    public async Task<ApiKeyValidationResult?> ValidateKeyAsync(string plaintextKey)
    {
        // SHA256 fast lookup for cache
        var fastHash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(plaintextKey)));

        // Check cache (5-minute TTL)
        if (_validationCache.TryGetValue(fastHash, out var cached))
        {
            if ((DateTime.UtcNow - cached.CachedAt).TotalSeconds < 300)
                return cached.Result;

            // Expired - remove from cache
            _validationCache.TryRemove(fastHash, out _);
        }

        // Cache miss - load all active keys and verify
        var activeKeys = await _repository.GetActiveAsync();

        foreach (var key in activeKeys)
        {
            if (SecretHasher.VerifySecret(plaintextKey, key.SecretHash, key.HashSalt))
            {
                // Match found - create result
                var result = new ApiKeyValidationResult
                {
                    KeyId = key.Id,
                    TenantId = key.TenantId
                };

                // Cache the result
                _validationCache[fastHash] = new CachedValidation
                {
                    Result = result,
                    CachedAt = DateTime.UtcNow
                };

                // Fire-and-forget update LastUsedAt
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await _repository.UpdateLastUsedAsync(key.Id);
                    }
                    catch
                    {
                        // Suppress - non-critical operation
                    }
                });

                return result;
            }
        }

        // No match found
        return null;
    }

    public async Task<bool> PauseKeyAsync(Guid keyId, string pausedBy)
    {
        // Archive current state before change
        await _repository.ArchiveAsync(keyId);

        // Change state
        var success = await _repository.PauseAsync(keyId, pausedBy);
        if (!success) return false;

        // Evict from cache
        EvictKeyFromCache(keyId);

        // Emit telemetry
        _telemetry?.Send(new FabricTelemetryEnvelope
        {
            Module = FabricModule.Imprimatur,
            EventType = TelemetryEventType.Usage,
            EventName = "ApiKeyPaused",
            Properties = new Dictionary<string, string>
            {
                ["KeyId"] = keyId.ToString(),
                ["PausedBy"] = pausedBy
            }
        });

        return true;
    }

    public async Task<bool> ResumeKeyAsync(Guid keyId)
    {
        // Archive current state before change
        await _repository.ArchiveAsync(keyId);

        // Change state
        var success = await _repository.ResumeAsync(keyId);
        if (!success) return false;

        // No cache eviction needed - will re-cache on next use

        // Emit telemetry
        _telemetry?.Send(new FabricTelemetryEnvelope
        {
            Module = FabricModule.Imprimatur,
            EventType = TelemetryEventType.Usage,
            EventName = "ApiKeyResumed",
            Properties = new Dictionary<string, string>
            {
                ["KeyId"] = keyId.ToString()
            }
        });

        return true;
    }

    public async Task<bool> RevokeKeyAsync(Guid keyId, string revokedBy)
    {
        // Archive current state before change
        await _repository.ArchiveAsync(keyId);

        // Change state
        var success = await _repository.RevokeAsync(keyId, revokedBy);
        if (!success) return false;

        // Evict from cache
        EvictKeyFromCache(keyId);

        // Emit telemetry
        _telemetry?.Send(new FabricTelemetryEnvelope
        {
            Module = FabricModule.Imprimatur,
            EventType = TelemetryEventType.Usage,
            EventName = "ApiKeyRevoked",
            Properties = new Dictionary<string, string>
            {
                ["KeyId"] = keyId.ToString(),
                ["RevokedBy"] = revokedBy
            }
        });

        return true;
    }

    public async Task<int> PauseKeysAsync(List<Guid> keyIds, string pausedBy)
    {
        if (keyIds.Count == 0) return 0;

        // Archive all keys before change
        await _repository.ArchiveBulkAsync(keyIds);

        // Change state
        var affected = await _repository.PauseBulkAsync(keyIds, pausedBy);

        // Evict from cache
        foreach (var keyId in keyIds)
            EvictKeyFromCache(keyId);

        // Emit telemetry
        _telemetry?.Send(new FabricTelemetryEnvelope
        {
            Module = FabricModule.Imprimatur,
            EventType = TelemetryEventType.Usage,
            EventName = "ApiKeysPaused",
            Properties = new Dictionary<string, string>
            {
                ["Count"] = affected.ToString(),
                ["PausedBy"] = pausedBy
            }
        });

        return affected;
    }

    public async Task<int> ResumeKeysAsync(List<Guid> keyIds)
    {
        if (keyIds.Count == 0) return 0;

        // Archive all keys before change
        await _repository.ArchiveBulkAsync(keyIds);

        // Change state
        var affected = await _repository.ResumeBulkAsync(keyIds);

        // No cache eviction needed - will re-cache on next use

        // Emit telemetry
        _telemetry?.Send(new FabricTelemetryEnvelope
        {
            Module = FabricModule.Imprimatur,
            EventType = TelemetryEventType.Usage,
            EventName = "ApiKeysResumed",
            Properties = new Dictionary<string, string>
            {
                ["Count"] = affected.ToString()
            }
        });

        return affected;
    }

    public async Task<int> RevokeKeysAsync(List<Guid> keyIds, string revokedBy)
    {
        if (keyIds.Count == 0) return 0;

        // Archive all keys before change
        await _repository.ArchiveBulkAsync(keyIds);

        // Change state
        var affected = await _repository.RevokeBulkAsync(keyIds, revokedBy);

        // Evict from cache
        foreach (var keyId in keyIds)
            EvictKeyFromCache(keyId);

        // Emit telemetry
        _telemetry?.Send(new FabricTelemetryEnvelope
        {
            Module = FabricModule.Imprimatur,
            EventType = TelemetryEventType.Usage,
            EventName = "ApiKeysRevoked",
            Properties = new Dictionary<string, string>
            {
                ["Count"] = affected.ToString(),
                ["RevokedBy"] = revokedBy
            }
        });

        return affected;
    }

    public async Task<IReadOnlyList<ApiKeyRecord>> GetKeysForTenantAsync(string tenantId)
    {
        return await _repository.GetByTenantAsync(tenantId, activeOnly: false);
    }

    private void EvictKeyFromCache(Guid keyId)
    {
        var keysToRemove = _validationCache
            .Where(kvp => kvp.Value.Result.KeyId == keyId)
            .Select(kvp => kvp.Key)
            .ToList();

        foreach (var key in keysToRemove)
            _validationCache.TryRemove(key, out _);
    }
}
