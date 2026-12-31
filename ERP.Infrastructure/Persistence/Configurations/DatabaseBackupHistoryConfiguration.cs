namespace ERP.Infrastructure.Persistence.Configurations;

public sealed class DatabaseBackupHistoryConfiguration : IEntityTypeConfiguration<DatabaseBackupHistory>
{
    /// <summary>Configures EF Core persistence mapping for the <see cref="DatabaseBackupHistory"/> entity.</summary>
    public void Configure(EntityTypeBuilder<DatabaseBackupHistory> builder)
    {
        builder.ToTable("database_backup_history");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
    }
}
