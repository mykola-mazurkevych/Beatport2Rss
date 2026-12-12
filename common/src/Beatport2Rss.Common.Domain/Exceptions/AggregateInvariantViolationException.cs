namespace Beatport2Rss.Common.Domain.Exceptions;

public sealed class AggregateInvariantViolationException(string message) : Exception(message);
