using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;

// A connection owns one slot until its socket is closed. All listener
// generations share this budget, including clients finishing during a restart.
internal sealed class PhoneClients
{
    const int Limit = 6;
    int active;
    internal int Active => Volatile.Read(ref active);

    internal void Queue(
        TcpClient client,
        Predicate<IPAddress> allowed,
        Action<TcpClient, IPAddress> serve
    )
    {
        bool queued = false;
        try
        {
            if (Interlocked.Increment(ref active) > Limit)
                return;
            queued = ThreadPool.QueueUserWorkItem(_ => Run(client, allowed, serve));
        }
        catch (Exception error) when (Recoverable(error))
        {
            RecordFailure(error);
        }
        finally
        {
            // A failed handoff still belongs to the accepting thread.
            if (!queued)
                Release(client);
        }
    }

    void Run(TcpClient client, Predicate<IPAddress> allowed, Action<TcpClient, IPAddress> serve)
    {
        try
        {
            // The peer may have disconnected even before this first lookup.
            var endpoint = client.Client?.RemoteEndPoint as IPEndPoint;
            if (endpoint != null && allowed(endpoint.Address))
                serve(client, endpoint.Address);
        }
        catch (Exception error) when (Recoverable(error))
        {
            RecordFailure(error);
        }
        finally
        {
            Release(client);
        }
    }

    void Release(TcpClient client)
    {
        try
        {
            client.Close();
        }
        catch (Exception error) when (Recoverable(error))
        {
            RecordFailure(error);
        }
        finally
        {
            Interlocked.Decrement(ref active);
        }
    }

    static bool Recoverable(Exception error) =>
        !(
            error is OutOfMemoryException
            || error is StackOverflowException
            || error is AccessViolationException
            || error is ThreadAbortException
        );

    static void RecordFailure(Exception error)
    {
        // No addresses, headers, tokens or request data in diagnostics.
        System.Diagnostics.Trace.WriteLine("Phone client closed (" + error.GetType().Name + ")");
    }
}
