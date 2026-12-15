using Xunit;
using System.Text;
using Pastel.Modules.Identity.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Tests;

public sealed class AuditCsvTests
{
    private static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes).TrimStart('﻿');

    [Theory]
    [InlineData("=SUM(A1:A9)", "'=SUM(A1:A9)")]
    [InlineData("+52 1 55", "'+52 1 55")]
    [InlineData("-1+1", "'-1+1")]
    [InlineData("@usuario", "'@usuario")]
    [InlineData("normal@pastel.local", "normal@pastel.local")]
    [InlineData("con,coma", "\"con,coma\"")]
    [InlineData("con \"comillas\"", "\"con \"\"comillas\"\"\"")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void CellsAreEscapedAgainstFormulaInjectionAndQuoted(string? value, string expected) =>
        Assert.Equal(expected, AuditCsv.Cell(value));

    [Fact]
    public void FormulaPrefixedCellWithACommaIsBothNeutralizedAndQuoted() =>
        Assert.Equal("\"'=A1,B1\"", AuditCsv.Cell("=A1,B1"));

    [Fact]
    public void FileStartsWithAByteOrderMarkAndTheHeaderAndUsesCrLf()
    {
        var bytes = AuditCsv.Write([new AuditCsvRow(new DateTimeOffset(2026, 12, 15, 18, 30, 5, TimeSpan.FromHours(-6)), "high", "admin.user.blocked", "identity", "a@b.c", "x@y.z", "trace-1")]);

        Assert.Equal([0xEF, 0xBB, 0xBF], bytes.Take(3).ToArray());
        var lines = Text(bytes).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("fecha_utc,gravedad,accion,modulo,actor,objetivo,traza", lines[0]);
        Assert.Equal("2026-12-16T00:30:05Z,high,admin.user.blocked,identity,a@b.c,x@y.z,trace-1", lines[1]);
    }

    [Fact]
    public void ColumnsNeverIncludeIpOrDetails()
    {
        Assert.DoesNotContain(AuditCsv.Header, h => h.Contains("ip", StringComparison.OrdinalIgnoreCase) || h.Contains("detalle", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ThrottleAllowsOneExportEveryFifteenSecondsPerPerson()
    {
        var clock = new MutableClock(new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero));
        var throttle = new AuditExportThrottle(clock);
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();

        Assert.Null(throttle.TryAcquire(a));
        Assert.Equal(15, throttle.TryAcquire(a));
        Assert.Null(throttle.TryAcquire(b));

        clock.Now = clock.Now.AddSeconds(10);
        Assert.Equal(5, throttle.TryAcquire(a));

        clock.Now = clock.Now.AddSeconds(5);
        Assert.Null(throttle.TryAcquire(a));
    }

    private sealed class MutableClock(DateTimeOffset start) : IClock
    {
        public DateTimeOffset Now { get; set; } = start;

        public DateTimeOffset UtcNow => Now;
    }
}
