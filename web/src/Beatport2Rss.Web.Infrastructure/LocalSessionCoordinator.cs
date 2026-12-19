using System.Diagnostics.CodeAnalysis;

using Beatport2Rss.Web.Application;

namespace Beatport2Rss.Web.Infrastructure;

internal sealed class LocalSessionCoordinator : ISessionCoordinator, IDisposable
{
    // Bound memory while serializing refresh and removal within this Web instance.
    private readonly SemaphoreSlim[] _locks = [.. Enumerable.Range(0, 128).Select(_ => new SemaphoreSlim(1))];

    public async ValueTask<IAsyncDisposable> AcquireAsync(string key, CancellationToken cancellationToken)
    {
        var gate = _locks[(uint)StringComparer.Ordinal.GetHashCode(key) % _locks.Length];
        await gate.WaitAsync(cancellationToken);
        return new Lease(gate);
    }

    public void Dispose()
    {
        foreach (var gate in _locks)
        {
            gate.Dispose();
        }
    }

    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The coordinator owns and disposes the shared semaphore. A lease only releases it.")]
    private sealed class Lease(SemaphoreSlim gate) : IAsyncDisposable
    {
        private SemaphoreSlim? _gate = gate;

        public ValueTask DisposeAsync()
        {
            Interlocked.Exchange(ref _gate, null)?.Release();
            return ValueTask.CompletedTask;
        }
    }
}
