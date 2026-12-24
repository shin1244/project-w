using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using Godot;

// Reads the fields of one server message in the order of the server's internal/wire/schema.txt.
// Passing it by value hands over a copy, so several receivers can each read the same message
// from the start. Fields that do not fit the message throw; Done tells whether the values made sense.
public ref struct MessageReader
{
    private ReadOnlySpan<byte> _rest;
    private bool _invalid;

    public MessageReader(ReadOnlySpan<byte> fields) { _rest = fields; _invalid = false; }

    // Every field was read and none held a value its type does not allow (a negative amount, a
    // position that is not a number, an unknown word).
    public readonly bool Done => !_invalid && _rest.IsEmpty;
    public readonly bool AtEnd => _rest.IsEmpty;

    public ReadOnlySpan<byte> Bytes(uint count)
    {
        if (count > (uint)_rest.Length) throw new InvalidDataException("message cut short");
        var taken = _rest[..(int)count];
        _rest = _rest[(int)count..];
        return taken;
    }

    public byte Byte() => Bytes(1)[0];

    // LEB128: seven bits at a time, the low ones first.
    public uint UInt()
    {
        ulong value = Varint();
        if (value > uint.MaxValue) throw new InvalidDataException("number too long");
        return (uint)value;
    }

    // Zigzag: the sign is in the lowest bit.
    public long Long()
    {
        ulong value = Varint();
        return (long)(value >> 1) ^ -(long)(value & 1);
    }

    public int Int()
    {
        long value = Long();
        if (value is >= int.MinValue and <= int.MaxValue) return (int)value;
        _invalid = true;
        return 0;
    }

    // An Int or a Long that is never negative.
    public int Count() => (int)NotNegative(Int());
    public long Amount() => NotNegative(Long());

    public float Float()
    {
        float value = BinaryPrimitives.ReadSingleLittleEndian(Bytes(4));
        if (float.IsFinite(value)) return value;
        _invalid = true;
        return 0;
    }

    public Vector3 Point() => new(Float(), 0, Float());

    public bool Bool() => Word(2) == 1;

    // The position of a word in its schema list of count words.
    public int Word(int count)
    {
        byte value = Byte();
        if (value < count) return value;
        _invalid = true;
        return 0;
    }

    public string Text() => Encoding.UTF8.GetString(Bytes(UInt()));

    // How many entries a list holds. Every entry takes at least a byte, so a larger number is wrong.
    public int Entries()
    {
        uint count = UInt();
        if (count > (uint)_rest.Length) throw new InvalidDataException("message cut short");
        return (int)count;
    }

    private long NotNegative(long value)
    {
        if (value >= 0) return value;
        _invalid = true;
        return 0;
    }

    private ulong Varint()
    {
        ulong value = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            byte part = Byte();
            value |= (ulong)(part & 0x7F) << shift;
            if (part < 0x80) return value;
        }
        throw new InvalidDataException("number too long");
    }
}
