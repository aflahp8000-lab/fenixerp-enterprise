using Fenix.Application;
using Fenix.Domain;
using Microsoft.EntityFrameworkCore;

namespace Fenix.Infrastructure;

public sealed class Store(DbContextOptions<Store> options) : DbContext(options), ITenantRepository, IUnitOfWork
{
    public DbSet<BusinessRecord> BusinessRecords => Set<BusinessRecord>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<AppUser> Users => Set<AppUser>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        var records = builder.Entity<BusinessRecord>();
        records.ToTable("BusinessRecords");
        records.Property(x=>x.Kind).HasMaxLength(30);
        records.Property(x=>x.Code).HasMaxLength(40);
        records.Property(x=>x.Name).HasMaxLength(120);
        records.Property(x=>x.Details).HasMaxLength(500);
        records.HasIndex(x=>new {x.TenantId,x.Kind,x.Code}).IsUnique();
        records.HasOne<Tenant>().WithMany().HasForeignKey(x=>x.TenantId).OnDelete(DeleteBehavior.Cascade);
        var tenants = builder.Entity<Tenant>();
        tenants.ToTable("Tenants");
        tenants.HasKey(t => t.Id);
        tenants.Property(t => t.Name).HasMaxLength(120).IsRequired();
        tenants.Property(t => t.Code).HasMaxLength(40).IsRequired();
        tenants.HasIndex(t => new { t.OwnerUserId, t.Code }).IsUnique();

        var users = builder.Entity<AppUser>();
        users.ToTable("Users");
        users.HasKey(u => u.Id);
        users.Property(u => u.FullName).HasMaxLength(100).IsRequired();
        users.Property(u => u.Email).HasMaxLength(254).IsRequired();
        users.Property(u => u.PasswordHash).IsRequired();
        users.HasIndex(u => u.Email).IsUnique();
    }

    public Task<List<Tenant>> List(Guid ownerUserId, int skip, int take, CancellationToken ct) =>
        Tenants.AsNoTracking()
            .Where(t => t.OwnerUserId == ownerUserId)
            .OrderBy(t => t.Code)
            .Skip(skip).Take(take).ToListAsync(ct);

    public Task<Tenant?> Find(Guid ownerUserId, Guid id, CancellationToken ct) =>
        Tenants.FirstOrDefaultAsync(t => t.OwnerUserId == ownerUserId && t.Id == id, ct);

    void ITenantRepository.Add(Tenant tenant) => Tenants.Add(tenant);
    void ITenantRepository.Remove(Tenant tenant) => Tenants.Remove(tenant);
    public async Task Save(CancellationToken ct) => await SaveChangesAsync(ct);
}
