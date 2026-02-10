namespace Fabric.Imprimatur.Models;

public class ReachInstance
{
    public Guid Id { get; set; }
    public string TenantId { get; set; } = "";
    public string SecretHash { get; set; } = "";
    public string HashSalt { get; set; } = "";
    public string? MachineName { get; set; }
    public string RegisteredBy { get; set; } = "";
    public DateTime RegisteredAt { get; set; }
    public DateTime? LastSeenAt { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? DeactivatedAt { get; set; }
    public string? DeactivatedBy { get; set; }
    public string? Notes { get; set; }
}
