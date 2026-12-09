using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace FmEditor.Memory;

/// <summary>
/// Abstraction over "some address space". The real implementation talks to the game process;
/// tests use a byte[]-backed fake so decoding logic can be verified without FM running.
/// </summary>
public interface IMemory
{
    /// <summary>Fills <paramref name="buffer"/> completely, or returns false.</summary>
    bool TryReadBytes(nint address, Span<byte> buffer);

    /// <summary>Writes all of <paramref name="data"/>, or returns false.</summary>
    bool TryWriteBytes(nint address, ReadOnlySpan<byte> data);
}

public static class MemoryExtensions
{
    public static T Read<T>(this IMemory memory, nint address) where T : unmanaged
    {
        Span<byte> buffer = stackalloc byte[Unsafe.SizeOf<T>()];
        if (!memory.TryReadBytes(address, buffer))
            throw new MemoryAccessException($"Read of {typeof(T).Name} at 0x{address:X} failed.");
        return MemoryMarshal.Read<T>(buffer);
    }

    public static void Write<T>(this IMemory memory, nint address, T value) where T : unmanaged
    {
        Span<byte> buffer = stackalloc byte[Unsafe.SizeOf<T>()];
        MemoryMarshal.Write(buffer, in value);
        if (!memory.TryWriteBytes(address, buffer))
            throw new MemoryAccessException($"Write of {typeof(T).Name} at 0x{address:X} failed.");
    }

    public static byte[] ReadBytes(this IMemory memory, nint address, int count)
    {
        var buffer = new byte[count];
        if (!memory.TryReadBytes(address, buffer))
            throw new MemoryAccessException($"Read of {count} bytes at 0x{address:X} failed.");
        return buffer;
    }

    public static nint ReadPointer(this IMemory memory, nint address) => memory.Read<nint>(address);

    /// <summary>
    /// Follows a Cheat-Engine-style pointer chain: [[base + o0] + o1] + ... + oN.
    /// Every offset except the last is dereferenced.
    /// </summary>
    public static nint ResolvePointerChain(this IMemory memory, nint baseAddress, params int[] offsets)
    {
        nint address = baseAddress;
        for (int i = 0; i < offsets.Length - 1; i++)
        {
            address = memory.ReadPointer(address + offsets[i]);
            if (address == 0)
                throw new MemoryAccessException($"Null pointer at chain step {i}.");
        }
        return offsets.Length == 0 ? address : address + offsets[^1];
    }
}

public sealed class MemoryAccessException(string message) : Exception(message);
