using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Yamb.Presentation.Wpf.Lan;

internal static class LanJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public static async Task WriteAsync<T>(NetworkStream stream, T value, CancellationToken ct)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(value, Options);
        byte[] length = BitConverter.GetBytes(payload.Length);
        await stream.WriteAsync(length, ct);
        await stream.WriteAsync(payload, ct);
        await stream.FlushAsync(ct);
    }

    public static async Task<T?> ReadAsync<T>(NetworkStream stream, CancellationToken ct)
    {
        byte[] lengthBuffer = await ReadExactAsync(stream, 4, ct);
        int length = BitConverter.ToInt32(lengthBuffer, 0);
        if (length <= 0 || length > 4 * 1024 * 1024)
            throw new InvalidOperationException("Invalid LAN message size.");

        byte[] payload = await ReadExactAsync(stream, length, ct);
        return JsonSerializer.Deserialize<T>(payload, Options);
    }

    private static async Task<byte[]> ReadExactAsync(NetworkStream stream, int count, CancellationToken ct)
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
