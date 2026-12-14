using System.Buffers.Binary;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Yamb.Presentation.Wpf.Lan;

internal static class LanJson
{
    public const int MaxMessageBytes = LanProtocol.MaxMessageBytes;

    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
        MaxDepth = 32
    };

    public static async Task WriteAsync<T>(Stream stream, T value, CancellationToken ct)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(value, Options);
        if (payload.Length == 0 || payload.Length > MaxMessageBytes)
            throw new IOException("LAN message is too large.");

        byte[] frame = new byte[4 + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        payload.CopyTo(frame, 4);
        await stream.WriteAsync(frame.AsMemory(), ct);
        await stream.FlushAsync(ct);
    }

    public static async Task<T?> ReadAsync<T>(Stream stream, CancellationToken ct)
    {
        byte[] lengthBuffer = await ReadExactAsync(stream, 4, ct);
        int length = BinaryPrimitives.ReadInt32LittleEndian(lengthBuffer);
        if (length <= 0 || length > MaxMessageBytes)
            throw new IOException("Invalid LAN message size.");

        byte[] payload = await ReadExactAsync(stream, length, ct);
        return JsonSerializer.Deserialize<T>(payload, Options);
    }

    private static async Task<byte[]> ReadExactAsync(Stream stream, int count, CancellationToken ct)
    {
        byte[] buffer = new byte[count];
        int offset = 0;
        while (offset < count)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset, count - offset), ct);
            if (read == 0)
                throw new IOException("LAN connection closed.");
            offset += read;
        }

        return buffer;
    }
}
