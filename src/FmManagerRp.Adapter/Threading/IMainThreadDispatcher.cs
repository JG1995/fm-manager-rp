using System;

namespace FmManagerRp.Adapter.Threading;

public interface IMainThreadDispatcher
{
    bool IsMainThread { get; }

    void Post(Action action);

    T Invoke<T>(Func<T> callback);
}
