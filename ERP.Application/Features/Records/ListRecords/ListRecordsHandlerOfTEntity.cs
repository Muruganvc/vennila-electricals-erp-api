namespace ERP.Application.Features.Records;

public sealed class ListRecordsHandler<TEntity>(IUnitOfWork unitOfWork)
    : IRequestHandler<ListRecordsQuery<TEntity>, OperationResult<PageResult<RecordDto>>>
    where TEntity : Entity
{
    /// <summary>Returns a filtered and paginated list of entity records.</summary>
    public async Task<OperationResult<PageResult<RecordDto>>> Handle(
        ListRecordsQuery<TEntity> request,
        CancellationToken cancellationToken)
    {
        var query = unitOfWork.Repository<TEntity>().Query();
        query = RecordQuery.ApplySearch(query, request.Query.Search);
        query = RecordQuery.ApplyFilters(query, request.Query.Filters);
        var count = await query.CountAsync(cancellationToken);
        query = RecordQuery.ApplySorting(query, request.Query.SortBy, request.Query.SortDirection);
        var page = Math.Max(1, request.Query.Page);
        var pageSize = Math.Clamp(request.Query.PageSize, 1, 200);
        var entities = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        var items = entities.Select(RecordMapper.ToRecord).ToArray();
        await RecordEnricher.EnrichAsync(unitOfWork, entities, items, cancellationToken);
        return OperationResult<PageResult<RecordDto>>.Success(
            new PageResult<RecordDto>(items, count, page, pageSize));
    }
}
