using Fabric.Imprimatur.Models;

namespace Fabric.Imprimatur.Services;

public interface IApiKeyService
{
    /// <summary>
    /// Creates a new API key with secure hash storage.
    /// Returns plaintext key exactly once - caller must store it.
    /// </summary>
    Task<ApiKeyCreateResult> CreateKeyAsync(
        string tenantId,
        string label,
        string createdBy,
        string? notes = null);

    /// <summary>
    /// Validates a plaintext API key against stored hashes.
    /// Uses in-memory cache with 5-minute TTL for performance.
    /// Returns validation result with tenant ID, or null if invalid.
    /// </summary>
    Task<ApiKeyValidationResult?> ValidateKeyAsync(string plaintextKey);

    /// <summary>
    /// Pauses an API key - can be resumed later.
    /// Evicts from cache for instant effect.
    /// </summary>
    Task<bool> PauseKeyAsync(Guid keyId, string pausedBy);

    /// <summary>
    /// Resumes a paused API key.
    /// </summary>
    Task<bool> ResumeKeyAsync(Guid keyId);

    /// <summary>
    /// Permanently revokes an API key - cannot be undone.
    /// Evicts from cache for instant effect.
    /// </summary>
    Task<bool> RevokeKeyAsync(Guid keyId, string revokedBy);

    /// <summary>
    /// Pause multiple keys at once.
    /// Returns count of keys actually paused.
    /// </summary>
    Task<int> PauseKeysAsync(List<Guid> keyIds, string pausedBy);

    /// <summary>
    /// Resume multiple paused keys at once.
    /// Returns count of keys actually resumed.
    /// </summary>
    Task<int> ResumeKeysAsync(List<Guid> keyIds);

    /// <summary>
    /// Permanently revoke multiple keys at once.
    /// Returns count of keys actually revoked.
    /// </summary>
    Task<int> RevokeKeysAsync(List<Guid> keyIds, string revokedBy);

    /// <summary>
    /// Lists API keys for a tenant (for admin UI).
    /// SecretHash and HashSalt are excluded via [JsonIgnore].
    /// </summary>
    Task<IReadOnlyList<ApiKeyRecord>> GetKeysForTenantAsync(string tenantId);
}
