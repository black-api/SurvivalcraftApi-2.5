using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Comms;

public class UdpTransmitter : ITransmitter, IDisposable {
    private sealed class Slot {
        public readonly AddressFamily Family;

        public volatile Socket Socket;

        public int Port = -1;

        public int DeadFlag;

        public long LastReplaceTimestamp;

        public SocketError RepeatedError;

        public long RepeatedErrorTimestamp;

        public volatile int SimulatedError;

        public bool IsDead => Volatile.Read(in DeadFlag) != 0;

        public Slot(AddressFamily family) {
            Family = family;
        }
    }

    private volatile bool IsDisposed;

    private Task Task;

    private readonly Slot Slot4 = new Slot(AddressFamily.InterNetwork);

    private readonly Slot Slot6 = new Slot(AddressFamily.InterNetworkV6);

    private static readonly SocketError[] DeadSocketErrors = new SocketError[3] {
        SocketError.NotConnected,
        SocketError.NotSocket,
        SocketError.Shutdown
    };

    private static readonly SocketError[] BenignErrors = new SocketError[3] {
        SocketError.TimedOut,
        SocketError.Interrupted,
        SocketError.ConnectionReset
    };

    private const double PersistentErrorTime = 1.0;

    private const double MinReplaceInterval = 1.0;

    internal volatile bool SimulateIPv6ReplaceFailure = false;

    internal static volatile bool SimulateIPv6MembershipFailure = false;

    internal int Replacements;

    public bool HasIPv6 => Slot6.Port >= 0;

    public int IPv6Port => Slot6.Port;

    public static IPAddress IPV4BroadcastAddress { get; } = IPAddress.Broadcast;

    public static IPAddress IPV6BroadcastAddress { get; } = IPAddress.Parse("ff08::1");

    public int MaxPacketSize { get; set; } = 1024;

    public IPEndPoint Address { get; private set; }

    public event Action<Exception> Error;

    public event Action<string> Debug;

    public event Action<Packet> PacketReceived;

