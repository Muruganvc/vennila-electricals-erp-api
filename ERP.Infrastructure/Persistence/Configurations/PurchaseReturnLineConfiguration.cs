namespace ERP.Infrastructure.Persistence.Configurations;

public sealed class PurchaseReturnLineConfiguration : IEntityTypeConfiguration<PurchaseReturnLine>
{
    /// <summary>Configures EF Core persistence mapping for the <see cref="PurchaseReturnLine"/> entity.</summary>
    public void Configure(EntityTypeBuilder<PurchaseReturnLine> builder)
    {
        builder.ToTable("purchase_return_lines");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
    }
}
