using HomeDevice.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace HomeDeviceManage.IntegrationTests.Infrastructure;

/// <summary>
/// 整個測試集合共用一個 PostgreSQL 容器（Testcontainers，需要 Docker）。
/// 每個測試再各自建立一個全新的資料庫並套用 Migration，測試之間資料互不影響。
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17").Build();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    /// <summary>建立一個空的資料庫並回傳連線字串（尚未套用 Migration）</summary>
    public async Task<string> CreateEmptyDatabaseAsync(CancellationToken cancellationToken = default)
    {
        var databaseName = $"test_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(_container.GetConnectionString()))
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", connection);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        return new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = databaseName }.ConnectionString;
    }

    /// <summary>建立資料庫並套用所有 Migration（含 Seed 的樓層與房間）</summary>
    public async Task<string> CreateMigratedDatabaseAsync(CancellationToken cancellationToken = default)
    {
        var connectionString = await CreateEmptyDatabaseAsync(cancellationToken);
        await using var db = CreateDbContext(connectionString, TimeProvider.System);
        await db.Database.MigrateAsync(cancellationToken);
        return connectionString;
    }

    public static AppDbContext CreateDbContext(string connectionString, TimeProvider timeProvider) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options, timeProvider);
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "Postgres";
}
