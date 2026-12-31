namespace ERP.Infrastructure.Persistence.Configurations;

public sealed class StockTransferLineConfiguration : IEntityTypeConfiguration<StockTransferLine>
{
    /// <summary>Configures EF Core persistence mapping for the <see cref="StockTransferLine"/> entity.</summary>
    public void Configure(EntityTypeBuilder<StockTransferLine> builder)
    {
        builder.ToTable("stock_transfer_lines");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
    }
}
