using Erp.Domain.Modules.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Erp.Infrastructure.Persistence;

public sealed class ErpDbContext(DbContextOptions<ErpDbContext> options) : IdentityUserContext<IdentityUser>(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<IdentityUser>().ToTable("users");
        var tenant = modelBuilder.Entity<Tenant>();
        tenant.ToTable("tenants", table =>
        {
            table.HasCheckConstraint("ck_tenants_slug", "slug ~ '^[a-z0-9]+(-[a-z0-9]+)*$'");
            table.HasCheckConstraint("ck_tenants_status", "status IN ('active', 'suspended')");
        });
        tenant.HasKey(x => x.Id);
        tenant.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        tenant.Property(x => x.Slug).HasColumnName("slug").HasMaxLength(63);
        tenant.Property(x => x.Name).HasColumnName("name").HasMaxLength(160);
        tenant.Property(x => x.Status).HasColumnName("status").HasMaxLength(16);
        tenant.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
        tenant.Property(x => x.Timezone).HasColumnName("timezone").HasMaxLength(64);
        tenant.HasIndex(x => x.Slug).IsUnique().HasDatabaseName("ux_tenants_slug");
    }
}
