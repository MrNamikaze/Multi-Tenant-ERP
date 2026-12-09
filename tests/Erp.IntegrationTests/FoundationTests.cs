using System.Net;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Erp.IntegrationTests;

public class FoundationTests
{
    [Fact]
    public async Task FreshDatabaseBecomesReadyAfterMigrationAndEnforcesUniqueSlugs()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17.7-alpine").Build();
        await postgres.StartAsync();
        await using var host = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Erp", postgres.GetConnectionString()));
        using var client = host.CreateClient();
        Assert.Contains("System status", await client.GetStringAsync("/"));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health/ready")).StatusCode);

        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        Assert.False(database.Database.HasPendingModelChanges());
        await database.Database.MigrateAsync();
        await database.Database.MigrateAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);

        database.Tenants.Add(new Tenant("company-a", "Company A"));
        await database.SaveChangesAsync();
        Assert.Equal("Company A", (await database.Tenants.AsNoTracking().SingleAsync()).Name);
        database.Tenants.Add(new Tenant("company-a", "Duplicate"));
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => database.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
    }
}
