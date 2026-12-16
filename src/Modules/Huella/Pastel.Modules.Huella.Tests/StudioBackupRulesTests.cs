using System.Text.Json;
using Pastel.Modules.Huella.Features.StudioBackup;
using Xunit;

namespace Pastel.Modules.Huella.Tests;

public sealed class StudioBackupRulesTests
{
    private static StudioBackupFile File(string? format = StudioBackupRules.FormatName, int? version = 1, bool withSection = true) =>
        new(format, version, null, withSection ? new List<BackupOffer>() : null, null, null, null, null);

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    // Integridad: solo se intenta importar un documento reconocible, de una versión que esta aplicación entiende y con algo que importar.
    [Fact]
    public void OnlyRecognizableBackupsOfAKnownVersionAreAccepted()
    {
        Assert.Null(StudioBackupRules.CheckEnvelope(File()));
        Assert.Equal("huella.studio.backup_not_recognized", StudioBackupRules.CheckEnvelope(null)!.Code);
        Assert.Equal("huella.studio.backup_not_recognized", StudioBackupRules.CheckEnvelope(File(format: "pastel-huella-bank"))!.Code);
        Assert.Equal("huella.studio.backup_not_recognized", StudioBackupRules.CheckEnvelope(File(version: null))!.Code);
        Assert.Equal("huella.studio.backup_not_recognized", StudioBackupRules.CheckEnvelope(File(withSection: false))!.Code);
        Assert.Equal("huella.studio.backup_too_new", StudioBackupRules.CheckEnvelope(File(version: StudioBackupRules.CurrentVersion + 1))!.Code);
    }

    // Aislamiento: un id del archivo que pertenece a otro perfil nunca se conserva (no se pisa su fila); uno propio se actualiza;
    // uno libre se crea con el mismo id; uno repetido o ausente recibe un id nuevo.
    [Fact]
    public void OnlyMineOrFreeIdsAreKeptAndAnotherProfilesRowIsNeverTouched()
    {
        var me = Guid.NewGuid();
        var mine = Guid.NewGuid();
        var theirs = Guid.NewGuid();
        var free = Guid.NewGuid();
        var owners = new Dictionary<Guid, Guid> { [mine] = me, [theirs] = Guid.NewGuid() };
        var used = new HashSet<Guid>();

        Assert.Equal(mine, StudioBackupRules.ResolveId(mine, owners, me, used, out var mineExists));
        Assert.True(mineExists);
        Assert.Equal(free, StudioBackupRules.ResolveId(free, owners, me, used, out var freeExists));
        Assert.False(freeExists);

        var other = StudioBackupRules.ResolveId(theirs, owners, me, used, out var otherExists);
        Assert.NotEqual(theirs, other);
        Assert.False(otherExists);

        var repeated = StudioBackupRules.ResolveId(mine, owners, me, used, out var repeatedExists);
        Assert.NotEqual(mine, repeated);
        Assert.False(repeatedExists);

        Assert.NotEqual(Guid.Empty, StudioBackupRules.ResolveId(null, owners, me, used, out _));
    }

    // Integridad: un documento queda ligado a la oferta que quedó en el servidor, a una que ya existía aquí, o suelto; nunca a una oferta ajena o inventada.
    [Fact]
    public void DocumentsFollowTheirOfferOrEndUpUnlinked()
    {
        var inFile = Guid.NewGuid();
        var onServer = Guid.NewGuid();
        var mapped = Guid.NewGuid();
        var map = new Dictionary<Guid, Guid> { [inFile] = mapped };
        var mine = new HashSet<Guid> { onServer };

        Assert.Equal(mapped, StudioBackupRules.MapOfferId(inFile, map, mine));
        Assert.Equal(onServer, StudioBackupRules.MapOfferId(onServer, map, mine));
        Assert.Null(StudioBackupRules.MapOfferId(Guid.NewGuid(), map, mine));
        Assert.Null(StudioBackupRules.MapOfferId(null, map, mine));
        Assert.Null(StudioBackupRules.MapOfferId(Guid.Empty, map, mine));
    }

    [Fact]
    public void ImplausibleDatesBecomeNow()
    {
        var now = DateTimeOffset.Parse("2026-12-15T12:00:00Z");

        Assert.Equal(11, StudioBackupRules.Stamp(DateTimeOffset.Parse("2026-11-01T00:00:00Z"), now).Month);
        Assert.Equal(now, StudioBackupRules.Stamp(DateTimeOffset.Parse("2030-01-01T00:00:00Z"), now));
        Assert.Equal(now, StudioBackupRules.Stamp(DateTimeOffset.Parse("1990-01-01T00:00:00Z"), now));
        Assert.Equal(now, StudioBackupRules.Stamp(null, now));
    }

    // Seguridad: el JSON de un documento se guarda como texto plano (sin etiquetas con forma de HTML) y con topes técnicos.
    [Fact]
    public void DocumentJsonIsCleanedAndBounded()
    {
        Assert.True(StudioBackupRules.TryCleanJson(Json("""{"a":"<script>x</script>hola","n":3,"l":["<img onerror=1>b"]}"""), out var clean, out _));
        Assert.DoesNotContain('<', clean);
        Assert.Contains("hola", clean);
        Assert.Contains("\"n\":3", clean);

        Assert.False(StudioBackupRules.TryCleanJson(Json("\"texto\""), out _, out var notObject));
        Assert.NotNull(notObject);
        Assert.False(StudioBackupRules.TryCleanJson(null, out _, out _));
        Assert.False(StudioBackupRules.TryCleanJson(Json($$"""{"a":"{{new string('x', StudioBackupRules.MaxStringChars + 1)}}"}"""), out _, out _));
        Assert.False(StudioBackupRules.TryCleanJson(Json("{\"a\":[" + string.Join(',', Enumerable.Range(0, StudioBackupRules.MaxArrayItems + 1)) + "]}"), out _, out _));

        var deep = string.Concat(Enumerable.Repeat("{\"a\":", StudioBackupRules.MaxDepth + 3)) + "1" + new string('}', StudioBackupRules.MaxDepth + 3);
        Assert.False(StudioBackupRules.TryCleanJson(Json(deep), out _, out _));
    }

    // Una fila no se cuenta como «actualizada» solo porque PostgreSQL guardó el jsonb con otro orden de claves.
    [Fact]
    public void JsonIsComparedByValueNotByText()
    {
        Assert.True(StudioBackupRules.SameJson("""{"a":1,"b":[1,2]}""", """{ "b": [1,2], "a": 1 }"""));
        Assert.False(StudioBackupRules.SameJson("""{"a":1}""", """{"a":2}"""));
        Assert.True(StudioBackupRules.SameJson(null, " "));
        Assert.False(StudioBackupRules.SameJson("""{"a":1}""", null));
    }
}
