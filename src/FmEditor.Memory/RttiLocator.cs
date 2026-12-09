using System.Buffers.Binary;
using System.Text;

namespace FmEditor.Memory;

/// <summary>
/// Finds a C++ class's primary vtable inside a loaded module by its RTTI name, e.g. ".?AVACTUAL_PLAYER@db@@".
/// Every object of that class starts with this vtable address, so scanning the heap for it lists all objects.
/// Doing it by name (rather than a hard-coded address) keeps working across game patches.
/// </summary>
public sealed class RttiLocator
{
    private readonly byte[] _image;
    private readonly nint _base;

    private RttiLocator(byte[] image, nint moduleBase)
    {
        _image = image;
        _base = moduleBase;
    }

    /// <summary>Copies the whole module image out of the process once (a few hundred MB for game_plugin.dll).</summary>
    public static RttiLocator Load(IMemory memory, ModuleInfo module)
    {
        var image = new byte[module.Size];
        const int page = 0x1000;
        // Read page by page: a few pages of a loaded module can be unreadable; leave those as zeros.
        for (int offset = 0; offset < image.Length; offset += page)
        {
            int length = Math.Min(page, image.Length - offset);
            memory.TryReadBytes(module.BaseAddress + offset, image.AsSpan(offset, length));
        }
        return new RttiLocator(image, module.BaseAddress);
    }

    /// <summary>Returns the address of the class's primary vtable (the one whose COL offset is 0), or null.</summary>
    public nint? FindVtable(string decoratedName)
    {
        // 1. TypeDescriptor: { void* vftable; void* spare; char name[]; }, so the name sits at +0x10.
        var nameBytes = Encoding.ASCII.GetBytes(decoratedName + "\0");
        var span = _image.AsSpan();
        // The name can occur more than once (e.g. inside a longer name); try each TypeDescriptor candidate.
        for (int searchFrom = 0; ;)
        {
            int rel = span[searchFrom..].IndexOf(nameBytes);
            if (rel < 0) return null;
            int nameAt = searchFrom + rel;
            searchFrom = nameAt + 1;
            if (nameAt < 0x10) continue;
            if (FindVtableForTypeRva(span, nameAt - 0x10) is { } vtable) return vtable;
        }
    }

    private nint? FindVtableForTypeRva(ReadOnlySpan<byte> span, int typeRva)
    {
        // 2. CompleteObjectLocator: { int sig=1; int offset; int cdOffset; int typeRva; int classRva; int selfRva; }.
        //    Look for one with offset 0 pointing at our TypeDescriptor.
        for (int col = 0; col + 24 <= span.Length; col += 4)
        {
            if (BinaryPrimitives.ReadInt32LittleEndian(span[(col + 12)..]) != typeRva) continue;
            if (BinaryPrimitives.ReadInt32LittleEndian(span[col..]) != 1) continue;
            if (BinaryPrimitives.ReadInt32LittleEndian(span[(col + 4)..]) != 0) continue;
            if (BinaryPrimitives.ReadInt32LittleEndian(span[(col + 20)..]) != col) continue;

            // 3. The vtable is preceded by a pointer to its COL.
            long colAddress = (long)_base + col;
            for (int slot = 0; slot + 8 <= span.Length; slot += 8)
            {
                if (BinaryPrimitives.ReadInt64LittleEndian(span[slot..]) == colAddress)
                    return _base + slot + 8;
            }
        }
        return null;
    }
}
