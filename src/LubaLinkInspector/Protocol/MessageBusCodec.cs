using System.Buffers.Binary;
using System.Text;

namespace LubaLinkInspector.Protocol;

public sealed record MessageBusPacket(
    byte Sender,
    byte Receiver,
    byte Command,
    byte SubCommand,
    ushort Sequence,
    byte[] Data,
    bool CrcValid)
{
    public string Text => Encoding.UTF8.GetString(Data).TrimEnd('\0');
    public string Summary =>
        $"MessageBus {Sender}→{Receiver}, cmd {Command}/{SubCommand}, {Data.Length} байт" +
        (CrcValid ? string.Empty : " — CRC НЕВЕРЕН");
}

public static class MessageBusCodec
{
    public static byte[] Create(byte sender, byte receiver, byte command, byte subCommand,
        ushort sequence, ReadOnlySpan<byte> payload)
    {
        if (payload.Length > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(payload));

        var result = new byte[10 + payload.Length + 2];
        result[0] = 0xA5;
        result[1] = 0x5A;
        result[2] = sender;
        result[3] = receiver;
        result[4] = command;
        result[5] = subCommand;
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(6, 2), (ushort)payload.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(8, 2), sequence);
        payload.CopyTo(result.AsSpan(10));
        var crc = Crc16.Compute(result.AsSpan(0, result.Length - 2));
        result[^2] = (byte)(crc >> 8);
        result[^1] = (byte)(crc & 0xFF);
        return result;
    }

    public static bool TryParse(ReadOnlySpan<byte> data, out MessageBusPacket? packet)
    {
        packet = null;
        if (data.Length < 12 || data[0] != 0xA5 || data[1] != 0x5A) return false;
        var payloadLength = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(6, 2));
        var totalLength = 10 + payloadLength + 2;
        if (data.Length < totalLength) return false;

        var expected = Crc16.Compute(data.Slice(0, totalLength - 2));
        var actual = (ushort)((data[totalLength - 2] << 8) | data[totalLength - 1]);
        packet = new MessageBusPacket(
            data[2], data[3], data[4], data[5],
            BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(8, 2)),
            data.Slice(10, payloadLength).ToArray(), expected == actual);
        return true;
    }
}
