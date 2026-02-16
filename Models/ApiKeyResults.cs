namespace Fabric.Imprimatur.Models;

public class ApiKeyCreateResult
{
    public Guid KeyId { get; set; }
    public string PlaintextKey { get; set; } = "";
    public string TenantId { get; set; } = "";
}

public class ApiKeyValidationResult
{
    public Guid KeyId { get; set; }
    public string TenantId { get; set; } = "";
}