    public UdpTransmitter(int localPort = 0) {
        try {
            Slot4.Socket = CreateSocket(AddressFamily.InterNetwork, localPort);
            Slot4.Port = ((IPEndPoint)Slot4.Socket.LocalEndPoint).Port;
            if (Address == null) {
                try {
                    using Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                    socket.Bind(new IPEndPoint(IPAddress.Any, 0));
                    socket.Connect("8.8.8.8", 12345);
                    Address = new IPEndPoint(((IPEndPoint)socket.LocalEndPoint).Address, Slot4.Port);
                }
                catch (Exception) {
                    Address = new IPEndPoint(IPAddress.None, Slot4.Port);
                }
            }
        }
        catch (Exception ex2) {
            SocketException ex3 = ex2 as SocketException;
            Slot4.Socket?.Dispose();
            Slot4.Socket = null;
            Slot4.Port = -1;
            if (ex3 != null && IsPortUnavailable(ex3, localPort)) {
                throw ToAddressAlreadyInUse(ex3, localPort, AddressFamily.InterNetwork);
            }
        }
        try {
            Slot6.Socket = CreateSocket(AddressFamily.InterNetworkV6, localPort);
            Slot6.Port = ((IPEndPoint)Slot6.Socket.LocalEndPoint).Port;
            if (Address == null) {
                try {
                    using Socket socket2 = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp);
                    socket2.SetSocketOption(SocketOptionLevel.IPv6, SocketOptionName.IPv6Only, optionValue: true);
                    socket2.Bind(new IPEndPoint(IPAddress.IPv6Any, 0));
                    socket2.Connect("2001:4860:4860::8888", 12345);
                    Address = new IPEndPoint(((IPEndPoint)socket2.LocalEndPoint).Address, Slot6.Port);
                }
                catch (Exception) {
                    Address = new IPEndPoint(IPAddress.IPv6None, Slot6.Port);
                }
            }
        }
        catch (Exception ex5) {
            SocketException ex6 = ex5 as SocketException;
            Slot6.Socket?.Dispose();
            Slot6.Socket = null;
            Slot6.Port = -1;
            if (ex6 != null && ex6.SocketErrorCode == SocketError.AddressAlreadyInUse) {
                DisposeSockets();
                throw ex6;
            }
        }
        if (Slot4.Socket == null && Slot6.Socket == null) {
            throw new InvalidOperationException("No network connectivity.");
        }
        try {
            Task = new Task(TaskFunction, TaskCreationOptions.LongRunning);
            Task.Start();
        }
        catch (Exception) {
            DisposeSockets();
            throw;
        }
    }

    public void Dispose() {
        if (!IsDisposed) {
            IsDisposed = true;
            Task.Wait();
            DisposeSockets();
        }
    }

    public void SimulateError(AddressFamily family, SocketError error) {
        GetSlot(family).SimulatedError = (int)error;
    }

    public void SendPacket(Packet packet) {
        CheckNotDisposed();
        Slot slot = GetSlot(packet.Address.AddressFamily);
        if (slot == null || slot.IsDead) {
            return;
        }
        Socket socket = slot.Socket;
        if (socket == null) {
            return;
        }
        try {
            socket.SendTo(packet.Bytes, packet.Address);
        }
        catch (SocketException error) {
            if (slot.Socket == socket) {
                if (IsDeadSocketError(error)) {
                    MarkDead(slot, error);
                }
                else {
                    InvokeError(error);
                }
            }
        }
        catch (ObjectDisposedException) when (!IsDisposed) {
        }
    }

    private void TaskFunction() {
        Platform.SetThreadName("UdpTransmitter");
        List<Socket> list = new List<Socket>();
        byte[] array = new byte[65536];
        while (!IsDisposed) {
            try {
                if (Slot4.IsDead) {
                    TryReplace(Slot4);
                }
                if (Slot6.IsDead) {
                    TryReplace(Slot6);
                }
                list.Clear();
                AddToSelect(Slot4, list);
                AddToSelect(Slot6, list);
                if (list.Count == 0) {
                    Platform.Sleep(100);
                    continue;
                }
                try {
                    Socket.Select(list, null, null, 100000);
                }
                catch (SocketException error) {
                    HandleReceiveError(Slot4, error);
                    HandleReceiveError(Slot6, error);
                    continue;
                }
                foreach (Socket item in list) {
                    Slot slot = GetSlot(item.AddressFamily);
                    EndPoint remoteEP = ((item.AddressFamily == AddressFamily.InterNetwork) ? new IPEndPoint(IPAddress.Any, 0) : new IPEndPoint(IPAddress.IPv6Any, 0));
                    int num;
                    try {
                        num = item.ReceiveFrom(array, ref remoteEP);
                    }
                    catch (Exception ex) {
                        if (ex is SocketException error2) {
                            HandleReceiveError(slot, error2);
                            continue;
                        }
                        if (ex is ObjectDisposedException && !IsDisposed) {
                            MarkDead(slot, null);
                            continue;
                        }
                        throw;
                    }
                    slot.RepeatedError = SocketError.Success;
                    byte[] array2 = new byte[num];
                    Array.Copy(array, array2, num);
                    try {
                        InvokePacketReceived((IPEndPoint)remoteEP, array2);
                    }
                    catch (Exception ex) {
                        InvokeError(ex);
                    }
                }
            }
            catch (Exception ex) {
                InvokeError(ex);
                Platform.Sleep(10);
            }
        }
    }

    private void AddToSelect(Slot slot, List<Socket> sockets) {
        Socket socket = slot.Socket;
        if (socket != null && !slot.IsDead) {
            int simulatedError = slot.SimulatedError;
            if (simulatedError != 0) {
                HandleReceiveError(slot, new SocketException(simulatedError));
            }
            else {
                sockets.Add(socket);
            }
        }
    }

    private void HandleReceiveError(Slot slot, SocketException error) {
        if (slot.Socket == null || slot.IsDead) {
            return;
        }
        if (IsDeadSocketError(error)) {
            MarkDead(slot, error);
        }
        else {
            if (Array.IndexOf(BenignErrors, error.SocketErrorCode) >= 0) {
                return;
            }
            long timestamp = Stopwatch.GetTimestamp();
            if (slot.RepeatedError == error.SocketErrorCode) {
                if (timestamp - slot.RepeatedErrorTimestamp >= (long)(1.0 * (double)Stopwatch.Frequency)) {
                    Interlocked.Exchange(ref slot.DeadFlag, 1);
                    return;
                }
            }
            else {
                slot.RepeatedError = error.SocketErrorCode;
                slot.RepeatedErrorTimestamp = timestamp;
                InvokeError(error);
            }
            Platform.Sleep(10);
        }
    }

    private void MarkDead(Slot slot, Exception error) {
        if (Interlocked.Exchange(ref slot.DeadFlag, 1) == 0 && error != null) {
            InvokeError(error);
        }
    }

    private void TryReplace(Slot slot) {
        long timestamp = Stopwatch.GetTimestamp();
        if (slot.LastReplaceTimestamp != 0L && timestamp - slot.LastReplaceTimestamp < (long)(1.0 * (double)Stopwatch.Frequency)) {
            return;
        }
        slot.LastReplaceTimestamp = timestamp;
        slot.Socket?.Dispose();
        slot.Socket = null;
        try {
            if (slot.Family == AddressFamily.InterNetworkV6 && SimulateIPv6ReplaceFailure) {
                throw new SocketException(10047);
            }
            slot.Socket = CreateSocket(slot.Family, slot.Port);
            slot.RepeatedError = SocketError.Success;
            slot.SimulatedError = 0;
            Interlocked.Increment(ref Replacements);
            Volatile.Write(ref slot.DeadFlag, 0);
            Platform.Trace($"UdpTransmitter {Address} replaced its {slot.Family} socket on port {slot.Port}.");
        }
        catch (Exception error) {
            InvokeError(error);
        }
    }

    private Slot GetSlot(AddressFamily family) {
        if (family != AddressFamily.InterNetwork) {
            return Slot6;
        }
        return Slot4;
    }

    private void CheckNotDisposed() {
        if (IsDisposed) {
            throw new ObjectDisposedException("UdpTransmitter");
        }
    }

    private static Socket CreateSocket(AddressFamily family, int port) {
        Socket socket = new Socket(family, SocketType.Dgram, ProtocolType.Udp);
        try {
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.Broadcast, optionValue: true);
            if (family == AddressFamily.InterNetworkV6) {
                socket.SetSocketOption(SocketOptionLevel.IPv6, SocketOptionName.IPv6Only, optionValue: true);
                try {
                    if (SimulateIPv6MembershipFailure) {
                        throw new SocketException(10049);
                    }
                    socket.SetSocketOption(SocketOptionLevel.IPv6, SocketOptionName.AddMembership, new IPv6MulticastOption(IPV6BroadcastAddress));
                }
                catch (SocketException) {
                }
                socket.Bind(new IPEndPoint(IPAddress.IPv6Any, port));
            }
            else {
                socket.Bind(new IPEndPoint(IPAddress.Any, port));
            }
            socket.ReceiveTimeout = 1000;
            return socket;
        }
        catch {
            socket.Dispose();
            throw;
        }
    }

    private static bool IsDeadSocketError(SocketException error) {
        return Array.IndexOf(DeadSocketErrors, error.SocketErrorCode) >= 0;
    }

    private static bool IsPortUnavailable(SocketException error, int localPort) {
        if (error.SocketErrorCode != SocketError.AddressAlreadyInUse) {
            if (localPort != 0) {
                return error.SocketErrorCode == SocketError.AccessDenied;
            }
            return false;
        }
        return true;
    }

    private static SocketException ToAddressAlreadyInUse(SocketException error, int port, AddressFamily family) {
        if (error.SocketErrorCode == SocketError.AddressAlreadyInUse) {
            return error;
        }
        Platform.Trace(string.Format("UdpTransmitter {0} bind to port {1} failed with {2} ({3}), reporting it as {4}.", new object[5]
        {
            family,
            port,
            error.SocketErrorCode,
            error.NativeErrorCode,
            SocketError.AddressAlreadyInUse
        }));
        return new SocketException(10048);
    }

    private void DisposeSockets() {
        Slot4.Socket?.Dispose();
        Slot4.Socket = null;
        Slot6.Socket?.Dispose();
        Slot6.Socket = null;
    }

    private void InvokePacketReceived(IPEndPoint address, byte[] bytes) {
        PacketReceived?.Invoke(new Packet(address, bytes));
    }

    private void InvokeError(Exception error) {
        try {
            Error?.Invoke(error);
        }
        catch (Exception ex) {
            Platform.Trace($"UdpTransmitter {Address} Error handler threw {ex.GetType().Name}: {ex.Message}");
        }
    }

    [Conditional("DEBUG")]
    private void InvokeDebug(string format, params object[] args) {
        Action<string> action;
        if ((action = Debug) != null) {
            action(string.Format(format, args));
        }
    }
}
