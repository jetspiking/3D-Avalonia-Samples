using System;
using System.Threading;

namespace nbod3d.App.Graphics;

internal static class Disposable
{
    private sealed class AnonymousDisposable : IDisposable
    {
        private Action? _dispose;

        public AnonymousDisposable(Action dispose)
        {
            _dispose = dispose;
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref _dispose, null)?.Invoke();
        }
    }

    public static IDisposable Create(Action dispose)
    {
        if (dispose is null)
        {
            throw new ArgumentNullException(nameof(dispose));
        }

        return new AnonymousDisposable(dispose);
    }
}
