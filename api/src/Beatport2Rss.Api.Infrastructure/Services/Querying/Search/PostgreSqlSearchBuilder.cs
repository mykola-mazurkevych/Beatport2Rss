using System.Linq.Expressions;

using Beatport2Rss.Api.Application.Interfaces.Querying.Search;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace Beatport2Rss.Api.Infrastructure.Services.Querying.Search;

internal sealed class PostgreSqlSearchBuilder : ISearchBuilder
{
    public IQueryable<T> Apply<T>(
        IQueryable<T> source,
        string? search,
        params Expression<Func<T, object?>>[] fields)
    {
        if (fields.Length == 0 || string.IsNullOrWhiteSpace(search))
        {
            return source;
        }

        var term = search.Trim()
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
        var pattern = $"%{term}%";

        Expression<Func<string, bool>> matches = value => EF.Functions.ILike(value, pattern, "\\");
        var like = (MethodCallExpression)matches.Body;

        var parameter = fields[0].Parameters[0];
        Expression predicate = Match(fields[0], parameter, like);
        foreach (var field in fields.Skip(1))
        {
            predicate = Expression.OrElse(predicate, Match(field, parameter, like));
        }

        return source.Where(Expression.Lambda<Func<T, bool>>(predicate, parameter));
    }

    private static MethodCallExpression Match<T>(Expression<Func<T, object?>> field, ParameterExpression parameter, MethodCallExpression like)
    {
        var body = field.Body is UnaryExpression { NodeType: ExpressionType.Convert } conversion && conversion.Type == typeof(object)
            ? conversion.Operand
            : field.Body;
        var column = ReplacingExpressionVisitor.Replace(field.Parameters[0], parameter, body);

        // Cast mapped value objects to text in SQL while retaining their CLR type in the query model.
        var text = column.Type == typeof(string)
            ? column
            : Expression.Convert(Expression.Convert(column, typeof(object)), typeof(string));
        return like.Update(like.Object, [like.Arguments[0], text, like.Arguments[2], like.Arguments[3]]);
    }
}
