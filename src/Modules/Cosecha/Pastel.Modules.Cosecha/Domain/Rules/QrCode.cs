using System.Globalization;
using System.Text;

namespace Pastel.Modules.Cosecha.Domain.Rules;

/// <summary>
/// Código QR (ISO/IEC 18004) en modo byte, corrección de errores nivel M, versiones 1 a 10 (hasta 213 bytes: sobra para un
/// enlace). Sin dependencias: se usa en el kit comercial para imprimir en ferias. Algoritmo según el estándar.
/// </summary>
internal sealed class QrCode
{
    // Nivel M por versión (índice = versión): codewords de corrección por bloque y bloques de cada grupo con sus datos.
    private static readonly int[] EccPerBlock = [0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26];
    private static readonly (int Blocks, int Data)[] Group1 = [(0, 0), (1, 16), (1, 28), (1, 44), (2, 32), (2, 43), (4, 27), (4, 31), (2, 38), (3, 36), (4, 43)];
    private static readonly (int Blocks, int Data)[] Group2 = [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (2, 39), (2, 37), (1, 44)];

    private readonly bool[,] _dark;
    private readonly bool[,] _function;

    public int Size { get; }

    private QrCode(int version)
    {
        Version = version;
        Size = (version * 4) + 17;
        _dark = new bool[Size, Size];
        _function = new bool[Size, Size];
    }

    public int Version { get; }

    public bool IsDark(int x, int y) => _dark[y, x];

    public static QrCode Encode(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var version = 1;
        while (version <= 10 && DataCapacity(version) < BitsNeeded(bytes.Length, version))
        {
            version++;
        }

        if (version > 10)
        {
            throw new ArgumentException("El texto es demasiado largo para el código QR.", nameof(text));
        }

        var qr = new QrCode(version);
        qr.DrawFunctionPatterns();
        qr.DrawCodewords(AddEcc(DataCodewords(bytes, version), version));
        var best = 0;
        var bestPenalty = int.MaxValue;
        for (var mask = 0; mask < 8; mask++)
        {
            qr.ApplyMask(mask);
            qr.DrawFormatBits(mask);
            var penalty = qr.Penalty();
            if (penalty < bestPenalty)
            {
                best = mask;
                bestPenalty = penalty;
            }

            qr.ApplyMask(mask);
        }

        qr.ApplyMask(best);
        qr.DrawFormatBits(best);
        return qr;
    }

