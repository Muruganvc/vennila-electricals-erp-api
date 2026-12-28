namespace ERP.Domain.Entities;

public sealed class BrandCategory
{
    public long BrandId { get; set; }
    public long CategoryId { get; set; }
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}
