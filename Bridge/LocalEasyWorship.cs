using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;

// EasyWorship chooses a new TCP port on launch. Only use an unambiguous
// IPv4 listener owned by the local EasyWorship process in this session.
internal static class LocalEasyWorship
{
    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort,
        int family, int tableClass, uint reserved);

    [StructLayout(LayoutKind.Sequential)]
    struct TcpRow
    {
        public int State, Address, Port, RemoteAddress, RemotePort, Pid;
    }

    internal static int? Port()
    {
        if (!OperatingSystem.IsWindows()) return null;
        using var current = Process.GetCurrentProcess();
        var owners = new HashSet<int>();
        foreach (var process in Process.GetProcessesByName("EasyWorship"))
        {
            using (process)
            {
                try { if (process.SessionId == current.SessionId) owners.Add(process.Id); }
                catch (InvalidOperationException) { /* Process exited. */ }
            }
        }
        if (owners.Count == 0) return null;
        const int ipv4 = 2, ownerPidListeners = 3;
        int size = 0;
        if (GetExtendedTcpTable(IntPtr.Zero, ref size, false, ipv4, ownerPidListeners, 0) != 122) return null;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedTcpTable(buffer, ref size, false, ipv4, ownerPidListeners, 0) != 0) return null;
            var ports = new HashSet<int>();
            int count = Marshal.ReadInt32(buffer), stride = Marshal.SizeOf<TcpRow>();
            for (int i = 0; i < count; i++)
            {
                var row = Marshal.PtrToStructure<TcpRow>(buffer + sizeof(int) + i * stride);
                if (owners.Contains(row.Pid) && row.Address is 0 or 0x0100007f)
                    ports.Add((ushort)IPAddress.NetworkToHostOrder((short)row.Port));
            }
            return ports.Count == 1 ? ports.Single() : null;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
}
