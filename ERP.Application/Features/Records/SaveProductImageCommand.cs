namespace ERP.Application.Features.Records;

public sealed record SaveProductImageCommand(long ProductId, string FileName, string ContentType, long Size, Stream Content)
    : IRequest<OperationResult<string>>;
