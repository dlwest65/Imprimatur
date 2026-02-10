using Fabric.Imprimatur.Models;

namespace Fabric.Imprimatur.Services;

public interface IImprimaturService
{
    Task<Guid> RegisterReachInstanceAsync(
        string tenantId,
        string plaintextSecret,
        string registeredBy,
        string? machineName = null,
        string? notes = null);

    Task<ReachInstance?> ValidateReachInstanceAsync(
        string tenantId,
        string plaintextSecret);

    Task<bool> DeactivateReachInstanceAsync(
        Guid instanceId,
        string deactivatedBy);

    Task<bool> ReactivateReachInstanceAsync(Guid instanceId);

    Task<IReadOnlyList<ReachInstance>> GetInstancesForTenantAsync(
        string tenantId,
        bool activeOnly = true);
}
