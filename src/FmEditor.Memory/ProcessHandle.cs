using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace FmEditor.Memory;

public sealed record ModuleInfo(string Name, string Path, nint BaseAddress, uint Size);

public enum RegionType : uint
{
    /// <summary>Heap / VirtualAlloc memory. Where game objects such as players live.</summary>
    Private = 0x20000,
    /// <summary>Memory-mapped files and shared sections (often GPU or file data).</summary>
    Mapped = 0x40000,
    /// <summary>Sections of a loaded exe/dll (e.g. its .data globals).</summary>
    Image = 0x1000000,
}

public readonly record struct MemoryRegion(nint BaseAddress, long Size, RegionType Type);

/// <summary>An opened handle to another process, with read/write access to its memory.</summary>
public sealed class ProcessHandle : IMemory, IDisposable
{
    private readonly SafeProcessHandle _handle;

    public int ProcessId { get; }
    public string ProcessName { get; }
    public bool CanWrite { get; }

    private ProcessHandle(SafeProcessHandle handle, int pid, string name, bool canWrite)
    {
        _handle = handle;
        ProcessId = pid;
        ProcessName = name;
        CanWrite = canWrite;
    }

    /// <summary>
    /// Opens the process for reading, and for writing when <paramref name="requestWrite"/> is true.
    /// Throws <see cref="Win32Exception"/> with the OS error (e.g. 5 = access denied) on failure.
    /// </summary>
    public static ProcessHandle Open(int processId, bool requestWrite = true)
    {
        var access = Native.ProcessAccess.VmRead | Native.ProcessAccess.QueryInformation;
        if (requestWrite)
            access |= Native.ProcessAccess.VmWrite | Native.ProcessAccess.VmOperation;

        var handle = Native.OpenProcess(access, false, processId);
        if (handle.IsInvalid)
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"OpenProcess({processId}) failed");

        string name;
        try { name = Process.GetProcessById(processId).ProcessName; }
        catch { name = "<unknown>"; }

        return new ProcessHandle(handle, processId, name, requestWrite);
    }

    /// <summary>True if the target is a 32-bit process running on 64-bit Windows.</summary>
    public bool Is32Bit => Native.IsWow64Process(_handle, out bool wow64) && wow64;

    /// <summary>The MSIX/Store package name, or null when the process is not packaged.</summary>
    public string? PackageFullName
    {
        get
        {
            uint length = 0;
            int rc = Native.GetPackageFullName(_handle, ref length, null);
            if (rc == Native.APPMODEL_ERROR_NO_PACKAGE) return null;
            var sb = new StringBuilder((int)length);
            rc = Native.GetPackageFullName(_handle, ref length, sb);
            return rc == 0 ? sb.ToString() : null;
        }
    }

    public IReadOnlyList<ModuleInfo> GetModules()
    {
        nint snapshot = Native.CreateToolhelp32Snapshot(Native.TH32CS_SNAPMODULE | Native.TH32CS_SNAPMODULE32, ProcessId);
        if (snapshot == Native.INVALID_HANDLE_VALUE)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateToolhelp32Snapshot failed");

        try
        {
            var modules = new List<ModuleInfo>();
            var entry = new Native.MODULEENTRY32W { dwSize = (uint)Marshal.SizeOf<Native.MODULEENTRY32W>() };
            if (Native.Module32FirstW(snapshot, ref entry))
            {
                do
                {
                    modules.Add(new ModuleInfo(entry.szModule, entry.szExePath, entry.modBaseAddr, entry.modBaseSize));
                } while (Native.Module32NextW(snapshot, ref entry));
            }
            return modules;
        }
        finally
        {
            Native.CloseHandle(snapshot);
        }
    }

    /// <summary>
    /// Committed, writable memory regions (heap, stacks, module .data). Game data such as players
    /// lives here; read-only and executable code pages are skipped.
    /// </summary>
    public IEnumerable<MemoryRegion> GetWritableRegions()
    {
        nint address = 0;
        int infoSize = Marshal.SizeOf<Native.MEMORY_BASIC_INFORMATION>();
        while (Native.VirtualQueryEx(_handle, address, out var info, infoSize) != 0)
        {
            const uint writable = Native.PAGE_READWRITE | Native.PAGE_WRITECOPY | Native.PAGE_EXECUTE_READWRITE;
            if (info.State == Native.MEM_COMMIT
                && (info.Protect & writable) != 0
                && (info.Protect & Native.PAGE_GUARD) == 0)
            {
                yield return new MemoryRegion(info.BaseAddress, (long)info.RegionSize, (RegionType)info.Type);
            }

            nint next = info.BaseAddress + info.RegionSize;
            if (next <= address) break; // overflow guard at the top of the address space
            address = next;
        }
    }

    public ModuleInfo? FindModule(string name) =>
        GetModules().FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));

    public unsafe bool TryReadBytes(nint address, Span<byte> buffer)
    {
        fixed (byte* p = buffer)
        {
            return Native.ReadProcessMemory(_handle, address, p, buffer.Length, out nint read)
                   && read == buffer.Length;
        }
    }

    public unsafe bool TryWriteBytes(nint address, ReadOnlySpan<byte> data)
    {
        if (!CanWrite) return false;
        fixed (byte* p = data)
        {
            return Native.WriteProcessMemory(_handle, address, p, data.Length, out nint written)
                   && written == data.Length;
        }
    }

    public void Dispose() => _handle.Dispose();
}
