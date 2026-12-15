using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ClaudeCodeGraphicalCLI;

/// <summary>Startet einen Prozess in einer Windows-Pseudokonsole (ConPTY) – so läuft die echte Claude-CLI im eigenen Fenster.</summary>
public sealed class PtySession : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct COORD { public short X, Y; public COORD(short x, short y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO
    {
        public int cb; public string lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }
    [StructLayout(LayoutKind.Sequential)] struct STARTUPINFOEX { public STARTUPINFO StartupInfo; public IntPtr lpAttributeList; }

    [DllImport("kernel32.dll", SetLastError = true)] static extern bool CreatePipe(out SafeFileHandle r, out SafeFileHandle w, IntPtr attrs, uint size);
    [DllImport("kernel32.dll")] static extern int CreatePseudoConsole(COORD size, SafeFileHandle input, SafeFileHandle output, uint flags, out IntPtr hPC);
    [DllImport("kernel32.dll")] static extern int ResizePseudoConsole(IntPtr hPC, COORD size);
    [DllImport("kernel32.dll")] static extern void ClosePseudoConsole(IntPtr hPC);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr attr, IntPtr value, IntPtr size, IntPtr prev, IntPtr ret);
    [DllImport("kernel32.dll")] static extern void DeleteProcThreadAttributeList(IntPtr list);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcessW(string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string cwd, ref STARTUPINFOEX si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    const uint EXTENDED_STARTUPINFO_PRESENT = 0x00080000, CREATE_UNICODE_ENVIRONMENT = 0x00000400;
    static readonly IntPtr PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE = (IntPtr)0x00020016;

    IntPtr hPC, hProcess, hThread, attrList;
    SafeFileHandle inWrite, outRead;
    FileStream inStream, outStream;
    int pid;
    bool disposed;
    readonly object gate = new();

    public bool Running { get; private set; }
    public event Action<byte[]> Output;
    public event Action<int> Exited;

    public void Start(string commandLine, string workDir, IDictionary<string, string> env, short cols, short rows)
    {
        SafeFileHandle inRead, outWrite;
        if (!CreatePipe(out inRead, out inWrite, IntPtr.Zero, 0)) throw new Win32Exception();
        if (!CreatePipe(out outRead, out outWrite, IntPtr.Zero, 0)) throw new Win32Exception();
        int hr = CreatePseudoConsole(new COORD(cols, rows), inRead, outWrite, 0, out hPC);
        if (hr != 0) throw new Win32Exception(hr, "CreatePseudoConsole fehlgeschlagen");
        inRead.Dispose(); outWrite.Dispose();

        IntPtr size = IntPtr.Zero;
        InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
        attrList = Marshal.AllocHGlobal(size);
        if (!InitializeProcThreadAttributeList(attrList, 1, 0, ref size)) throw new Win32Exception();
        if (!UpdateProcThreadAttribute(attrList, 0, PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE, hPC, (IntPtr)IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
            throw new Win32Exception();

        var si = new STARTUPINFOEX();
        si.StartupInfo.cb = Marshal.SizeOf<STARTUPINFOEX>();
        si.lpAttributeList = attrList;

        var sb = new StringBuilder();
        foreach (var kv in env.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase)) sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\0');
        sb.Append('\0');
        IntPtr envPtr = Marshal.StringToHGlobalUni(sb.ToString());
        try
        {
            if (!CreateProcessW(null, new StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, false,
                    EXTENDED_STARTUPINFO_PRESENT | CREATE_UNICODE_ENVIRONMENT, envPtr, workDir, ref si, out var pi))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Prozess konnte nicht gestartet werden");
            hProcess = pi.hProcess; hThread = pi.hThread; pid = pi.dwProcessId;
        }
        finally { Marshal.FreeHGlobal(envPtr); }

        inStream = new FileStream(inWrite, FileAccess.Write, 4096, false);
        outStream = new FileStream(outRead, FileAccess.Read, 4096, false);
        Running = true;

        Task.Run(ReadLoop);
        Task.Run(() =>
        {
            WaitForSingleObject(hProcess, 0xFFFFFFFF);
            GetExitCodeProcess(hProcess, out var code);
            Thread.Sleep(150);                      // letzte Ausgabe abholen lassen
            Running = false;
            lock (gate) { if (hPC != IntPtr.Zero) { ClosePseudoConsole(hPC); hPC = IntPtr.Zero; } }
            if (!disposed) Exited?.Invoke((int)code);
        });
    }

    void ReadLoop()
    {
        var buf = new byte[16384];
        try
        {
            int n;
            while ((n = outStream.Read(buf, 0, buf.Length)) > 0)
            {
                var chunk = new byte[n]; Buffer.BlockCopy(buf, 0, chunk, 0, n);
                Output?.Invoke(chunk);
            }
        }
        catch { }
    }

    public void Write(string text)
    {
        if (!Running || inStream == null) return;
        try { var b = Encoding.UTF8.GetBytes(text); inStream.Write(b, 0, b.Length); inStream.Flush(); } catch { }
    }

    public void Resize(int cols, int rows)
    {
        lock (gate) { if (hPC != IntPtr.Zero && cols > 0 && rows > 0) ResizePseudoConsole(hPC, new COORD((short)cols, (short)rows)); }
    }

    public void Kill()
    {
        try { if (pid != 0) Process.GetProcessById(pid).Kill(true); } catch { }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (Running) Kill();
        lock (gate) { if (hPC != IntPtr.Zero) { ClosePseudoConsole(hPC); hPC = IntPtr.Zero; } }
        try { inStream?.Dispose(); } catch { }
        try { outStream?.Dispose(); } catch { }
        if (hProcess != IntPtr.Zero) CloseHandle(hProcess);
        if (hThread != IntPtr.Zero) CloseHandle(hThread);
        if (attrList != IntPtr.Zero) { DeleteProcThreadAttributeList(attrList); Marshal.FreeHGlobal(attrList); attrList = IntPtr.Zero; }
    }
}
