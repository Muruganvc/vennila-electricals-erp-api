using ERP.Application.Abstractions.Auditing;
using ERP.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;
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
        var auditEntries = CaptureAuditEntries();
        if (auditEntries.Count == 0)
            return base.SaveChanges(acceptAllChangesOnSuccess);

        using var transaction = BeginAuditTransaction();
        var result = base.SaveChanges(acceptAllChangesOnSuccess);
        FinalizeAuditEntries(auditEntries);

        if (!acceptAllChangesOnSuccess)
            SuspendAuditedEntries(auditEntries);

        try
        {
            AddRange(auditEntries.Select(item => item.AuditLog));
            base.SaveChanges(acceptAllChangesOnSuccess: true);
        }
        finally
        {
            if (!acceptAllChangesOnSuccess)
                RestoreAuditedEntries(auditEntries);
        }

        transaction?.Commit();
        return result;
    }

    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        ApplyAuditMetadata();
        AdvanceVersions();
        var auditEntries = CaptureAuditEntries();
        if (auditEntries.Count == 0)
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);

        await using var transaction = await BeginAuditTransactionAsync(cancellationToken);
        var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        FinalizeAuditEntries(auditEntries);

        if (!acceptAllChangesOnSuccess)
            SuspendAuditedEntries(auditEntries);

        try
        {
            AddRange(auditEntries.Select(item => item.AuditLog));
            await base.SaveChangesAsync(acceptAllChangesOnSuccess: true, cancellationToken: cancellationToken);
        }
        finally
        {
            if (!acceptAllChangesOnSuccess)
                RestoreAuditedEntries(auditEntries);
        }

        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private List<PendingAuditEntry> CaptureAuditEntries()
    {
        var now = DateTimeOffset.UtcNow;
        var userId = currentUser.UserId;
        var auditLogs = ChangeTracker.Entries()
            .Where(entry => entry.Entity is not AuditLog &&
                entry.Entity is not DatabaseBackupHistory &&
                entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(entry => CreateAuditEntry(entry, now, userId))
            .OfType<PendingAuditEntry>()
            .ToArray();

        return auditLogs.ToList();
    }

    private PendingAuditEntry? CreateAuditEntry(EntityEntry entry, DateTimeOffset occurredAt, long? userId)
    {
        var state = entry.State;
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

        var originalValues = entry.Properties.ToDictionary(property => property.Metadata.Name, property => property.OriginalValue);
        var currentValues = entry.Properties.ToDictionary(property => property.Metadata.Name, property => property.CurrentValue);
        var modifiedProperties = entry.Properties.Where(property => property.IsModified)
            .Select(property => property.Metadata.Name)
            .ToHashSet(StringComparer.Ordinal);
        var auditLog = new AuditLog
        {
            UserId = userId,
            CreatedBy = userId,
            ModifiedBy = userId,
            Action = action,
            EntityType = entry.Metadata.ClrType.Name,
            EntityId = GetEntityId(entry),
            OccurredAt = occurredAt,
            CorrelationId = currentUser.CorrelationId,
            IpAddress = currentUser.IpAddress,
            ChangesJson = JsonSerializer.SerializeToDocument(changes)
        };

        return new PendingAuditEntry(entry.Entity, entry, state, auditLog, changes, originalValues, currentValues, modifiedProperties);
    }

    private static string? GetEntityId(EntityEntry entry)
    {
        var key = entry.Metadata.FindPrimaryKey();
        return key is null
            ? null
            : string.Join(",", key.Properties.Select(property =>
                entry.Property(property.Name).CurrentValue?.ToString() ?? string.Empty));
    }

    private static void FinalizeAuditEntries(IEnumerable<PendingAuditEntry> auditEntries)
    {
        foreach (var pending in auditEntries)
        {
            foreach (var property in pending.Entry.Properties)
                pending.CurrentValues[property.Metadata.Name] = property.CurrentValue;

            if (pending.State != EntityState.Added)
                continue;

            pending.AuditLog.EntityId = GetEntityId(pending.Entry);
            var key = pending.Entry.Metadata.FindPrimaryKey();
            if (key is null)
                continue;

            foreach (var property in key.Properties)
                pending.Changes[property.Name] = new { @new = pending.Entry.Property(property.Name).CurrentValue };

            pending.AuditLog.ChangesJson = JsonSerializer.SerializeToDocument(pending.Changes);
        }
    }

    private void SuspendAuditedEntries(IEnumerable<PendingAuditEntry> auditEntries)
    {
        foreach (var pending in auditEntries)
            pending.Entry.State = pending.State == EntityState.Deleted ? EntityState.Detached : EntityState.Unchanged;
    }

    private void RestoreAuditedEntries(IEnumerable<PendingAuditEntry> auditEntries)
    {
        foreach (var pending in auditEntries)
        {
            var entry = Entry(pending.Entity);
            if (entry.State == EntityState.Detached)
                entry.State = EntityState.Unchanged;

            if (pending.State == EntityState.Added)
            {
                entry.State = EntityState.Added;
                continue;
            }

            entry.State = EntityState.Unchanged;
            foreach (var property in entry.Properties)
            {
                var name = property.Metadata.Name;
                if (pending.OriginalValues.TryGetValue(name, out var originalValue))
                    property.OriginalValue = originalValue;
                if (pending.CurrentValues.TryGetValue(name, out var currentValue))
                    property.CurrentValue = currentValue;
                property.IsModified = pending.ModifiedProperties.Contains(name);
            }

            if (pending.State == EntityState.Deleted)
                entry.State = EntityState.Deleted;
        }
    }

    private IDbContextTransaction? BeginAuditTransaction() =>
        Database.IsRelational() && Database.CurrentTransaction is null
            ? Database.BeginTransaction()
            : null;

    private async Task<IDbContextTransaction?> BeginAuditTransactionAsync(CancellationToken cancellationToken) =>
        Database.IsRelational() && Database.CurrentTransaction is null
            ? await Database.BeginTransactionAsync(cancellationToken)
            : null;

    private sealed record PendingAuditEntry(
        object Entity,
        EntityEntry Entry,
        EntityState State,
        AuditLog AuditLog,
        Dictionary<string, object?> Changes,
        Dictionary<string, object?> OriginalValues,
        Dictionary<string, object?> CurrentValues,
        HashSet<string> ModifiedProperties);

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