namespace D_Mendez_Empanadas.Web.Services;

public sealed class SalesWriteGate
{
    private readonly SemaphoreSlim semaphore = new(1);

    public async Task<T> Run<T>(Func<Task<T>> operation, CancellationToken token)
    {
        await semaphore.WaitAsync(token);
        try
        {
            return await operation();
        }
        finally
        {
            semaphore.Release();
        }
    }
}
