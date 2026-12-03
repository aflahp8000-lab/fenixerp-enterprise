using Microsoft.EntityFrameworkCore;
using Fenix.Domain;
using Fenix.Application;
namespace Fenix.Infrastructure;
public sealed class Store(DbContextOptions<Store> options):DbContext(options),ITenantRepository,IUnitOfWork {
 public DbSet<Tenant> Tenants=>Set<Tenant>();
 protected override void OnModelCreating(ModelBuilder b){var e=b.Entity<Tenant>();e.HasKey(x=>x.Id);e.Property(x=>x.Name).HasMaxLength(120).IsRequired();e.Property(x=>x.Code).HasMaxLength(40).IsRequired();e.HasIndex(x=>x.Code).IsUnique();}
 public Task<List<Tenant>> List(int skip,int take,CancellationToken ct)=>Tenants.AsNoTracking().OrderBy(x=>x.Code).Skip(skip).Take(take).ToListAsync(ct);
 public Task<Tenant?> Find(Guid id,CancellationToken ct)=>Tenants.SingleOrDefaultAsync(x=>x.Id==id,ct);
 void ITenantRepository.Add(Tenant t)=>Tenants.Add(t);
 void ITenantRepository.Remove(Tenant t)=>Tenants.Remove(t);
 public async Task Save(CancellationToken ct)=>await SaveChangesAsync(ct);
}