using FluentResults;

namespace Beatport2Rss.Common.FluentResults.Errors;

public sealed class BadGatewayError(string message) :
    Error(message);
