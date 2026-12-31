namespace ERP.Application.Features.Records;

internal static class RecordQuery
{
    private static readonly MethodInfo OrderByMethod = typeof(Queryable).GetMethods()
        .Single(method => method.Name == nameof(Queryable.OrderBy) && method.GetParameters().Length == 2);
    private static readonly MethodInfo OrderByDescendingMethod = typeof(Queryable).GetMethods()
        .Single(method => method.Name == nameof(Queryable.OrderByDescending) && method.GetParameters().Length == 2);

    /// <summary>Filters the query so each search token matches at least one safe string field.</summary>
    public static IQueryable<TEntity> ApplySearch<TEntity>(IQueryable<TEntity> query, string? search)
        where TEntity : Entity
    {
        if (string.IsNullOrWhiteSpace(search)) return query;
        var chunks = Regex.Matches(search.Trim().ToLowerInvariant(), @"[a-z]+|\d+")
            .Select(match => match.Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (chunks.Length == 0) return query;

        var parameter = Expression.Parameter(typeof(TEntity), "entity");
        var stringProperties = typeof(TEntity).GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => property.PropertyType == typeof(string) && property.CanRead && !RecordMapper.IsSensitive(property))
            .ToArray();
        if (stringProperties.Length == 0) return query;

        Expression? allChunks = null;
        foreach (var chunk in chunks)
        {
            Expression? chunkInAnyProperty = null;
            foreach (var property in stringProperties)
            {
                var member = Expression.Property(parameter, property);
                var lowerMember = Expression.Call(member, nameof(string.ToLower), Type.EmptyTypes);
                var contains = Expression.Call(lowerMember, nameof(string.Contains), Type.EmptyTypes, Expression.Constant(chunk));
                chunkInAnyProperty = chunkInAnyProperty is null ? contains : Expression.OrElse(chunkInAnyProperty, contains);
            }
            allChunks = allChunks is null ? chunkInAnyProperty : Expression.AndAlso(allChunks, chunkInAnyProperty!);
        }
        return allChunks is null ? query : query.Where(Expression.Lambda<Func<TEntity, bool>>(allChunks, parameter));
    }

    /// <summary>Applies supported field filters to an entity query.</summary>
    public static IQueryable<TEntity> ApplyFilters<TEntity>(IQueryable<TEntity> query, IReadOnlyDictionary<string, string>? filters)
        where TEntity : Entity
    {
        if (filters is null) return query;
        foreach (var (key, value) in filters)
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            var property = RecordMapper.ResolveProperty(typeof(TEntity), key);
            if (property is null || RecordMapper.IsSensitive(property) || !IsFilterable(property.PropertyType)) continue;
            var parameter = Expression.Parameter(typeof(TEntity), "entity");
            var member = Expression.Property(parameter, property);
            var targetType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            object? parsed;
            if (key.Equals("status", StringComparison.OrdinalIgnoreCase))
                parsed = value.Equals("active", StringComparison.OrdinalIgnoreCase) || value.Equals("true", StringComparison.OrdinalIgnoreCase);
            else if (targetType == typeof(Guid))
            {
                if (!Guid.TryParse(value, out var guid)) continue;
                parsed = guid;
            }
            else
            {
                try { parsed = Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture); }
                catch (Exception exception) when (exception is FormatException or InvalidCastException or OverflowException) { continue; }
            }
            var constant = Expression.Constant(parsed, targetType);
            Expression left = member;
            if (Nullable.GetUnderlyingType(property.PropertyType) is not null) left = Expression.Property(member, "Value");
            query = query.Where(Expression.Lambda<Func<TEntity, bool>>(Expression.Equal(left, constant), parameter));
        }
        return query;
    }

    /// <summary>Orders an entity query by a safe property, defaulting to its identifier.</summary>
    public static IQueryable<TEntity> ApplySorting<TEntity>(IQueryable<TEntity> query, string? sortBy, string? direction)
        where TEntity : Entity
    {
        var property = RecordMapper.ResolveProperty(typeof(TEntity), sortBy ?? string.Empty) ?? typeof(TEntity).GetProperty("Id")!;
        if (RecordMapper.IsSensitive(property)) property = typeof(TEntity).GetProperty("Id")!;
        var parameter = Expression.Parameter(typeof(TEntity), "entity");
        var selector = Expression.Lambda(Expression.Property(parameter, property), parameter);
        var method = string.Equals(direction, "desc", StringComparison.OrdinalIgnoreCase) ? OrderByDescendingMethod : OrderByMethod;
        return (IQueryable<TEntity>)method.MakeGenericMethod(typeof(TEntity), property.PropertyType).Invoke(null, [query, selector])!;
    }

    private static bool IsFilterable(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(string) || type == typeof(bool) || type.IsEnum || type.IsPrimitive || type == typeof(decimal) || type == typeof(Guid) || type == typeof(DateOnly) || type == typeof(DateTimeOffset);
    }
}
