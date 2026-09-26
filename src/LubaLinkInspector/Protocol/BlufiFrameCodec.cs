using System.Buffers.Binary;

namespace LubaLinkInspector.Protocol;

public sealed class BlufiFrameAssembler
{
    private MemoryStream? _fragments;
    private int _expectedLength;

    public byte[] CreateSimpleFrame(ReadOnlySpan<byte> payload, ref byte sequence)
    {
        if (payload.Length > byte.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(payload), "Простой BLE-кадр не может быть больше 255 байт.");

        var result = new byte[payload.Length + 4];
        result[0] = 0x4D;
        result[1] = 0x00;
        result[2] = sequence++;
        result[3] = (byte)payload.Length;
        payload.CopyTo(result.AsSpan(4));
        return result;
    }

    public bool TryAccept(ReadOnlySpan<byte> frame, out byte[]? payload)
    {
        payload = null;
        if (frame.Length < 4) return false;

        var frameControl = frame[1];
        var declaredLength = frame[3];
        var availableLength = Math.Min(declaredLength, frame.Length - 4);
        var body = frame.Slice(4, availableLength);
        var fragmented = (frameControl & 0x10) != 0;

        if (fragmented)
        {
            if (body.Length < 2) return false;
            var remainingBeforeFrame = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(0, 2));
            body = body.Slice(2);

            if (_fragments is null)
            {
                _expectedLength = remainingBeforeFrame;
                _fragments = new MemoryStream(_expectedLength);
            }
            else if (remainingBeforeFrame != _expectedLength - _fragments.Length)
            {
                ResetFragments();
                return false;
            }

            _fragments.Write(body);
            return TryComplete(out payload);
        }

        if (_fragments is not null)
        {
            _fragments.Write(body);
            return TryComplete(out payload);
        }

        payload = body.ToArray();
        return true;
    }

    private bool TryComplete(out byte[]? payload)
    {
        payload = null;
        if (_fragments is null || _fragments.Length < _expectedLength) return false;
        payload = _fragments.ToArray().Take(_expectedLength).ToArray();
        _fragments.Dispose();
        _fragments = null;
        _expectedLength = 0;
        return true;
    }

    private void ResetFragments()
    {
        _fragments?.Dispose();
        _fragments = null;
        _expectedLength = 0;
    }
}
