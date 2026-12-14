using System.Diagnostics.CodeAnalysis;

using Beatport2Rss.Common.Domain.Exceptions;
using Beatport2Rss.Common.Domain.Interfaces;

using Light.GuardClauses;

namespace Beatport2Rss.Api.Domain.Sessions;

public readonly record struct AccessToken :
    IValueObject
{
    private AccessToken(string value, AccessTokenType type)
    {
        Value = value;
        Type = type;
    }

    public string Value { get; }
    public AccessTokenType Type { get; }

    public static AccessToken Create([NotNull] string? value, AccessTokenType type) =>
        new(value.MustNotBeNullOrWhiteSpace(_ => new InvalidValueObjectValueException(string.Empty)),
            type.MustBeValidEnumValue(_ => new InvalidValueObjectValueException(string.Empty)));

    public static AccessToken Bearer([NotNull] string? value) =>
        Create(value, AccessTokenType.Bearer);

    public bool Equals(AccessToken other) => StringComparer.Ordinal.Equals(Value, other.Value) && Type == other.Type;
    public override int GetHashCode() => HashCode.Combine(Value, Type);
    public override string ToString() => $"{Type} {Value}";
}
