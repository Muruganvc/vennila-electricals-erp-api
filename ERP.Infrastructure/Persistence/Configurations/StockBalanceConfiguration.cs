namespace ERP.Infrastructure.Persistence.Configurations;

public sealed class StockBalanceConfiguration : IEntityTypeConfiguration<StockBalance>
{
    /// <summary>Configures EF Core persistence mapping for the <see cref="StockBalance"/> entity.</summary>
    public void Configure(EntityTypeBuilder<StockBalance> builder)
    {
        builder.ToTable("stock_balances");
        builder.HasKey(x => new { x.ProductId, x.StockLocationId });
    }
}
