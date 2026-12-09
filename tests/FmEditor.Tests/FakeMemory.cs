using System.Buffers.Binary;
using System.Text;
using FmEditor.Memory;

namespace FmEditor.Tests;

/// <summary>A sparse fake address space for testing decoders without the game running.</summary>
public sealed class FakeMemory : IMemory
{
    private readonly SortedDictionary<long, byte[]> _blocks = new();

    public byte[] Map(nint address, int size)
    {
        var block = new byte[size];
        _blocks[address] = block;
        return block;
    }

    public void WritePointer(nint address, nint value) => this.Write(address, (long)value);

    /// <summary>Lays out { int32 length; utf8 } at <paramref name="address"/>.</summary>
    public void WriteLengthPrefixed(nint address, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var block = Map(address, 4 + bytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(block, bytes.Length);
        bytes.CopyTo(block, 4);
    }

    public bool TryReadBytes(nint address, Span<byte> buffer)
    {
        if (!TryFind(address, buffer.Length, out var block, out int offset)) return false;
        block.AsSpan(offset, buffer.Length).CopyTo(buffer);
        return true;
    }

    public bool TryWriteBytes(nint address, ReadOnlySpan<byte> data)
    {
        if (!TryFind(address, data.Length, out var block, out int offset)) return false;
        data.CopyTo(block.AsSpan(offset));
        return true;
    }

    private bool TryFind(nint address, int length, out byte[] block, out int offset)
    {
        foreach (var (start, bytes) in _blocks)
        {
            if (address >= start && address + length <= start + bytes.Length)
            {
                block = bytes;
                offset = (int)(address - start);
                return true;
            }
        }
        block = [];
        offset = 0;
        return false;
    }
}
