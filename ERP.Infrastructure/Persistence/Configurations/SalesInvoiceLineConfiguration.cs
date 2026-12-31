namespace ERP.Infrastructure.Persistence.Configurations;

public sealed class SalesInvoiceLineConfiguration : IEntityTypeConfiguration<SalesInvoiceLine>
{
    /// <summary>Configures EF Core persistence mapping for the <see cref="SalesInvoiceLine"/> entity.</summary>
    public void Configure(EntityTypeBuilder<SalesInvoiceLine> builder)
    {
        builder.ToTable("sales_invoice_lines");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
    }
}
