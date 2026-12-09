using Erp.Domain.Modules.Tenancy;
using Erp.Application.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Erp.Infrastructure.Persistence;

public sealed class ErpDbContext(DbContextOptions<ErpDbContext> options, TenantContext context) : IdentityUserContext<IdentityUser>(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantMembership> TenantMemberships => Set<TenantMembership>();
    public DbSet<CompanyProfile> CompanyProfiles => Set<CompanyProfile>();
    public DbSet<CompanyRole> CompanyRoles => Set<CompanyRole>();
    private Guid? CurrentTenantId => context.Company?.Id;

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ValidateOwnership();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ValidateOwnership();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ValidateOwnership()
    {
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
                continue;
            var owner = entry.Property(x => x.TenantId);
            if (owner.CurrentValue != CurrentTenantId || owner.OriginalValue != CurrentTenantId)
                throw new InvalidOperationException("Write requires matching company context.");
        }
    }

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

        var membership = modelBuilder.Entity<TenantMembership>();
        membership.ToTable("tenant_memberships");
        membership.HasKey(x => new { x.TenantId, x.UserId });
        membership.Property(x => x.TenantId).HasColumnName("tenant_id");
        membership.Property(x => x.UserId).HasColumnName("user_id");
        membership.Property(x => x.IsActive).HasColumnName("is_active");
        membership.Property(x => x.IsOwner).HasColumnName("is_owner");
        membership.Property(x => x.RoleId).HasColumnName("role_id");
        membership.HasOne<CompanyRole>().WithMany().HasForeignKey(x => new { x.TenantId, x.RoleId })
            .OnDelete(DeleteBehavior.Restrict);
        membership.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId);
        membership.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.UserId);

        var profile = modelBuilder.Entity<CompanyProfile>();
        profile.ToTable("company_profiles");
        profile.HasKey(x => x.TenantId);
        profile.Property(x => x.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        profile.Property(x => x.Description).HasColumnName("description").HasMaxLength(1000);
        profile.HasOne<Tenant>().WithOne().HasForeignKey<CompanyProfile>(x => x.TenantId);
        profile.HasQueryFilter(x => x.TenantId == CurrentTenantId);

        var role = modelBuilder.Entity<CompanyRole>();
        role.ToTable("company_roles");
        role.HasKey(x => new { x.TenantId, x.Id });
        role.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId);
        role.Property(x => x.TenantId).HasColumnName("tenant_id");
        role.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        role.Property(x => x.Name).HasColumnName("name").HasMaxLength(64);
        role.Property(x => x.NormalizedName).HasColumnName("normalized_name").HasMaxLength(64);
        role.Property(x => x.Permissions).HasColumnName("permissions");
        role.HasIndex(x => new { x.TenantId, x.NormalizedName }).IsUnique().HasDatabaseName("ux_company_roles_name");
        role.HasQueryFilter(x => x.TenantId == CurrentTenantId);
    }
}
