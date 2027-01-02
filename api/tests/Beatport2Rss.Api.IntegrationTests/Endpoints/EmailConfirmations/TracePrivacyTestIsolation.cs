using Xunit;

namespace Beatport2Rss.Api.IntegrationTests.Endpoints.EmailConfirmations;

// The tracer listens to HTTP activity across the entire test process.
[CollectionDefinition(DisableParallelization = true)]
public sealed class TracePrivacyTestIsolation;
