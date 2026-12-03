using Fenix.Domain;

namespace Fenix.Application;

public record TenantInput(string Name, string Code, bool IsActive);

public interface ITenantRepository
{
    Task<List<Tenant>> List(Guid ownerUserId, int skip, int take, CancellationToken ct);
    Task<Tenant?> Find(Guid ownerUserId, Guid id, CancellationToken ct);
    void Add(Tenant tenant);
    void Remove(Tenant tenant);
}

public interface IUnitOfWork
{
    Task Save(CancellationToken ct);
}

public sealed class TenantQueries(ITenantRepository repository)
{
    public Task<List<Tenant>> List(Guid owner, int skip, int take, CancellationToken ct) =>
        repository.List(owner, skip, take, ct);

    public Task<Tenant?> Find(Guid owner, Guid id, CancellationToken ct) =>
        repository.Find(owner, id, ct);
}

public sealed class TenantCommands(ITenantRepository repository, IUnitOfWork unitOfWork)
{
    public static bool Valid(TenantInput input) =>
        !string.IsNullOrWhiteSpace(input.Name) &&
        input.Name.Trim().Length <= 120 &&
        !string.IsNullOrWhiteSpace(input.Code) &&
        input.Code.Trim().Length >= 2 &&
        input.Code.Trim().Length <= 40 &&
        input.Code.Trim().All(c => char.IsLetterOrDigit(c) || c is '-' or '_');

    private static void Apply(Tenant tenant, TenantInput input)
    {
        tenant.Name = input.Name.Trim();
        tenant.Code = input.Code.Trim().ToUpperInvariant();
        tenant.IsActive = input.IsActive;
    }

    public async Task<Tenant> Create(Guid owner, TenantInput input, CancellationToken ct)
    {
        var tenant = new Tenant { OwnerUserId = owner };
        Apply(tenant, input);
        repository.Add(tenant);
        await unitOfWork.Save(ct);
        return tenant;
    }

    public async Task<Tenant?> Update(Guid owner, Guid id, TenantInput input, CancellationToken ct)
    {
        var tenant = await repository.Find(owner, id, ct);
        if (tenant is null) return null;
        Apply(tenant, input);
        await unitOfWork.Save(ct);
        return tenant;
    }

    public async Task<bool> Delete(Guid owner, Guid id, CancellationToken ct)
    {
        var tenant = await repository.Find(owner, id, ct);
        if (tenant is null) return false;
        repository.Remove(tenant);
        await unitOfWork.Save(ct);
        return true;
    }
}
