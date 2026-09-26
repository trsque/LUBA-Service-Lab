using System.Buffers.Binary;
using System.Text;

namespace LubaLinkInspector.Protocol;

public sealed class ProtoWriter
{
    private readonly MemoryStream _stream = new();

    public ProtoWriter Varint(int fieldNumber, ulong value)
    {
        WriteVarint((ulong)(fieldNumber << 3));
        WriteVarint(value);
        return this;
    }

    public ProtoWriter Bytes(int fieldNumber, ReadOnlySpan<byte> value)
    {
        WriteVarint((ulong)((fieldNumber << 3) | 2));
        WriteVarint((ulong)value.Length);
        _stream.Write(value);
        return this;
    }

    public ProtoWriter String(int fieldNumber, string value) =>
        Bytes(fieldNumber, Encoding.UTF8.GetBytes(value));

    public byte[] ToArray() => _stream.ToArray();

    private void WriteVarint(ulong value)
    {
        while (value >= 0x80)
        {
            _stream.WriteByte((byte)(value | 0x80));
            value >>= 7;
        }
        _stream.WriteByte((byte)value);
    }
}

public readonly record struct ProtoField(int Number, int WireType, ulong Varint, byte[]? Bytes)
{
    public string? Utf8 => Bytes is null ? null : Encoding.UTF8.GetString(Bytes);
}

public static class ProtoReader
{
    public static IReadOnlyList<ProtoField> ReadFields(ReadOnlySpan<byte> data)
    {
        var result = new List<ProtoField>();
        var offset = 0;
        while (offset < data.Length)
        {
            if (!TryReadVarint(data, ref offset, out var tag) || tag == 0) break;
            var fieldNumber = (int)(tag >> 3);
            var wireType = (int)(tag & 0x07);
            switch (wireType)
            {
                case 0:
                    if (!TryReadVarint(data, ref offset, out var value)) return result;
                    result.Add(new ProtoField(fieldNumber, wireType, value, null));
                    break;
                case 1:
                    if (offset + 8 > data.Length) return result;
                    result.Add(new ProtoField(fieldNumber, wireType,
                        BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(offset, 8)), null));
                    offset += 8;
                    break;
                case 2:
                    if (!TryReadVarint(data, ref offset, out var lengthValue)) return result;
                    if (lengthValue > int.MaxValue || offset + (int)lengthValue > data.Length) return result;
                    var bytes = data.Slice(offset, (int)lengthValue).ToArray();
                    offset += (int)lengthValue;
                    result.Add(new ProtoField(fieldNumber, wireType, 0, bytes));
                    break;
                case 5:
                    if (offset + 4 > data.Length) return result;
                    result.Add(new ProtoField(fieldNumber, wireType,
                        BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4)), null));
                    offset += 4;
                    break;
                default:
                    return result;
            }
        }
        return result;
    }

    public static ProtoField? Find(IReadOnlyList<ProtoField> fields, int number)
    {
        foreach (var field in fields)
            if (field.Number == number)
                return field;
        return null;
    }

    private static bool TryReadVarint(ReadOnlySpan<byte> data, ref int offset, out ulong value)
    {
        value = 0;
        for (var shift = 0; shift < 64 && offset < data.Length; shift += 7)
        {
            var current = data[offset++];
            value |= (ulong)(current & 0x7F) << shift;
            if ((current & 0x80) == 0) return true;
        }
        return false;
    }
}
