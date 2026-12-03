using Fenix.Domain;
namespace Fenix.Application;
public record TenantInput(string Name,string Code,bool IsActive);
public interface ITenantRepository {
 Task<List<Tenant>> List(int skip,int take,CancellationToken ct);
 Task<Tenant?> Find(Guid id,CancellationToken ct);
 void Add(Tenant tenant);
 void Remove(Tenant tenant);
}
public interface IUnitOfWork { Task Save(CancellationToken ct); }
public sealed class TenantQueries(ITenantRepository repo) {
 public Task<List<Tenant>> List(int skip,int take,CancellationToken ct)=>repo.List(skip,take,ct);
 public Task<Tenant?> Find(Guid id,CancellationToken ct)=>repo.Find(id,ct);
}
public sealed class TenantCommands(ITenantRepository repo,IUnitOfWork uow) {
 public static bool Valid(TenantInput input)=>!string.IsNullOrWhiteSpace(input.Name)&&input.Name.Trim().Length<=120&&!string.IsNullOrWhiteSpace(input.Code)&&input.Code.Trim().Length<=40;
 static void Apply(Tenant t,TenantInput input){t.Name=input.Name.Trim();t.Code=input.Code.Trim().ToUpperInvariant();t.IsActive=input.IsActive;}
 public async Task<Tenant> Create(TenantInput input,CancellationToken ct){var t=new Tenant();Apply(t,input);repo.Add(t);await uow.Save(ct);return t;}
 public async Task<Tenant?> Update(Guid id,TenantInput input,CancellationToken ct){var t=await repo.Find(id,ct);if(t is null)return null;Apply(t,input);await uow.Save(ct);return t;}
 public async Task<bool> Delete(Guid id,CancellationToken ct){var t=await repo.Find(id,ct);if(t is null)return false;repo.Remove(t);await uow.Save(ct);return true;}
}