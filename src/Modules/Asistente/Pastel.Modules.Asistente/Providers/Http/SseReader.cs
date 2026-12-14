using System.Buffers;
using System.Text;

namespace Pastel.Modules.Asistente.Providers.Http;

/// <summary>Un evento de <c>text/event-stream</c>: nombre (<c>event:</c>) y datos (<c>data:</c>, varias líneas unidas con salto).</summary>
internal readonly record struct SseEvent(string? Name, string Data);

/// <summary>
/// Lector de <c>text/event-stream</c> con topes: bytes totales del flujo y bytes por línea. Pasarse de cualquiera corta la lectura con
/// <c>asistente.provider.bad_response</c> (un proveedor comprometido o defectuoso no puede agotar la memoria). Acepta <c>\n</c>, <c>\r\n</c>
/// y <c>\r</c>; ignora comentarios (<c>: ping</c>) y descarta un evento incompleto al cortarse el flujo.
/// </summary>
internal sealed class SseReader(Stream stream, int maxTotalBytes = SseReader.DefaultMaxTotalBytes, int maxLineBytes = SseReader.DefaultMaxLineBytes)
{
    public const int DefaultMaxTotalBytes = 8 * 1024 * 1024;
    public const int DefaultMaxLineBytes = 1024 * 1024;

    private readonly byte[] _buffer = new byte[16 * 1024];
    private readonly ArrayBufferWriter<byte> _line = new();
    private int _position;
    private int _length;
    private long _total;
    private bool _skipLineFeed;

    /// <summary>Siguiente evento con datos, o <see langword="null"/> si el flujo terminó.</summary>
    public async Task<SseEvent?> ReadEventAsync(CancellationToken cancellationToken)
    {
        string? name = null;
        StringBuilder? data = null;
        while (true)
        {
            var line = await ReadLineAsync(cancellationToken);
            if (line is null)
            {
                return null;
            }

            if (line.Length == 0)
            {
                if (data is not null)
                {
                    return new SseEvent(name, data.ToString());
                }

                name = null;
                continue;
            }

            if (line[0] == ':')
            {
                continue;
            }

            var colon = line.IndexOf(':', StringComparison.Ordinal);
            var field = colon < 0 ? line : line[..colon];
            var value = colon < 0 ? string.Empty : line[(colon + 1)..];
            if (value.StartsWith(' '))
            {
                value = value[1..];
            }

            if (field == "event")
            {
                name = value;
            }
            else if (field == "data")
            {
                data = (data is null ? new StringBuilder() : data.Append('\n')).Append(value);
            }
        }
    }

    private async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        _line.Clear();
        var pending = false;
        while (true)
        {
            if (_position == _length)
            {
                var read = await stream.ReadAsync(_buffer.AsMemory(), cancellationToken);
                if (read == 0)
                {
                    return pending ? Encoding.UTF8.GetString(_line.WrittenSpan) : null;
                }

                _total += read;
                if (_total > maxTotalBytes)
                {
                    throw ProviderErrors.Create(ProviderErrors.BadResponse);
                }

                _position = 0;
                _length = read;
            }

            if (_skipLineFeed)
            {
                _skipLineFeed = false;
                if (_buffer[_position] == (byte)'\n')
                {
                    _position++;
                    continue;
                }
            }

            var span = _buffer.AsSpan(_position, _length - _position);
            var end = span.IndexOfAny((byte)'\r', (byte)'\n');
            var chunk = end < 0 ? span : span[..end];
            if (_line.WrittenCount + chunk.Length > maxLineBytes)
            {
                throw ProviderErrors.Create(ProviderErrors.BadResponse);
            }

            _line.Write(chunk);
            if (end < 0)
            {
                _position = _length;
                pending = true;
                continue;
            }

            _skipLineFeed = span[end] == (byte)'\r';
            _position += end + 1;
            return Encoding.UTF8.GetString(_line.WrittenSpan);
        }
    }
}
