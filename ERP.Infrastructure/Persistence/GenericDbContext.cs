using ERP.Application.Abstractions.Auditing;
using ERP.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using System.Text.Json;

namespace ERP.Infrastructure.Persistence;

public abstract class GenericDbContext<TContext>(
    DbContextOptions<TContext> options,
    ICurrentUserService currentUser) : DbContext(options)
    where TContext : DbContext
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyAuditMetadata();
        AdvanceVersions();
        AddAuditLogs();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        ApplyAuditMetadata();
        AdvanceVersions();
        AddAuditLogs();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void AddAuditLogs()
    {
        var now = DateTimeOffset.UtcNow;
        var userId = currentUser.UserId;
        var auditLogs = ChangeTracker.Entries()
            .Where(entry => entry.Entity is not AuditLog &&
                entry.Entity is not DatabaseBackupHistory &&
                entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(entry => CreateAuditLog(entry, now, userId))
            .OfType<AuditLog>()
            .ToArray();

        if (auditLogs.Length > 0)
            AddRange(auditLogs);
    }

    private AuditLog? CreateAuditLog(EntityEntry entry, DateTimeOffset occurredAt, long? userId)
    {
        var action = entry.State switch
        {
            EntityState.Added => "Created",
            EntityState.Modified => "Updated",
            EntityState.Deleted => "Deleted",
            _ => throw new InvalidOperationException($"Cannot audit entity state '{entry.State}'.")
        };
        var changes = new Dictionary<string, object?>(StringComparer.Ordinal);

        foreach (var property in entry.Properties)
        {
            var name = property.Metadata.Name;
            if (IsAuditMetadata(name) || IsSensitive(name) ||
                entry.State == EntityState.Modified && !property.IsModified)
                continue;

            changes[name] = entry.State switch
            {
                EntityState.Added => new { @new = property.CurrentValue },
                EntityState.Modified => new { old = property.OriginalValue, @new = property.CurrentValue },
                EntityState.Deleted => new { old = property.OriginalValue },
                _ => throw new InvalidOperationException($"Cannot audit entity state '{entry.State}'.")
            };
        }

        if (entry.State == EntityState.Modified && changes.Count == 0)
            return null;

        var key = entry.Metadata.FindPrimaryKey();
        var entityId = key is null
            ? null
            : string.Join(",", key.Properties.Select(property =>
                entry.Property(property.Name).CurrentValue?.ToString() ?? string.Empty));

        return new AuditLog
        {
            UserId = userId,
            CreatedBy = userId,
            ModifiedBy = userId,
            Action = action,
            EntityType = entry.Metadata.ClrType.Name,
            EntityId = entityId,
            OccurredAt = occurredAt,
            CorrelationId = currentUser.CorrelationId,
            IpAddress = currentUser.IpAddress,
            ChangesJson = JsonSerializer.SerializeToDocument(changes)
        };
    }

    private static bool IsAuditMetadata(string propertyName) =>
        propertyName is "CreatedAt" or "UpdatedAt" or "OccurredAt" or "CreatedBy" or "ModifiedBy" or "Version";

    private static bool IsSensitive(string propertyName) =>
        propertyName.Contains("password", StringComparison.OrdinalIgnoreCase) ||
        propertyName.Contains("token", StringComparison.OrdinalIgnoreCase) ||
        propertyName.Contains("secret", StringComparison.OrdinalIgnoreCase) ||
        propertyName.Contains("credential", StringComparison.OrdinalIgnoreCase) ||
        propertyName.Contains("connectionstring", StringComparison.OrdinalIgnoreCase) ||
        propertyName.Contains("apikey", StringComparison.OrdinalIgnoreCase) ||
        propertyName.Contains("signingkey", StringComparison.OrdinalIgnoreCase);

    private void AdvanceVersions()
    {
        ChangeTracker.DetectChanges();

        foreach (var entry in ChangeTracker.Entries<IVersionedEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.Version = 1;
            }
            else if (entry.State == EntityState.Modified)
            {
                var version = entry.Property(nameof(IVersionedEntity.Version));
                version.CurrentValue = (long)version.OriginalValue! + 1;
            }
        }
    }

    private void ApplyAuditMetadata()
    {
        ChangeTracker.DetectChanges();
        var now = DateTimeOffset.UtcNow;
        var userId = currentUser.UserId;

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Added)
            {
                SetIfDefault(entry, "CreatedAt", now);
                SetIfDefault(entry, "AssignedAt", now);
                SetIfDefault(entry, "OccurredAt", now);

                var updatedAt = entry.Metadata.FindProperty("UpdatedAt");
                if (updatedAt?.ClrType == typeof(DateTimeOffset))
                    SetIfDefault(entry, "UpdatedAt", now);

                SetValueIfPresent(entry, "CreatedBy", userId);
                if (entry.Entity is AuditLog)
                    SetValueIfPresent(entry, "UserId", userId);
            }
            else if (entry.State == EntityState.Modified)
            {
                SetValueIfPresent(entry, "UpdatedAt", now);
                SetValueIfPresent(entry, "ModifiedBy", userId);
            }
        }
    }

    private static void SetIfDefault(EntityEntry entry, string propertyName, DateTimeOffset value)
    {
        if (entry.Metadata.FindProperty(propertyName) is null)
            return;

        var property = entry.Property(propertyName);
        if (property.CurrentValue is null || property.CurrentValue is DateTimeOffset timestamp && timestamp == default)
            property.CurrentValue = value;
    }

    private static void SetValueIfPresent(EntityEntry entry, string propertyName, object? value)
    {
        if (entry.Metadata.FindProperty(propertyName) is not null)
            entry.Property(propertyName).CurrentValue = value;
    }
}