    /// <summary>SVG con margen de 4 módulos. Se puede incrustar en la página o en un PDF.</summary>
    public string ToSvg(string dark = "#000000", string light = "#ffffff")
    {
        var total = Size + 8;
        var path = new StringBuilder();
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                if (_dark[y, x])
                {
                    path.Append(CultureInfo.InvariantCulture, $"M{x + 4},{y + 4}h1v1h-1z");
                }
            }
        }

        return $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {total} {total}\" shape-rendering=\"crispEdges\">" +
            $"<rect width=\"{total}\" height=\"{total}\" fill=\"{light}\"/><path d=\"{path}\" fill=\"{dark}\"/></svg>";
    }

    private static int BitsNeeded(int length, int version) => 4 + (version < 10 ? 8 : 16) + (length * 8);

    private static int DataCapacity(int version) =>
        ((Group1[version].Blocks * Group1[version].Data) + (Group2[version].Blocks * Group2[version].Data)) * 8;

    private static byte[] DataCodewords(byte[] bytes, int version)
    {
        var bits = new List<bool>();
        void Append(int value, int count)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                bits.Add(((value >> i) & 1) == 1);
            }
        }

        Append(0b0100, 4);
        Append(bytes.Length, version < 10 ? 8 : 16);
        foreach (var b in bytes)
        {
            Append(b, 8);
        }

        var capacity = DataCapacity(version);
        Append(0, Math.Min(4, capacity - bits.Count));
        Append(0, (8 - (bits.Count % 8)) % 8);
        for (var pad = 0xEC; bits.Count < capacity; pad ^= 0xEC ^ 0x11)
        {
            Append(pad, 8);
        }

        var result = new byte[bits.Count / 8];
        for (var i = 0; i < bits.Count; i++)
        {
            if (bits[i])
            {
                result[i >> 3] |= (byte)(1 << (7 - (i & 7)));
            }
        }

        return result;
    }

    private static byte[] AddEcc(byte[] data, int version)
    {
        var ecLength = EccPerBlock[version];
        var generator = ReedSolomonGenerator(ecLength);
        var blocks = new List<byte[]>();
        var offset = 0;
        foreach (var (count, size) in new[] { Group1[version], Group2[version] })
        {
            for (var i = 0; i < count; i++)
            {
                blocks.Add(data[offset..(offset + size)]);
                offset += size;
            }
        }

        var ecc = blocks.Select(block => ReedSolomonRemainder(block, generator)).ToList();
        var result = new List<byte>();
        for (var i = 0; i < blocks.Max(b => b.Length); i++)
        {
            result.AddRange(blocks.Where(b => i < b.Length).Select(b => b[i]));
        }

        for (var i = 0; i < ecLength; i++)
        {
            result.AddRange(ecc.Select(e => e[i]));
        }

        return [.. result];
    }

    private static byte Multiply(int x, int y)
    {
        var z = 0;
        for (var i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }

        return (byte)z;
    }

    private static byte[] ReedSolomonGenerator(int degree)
    {
        var result = new byte[degree];
        result[degree - 1] = 1;
        var root = 1;
        for (var i = 0; i < degree; i++)
        {
            for (var j = 0; j < result.Length; j++)
            {
                result[j] = Multiply(result[j], root);
                if (j + 1 < result.Length)
                {
                    result[j] ^= result[j + 1];
                }
            }

            root = Multiply(root, 0x02);
        }

        return result;
    }

    private static byte[] ReedSolomonRemainder(byte[] data, byte[] generator)
    {
        var result = new byte[generator.Length];
        foreach (var b in data)
        {
            var factor = b ^ result[0];
            Array.Copy(result, 1, result, 0, result.Length - 1);
            result[^1] = 0;
            for (var i = 0; i < result.Length; i++)
            {
                result[i] ^= Multiply(generator[i], factor);
            }
        }

        return result;
    }

    private void Set(int x, int y, bool dark)
    {
        _dark[y, x] = dark;
        _function[y, x] = true;
    }

    private void DrawFunctionPatterns()
    {
        for (var i = 0; i < Size; i++)
        {
            Set(6, i, i % 2 == 0);
            Set(i, 6, i % 2 == 0);
        }

        DrawFinder(3, 3);
        DrawFinder(Size - 4, 3);
        DrawFinder(3, Size - 4);

        var positions = AlignmentPositions();
        for (var i = 0; i < positions.Length; i++)
        {
            for (var j = 0; j < positions.Length; j++)
            {
                var corner = (i == 0 && j == 0) || (i == 0 && j == positions.Length - 1) || (i == positions.Length - 1 && j == 0);
                if (!corner)
                {
                    for (var dy = -2; dy <= 2; dy++)
                    {
                        for (var dx = -2; dx <= 2; dx++)
                        {
                            Set(positions[i] + dx, positions[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                        }
                    }
                }
            }
        }

        DrawFormatBits(0);
        if (Version >= 7)
        {
            var rem = Version;
            for (var i = 0; i < 12; i++)
            {
                rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            }

            var bits = (Version << 12) | rem;
            for (var i = 0; i < 18; i++)
            {
                var dark = ((bits >> i) & 1) == 1;
                var a = Size - 11 + (i % 3);
                var b = i / 3;
                Set(a, b, dark);
                Set(b, a, dark);
            }
        }
    }

    private void DrawFinder(int cx, int cy)
    {
        for (var dy = -4; dy <= 4; dy++)
        {
            for (var dx = -4; dx <= 4; dx++)
            {
                var x = cx + dx;
                var y = cy + dy;
                if (x >= 0 && x < Size && y >= 0 && y < Size)
                {
                    var distance = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    Set(x, y, distance != 2 && distance != 4);
                }
            }
        }
    }

    private int[] AlignmentPositions()
    {
        if (Version == 1)
        {
            return [];
        }

        var count = (Version / 7) + 2;
        var step = Version == 32 ? 26 : (((Version * 4) + (count * 2) + 1) / ((count * 2) - 2)) * 2;
        var result = new int[count];
        result[0] = 6;
        for (int i = count - 1, position = Size - 7; i >= 1; i--, position -= step)
        {
            result[i] = position;
        }

        return result;
    }

    private void DrawFormatBits(int mask)
    {
        var data = (0 << 3) | mask; // Nivel M = 00.
        var rem = data;
        for (var i = 0; i < 10; i++)
        {
            rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        }

        var bits = ((data << 10) | rem) ^ 0x5412;
        bool Bit(int i) => ((bits >> i) & 1) == 1;
        for (var i = 0; i <= 5; i++)
        {
            Set(8, i, Bit(i));
        }

        Set(8, 7, Bit(6));
        Set(8, 8, Bit(7));
        Set(7, 8, Bit(8));
        for (var i = 9; i < 15; i++)
        {
            Set(14 - i, 8, Bit(i));
        }

        for (var i = 0; i < 8; i++)
        {
            Set(Size - 1 - i, 8, Bit(i));
        }

        for (var i = 8; i < 15; i++)
        {
            Set(8, Size - 15 + i, Bit(i));
        }

        Set(8, Size - 8, true);
    }

    private void DrawCodewords(byte[] data)
    {
        var i = 0;
        for (var right = Size - 1; right >= 1; right -= 2)
        {
            if (right == 6)
            {
                right = 5;
            }

            for (var vertical = 0; vertical < Size; vertical++)
            {
                for (var j = 0; j < 2; j++)
                {
                    var x = right - j;
                    var upward = ((right + 1) & 2) == 0;
                    var y = upward ? Size - 1 - vertical : vertical;
                    if (!_function[y, x] && i < data.Length * 8)
                    {
                        _dark[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) == 1;
                        i++;
                    }
                }
            }
        }
    }

    private void ApplyMask(int mask)
    {
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var invert = mask switch
                {
                    0 => (x + y) % 2 == 0,
                    1 => y % 2 == 0,
                    2 => x % 3 == 0,
                    3 => (x + y) % 3 == 0,
                    4 => ((x / 3) + (y / 2)) % 2 == 0,
                    5 => ((x * y) % 2) + ((x * y) % 3) == 0,
                    6 => (((x * y) % 2) + ((x * y) % 3)) % 2 == 0,
                    _ => (((x + y) % 2) + ((x * y) % 3)) % 2 == 0,
                };
                if (invert && !_function[y, x])
                {
                    _dark[y, x] = !_dark[y, x];
                }
            }
        }
    }

    /// <summary>Penalización del estándar (rachas, bloques 2×2, patrones parecidos al buscador y equilibrio de oscuros).</summary>
    private int Penalty()
    {
        var penalty = 0;
        for (var pass = 0; pass < 2; pass++)
        {
            for (var a = 0; a < Size; a++)
            {
                var run = 1;
                for (var b = 1; b < Size; b++)
                {
                    var current = pass == 0 ? _dark[a, b] : _dark[b, a];
                    var previous = pass == 0 ? _dark[a, b - 1] : _dark[b - 1, a];
                    if (current == previous)
                    {
                        run++;
                        if (run == 5)
                        {
                            penalty += 3;
                        }
                        else if (run > 5)
                        {
                            penalty++;
                        }
                    }
                    else
                    {
                        run = 1;
                    }
                }

                for (var b = 0; b + 11 <= Size; b++)
                {
                    bool At(int k) => pass == 0 ? _dark[a, b + k] : _dark[b + k, a];
                    bool[] pattern = [true, false, true, true, true, false, true, false, false, false, false];
                    var forward = true;
                    var backward = true;
                    for (var k = 0; k < 11; k++)
                    {
                        forward &= At(k) == pattern[k];
                        backward &= At(k) == pattern[10 - k];
                    }

                    if (forward || backward)
                    {
                        penalty += 40;
                    }
                }
            }
        }

        var darkCount = 0;
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                if (_dark[y, x])
                {
                    darkCount++;
                }

                if (x < Size - 1 && y < Size - 1 && _dark[y, x] == _dark[y, x + 1] && _dark[y, x] == _dark[y + 1, x] && _dark[y, x] == _dark[y + 1, x + 1])
                {
                    penalty += 3;
                }
            }
        }

        var total = Size * Size;
        var k2 = (int)Math.Ceiling(Math.Abs((darkCount * 20.0) - (total * 10.0)) / total) - 1;
        return penalty + (Math.Max(0, k2) * 10);
    }
}
