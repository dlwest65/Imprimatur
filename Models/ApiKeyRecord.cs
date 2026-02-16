using System.Text.Json.Serialization;

namespace Fabric.Imprimatur.Models;

public enum ApiKeyStatus
{
    Active,
    Paused,
    Revoked
}

public class ApiKeyRecord
{
    public Guid Id { get; set; }
    public string TenantId { get; set; } = "";

    [JsonIgnore]
    public string SecretHash { get; set; } = "";

    [JsonIgnore]
    public string HashSalt { get; set; } = "";

    public string Label { get; set; } = "";
    public ApiKeyStatus Status { get; set; } = ApiKeyStatus.Active;
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime? LastUsedAt { get; set; }
    public DateTime? DeactivatedAt { get; set; }
    public string? DeactivatedBy { get; set; }
    public string? Notes { get; set; }
}
