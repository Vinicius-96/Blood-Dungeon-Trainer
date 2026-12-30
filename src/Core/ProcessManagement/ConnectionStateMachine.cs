namespace Trainer.Core.ProcessManagement;

public enum ConnectionState
{
    Initializing, Detecting, WaitingForGame, Connecting, Connected,
    Disconnecting, Disconnected, IncompatibleVersion, AccessDenied, Error
}

/// <summary>The only place where the connection state changes.</summary>
public sealed class ConnectionStateMachine
{
    private static readonly Dictionary<ConnectionState, ConnectionState[]> Allowed = new()
    {
        [ConnectionState.Initializing] = [ConnectionState.Detecting, ConnectionState.Error],
        [ConnectionState.Detecting] = [ConnectionState.WaitingForGame, ConnectionState.Connecting, ConnectionState.Disconnecting, ConnectionState.Error],
        [ConnectionState.WaitingForGame] = [ConnectionState.Connecting, ConnectionState.Disconnecting, ConnectionState.Error],
        [ConnectionState.Connecting] = [ConnectionState.Connected, ConnectionState.IncompatibleVersion, ConnectionState.AccessDenied, ConnectionState.WaitingForGame, ConnectionState.Disconnecting, ConnectionState.Error],
        [ConnectionState.Connected] = [ConnectionState.WaitingForGame, ConnectionState.Disconnecting, ConnectionState.Error],
        [ConnectionState.Disconnecting] = [ConnectionState.Disconnected],
        [ConnectionState.Disconnected] = [ConnectionState.Detecting],
        [ConnectionState.IncompatibleVersion] = [ConnectionState.WaitingForGame, ConnectionState.Disconnecting, ConnectionState.Error],
        [ConnectionState.AccessDenied] = [ConnectionState.WaitingForGame, ConnectionState.Disconnecting, ConnectionState.Error],
        [ConnectionState.Error] = [ConnectionState.WaitingForGame, ConnectionState.Disconnecting],
    };

    public ConnectionState Current { get; private set; } = ConnectionState.Initializing;
    public event Action<ConnectionState, ConnectionState>? Changed;

    public static bool CanMove(ConnectionState from, ConnectionState to) => Allowed[from].Contains(to);

    public void MoveTo(ConnectionState next)
    {
        if (next == Current) return;
        if (!CanMove(Current, next)) throw new InvalidOperationException($"{Current} → {next} is not allowed");
        var previous = Current;
        Current = next;
        Changed?.Invoke(previous, next);
    }
}
