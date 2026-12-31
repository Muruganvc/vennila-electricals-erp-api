namespace ERP.Infrastructure.Persistence.Configurations;

public sealed class InvoiceNumberSequenceConfiguration : IEntityTypeConfiguration<InvoiceNumberSequence>
{
    /// <summary>Configures EF Core persistence mapping for the <see cref="InvoiceNumberSequence"/> entity.</summary>
    public void Configure(EntityTypeBuilder<InvoiceNumberSequence> builder)
    {
        builder.ToTable("invoice_number_sequences");
        builder.HasKey(x => new { x.DocumentType, x.FiscalYear });
    }
}