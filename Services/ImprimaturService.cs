using Fabric.Imprimatur.Data;
using Fabric.Imprimatur.Hashing;
using Fabric.Imprimatur.Models;
using Fabric.Telemetry;

namespace Fabric.Imprimatur.Services;

public class ImprimaturService : IImprimaturService
{
    private readonly ImprimaturRepository _repository;
    private readonly ITelemetrySink? _telemetry;

    public ImprimaturService(ImprimaturRepository repository, ITelemetrySink? telemetry = null)
    {
        _repository = repository;
        _telemetry = telemetry;
    }

    public async Task<Guid> RegisterReachInstanceAsync(
        string tenantId,
        string plaintextSecret,
        string registeredBy,
        string? machineName = null,
        string? notes = null)
    {
        var (hash, salt) = SecretHasher.HashSecret(plaintextSecret);

        var instance = new ReachInstance
        {
            TenantId = tenantId,
            SecretHash = hash,
            HashSalt = salt,
            MachineName = machineName,
            RegisteredBy = registeredBy,
            Notes = notes
        };

        var id = await _repository.InsertInstanceAsync(instance);

        _telemetry?.Send(new FabricTelemetryEnvelope
        {
            Module = FabricModule.Imprimatur,
            TenantId = tenantId,
            EventType = TelemetryEventType.Usage,
            EventName = "ReachInstanceRegistered",
            Properties =
            {
                ["InstanceId"] = id.ToString(),
                ["MachineName"] = machineName ?? "",
                ["RegisteredBy"] = registeredBy
            }
        });

        return id;
    }

    public async Task<ReachInstance?> ValidateReachInstanceAsync(
        string tenantId,
        string plaintextSecret)
    {
        var instances = await _repository.GetByTenantAsync(tenantId, activeOnly: true);

        foreach (var instance in instances)
        {
            if (SecretHasher.VerifySecret(plaintextSecret, instance.SecretHash, instance.HashSalt))
            {
                await _repository.UpdateLastSeenAsync(instance.Id);

                _telemetry?.Send(new FabricTelemetryEnvelope
                {
                    Module = FabricModule.Imprimatur,
                    TenantId = tenantId,
                    EventType = TelemetryEventType.Usage,
                    EventName = "ReachInstanceValidated",
                    Properties =
                    {
                        ["InstanceId"] = instance.Id.ToString(),
                        ["MachineName"] = instance.MachineName ?? ""
                    }
                });

                return instance;
            }
        }

        _telemetry?.Send(new FabricTelemetryEnvelope
        {
            Module = FabricModule.Imprimatur,
            TenantId = tenantId,
            EventType = TelemetryEventType.Error,
            Severity = TelemetrySeverity.Warning,
            EventName = "ReachInstanceValidationFailed",
            Properties =
            {
                ["ActiveInstanceCount"] = instances.Count.ToString()
            }
        });

        return null;
    }

    public async Task<bool> DeactivateReachInstanceAsync(Guid instanceId, string deactivatedBy)
    {
        var result = await _repository.DeactivateAsync(instanceId, deactivatedBy);

        if (result)
        {
            _telemetry?.Send(new FabricTelemetryEnvelope
            {
                Module = FabricModule.Imprimatur,
                EventType = TelemetryEventType.Usage,
                EventName = "ReachInstanceDeactivated",
                Properties =
                {
                    ["InstanceId"] = instanceId.ToString(),
                    ["DeactivatedBy"] = deactivatedBy
                }
            });
        }

        return result;
    }

    public async Task<bool> ReactivateReachInstanceAsync(Guid instanceId)
    {
        var result = await _repository.ReactivateAsync(instanceId);

        if (result)
        {
            _telemetry?.Send(new FabricTelemetryEnvelope
            {
                Module = FabricModule.Imprimatur,
                EventType = TelemetryEventType.Usage,
                EventName = "ReachInstanceReactivated",
                Properties =
                {
                    ["InstanceId"] = instanceId.ToString()
                }
            });
        }

        return result;
    }

    public async Task<IReadOnlyList<ReachInstance>> GetInstancesForTenantAsync(
        string tenantId,
        bool activeOnly = true)
    {
        return await _repository.GetByTenantAsync(tenantId, activeOnly);
    }
}
