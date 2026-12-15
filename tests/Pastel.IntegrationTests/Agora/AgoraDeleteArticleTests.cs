using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pastel.IntegrationTests.QA;
using Pastel.Modules.Agora.Domain;
using Pastel.Modules.Agora.Persistence;
using Pastel.Modules.Identity.Persistence;
using Xunit;

namespace Pastel.IntegrationTests.Agora;

/// <summary>
/// Eliminar una pieza de Ágora para siempre (<c>DELETE /api/agora/editorial/articles/{id}</c>): permiso propio (<c>agora.content.delete</c>,
/// distinto de gestionar), solo piezas que no están publicadas, sin datos huérfanos dentro del esquema, sin tocar otras piezas ni los temas y
/// etiquetas, y con evento de auditoría. Necesitan la base aislada (ver <see cref="RequiresPostgresFactAttribute"/>).
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AgoraDeleteArticleTests : IClassFixture<IdentityApiFactory>
{
    private const string OwnerEmail = "test.owner@pastel.local";
    private const string OwnerPassword = "Local-Only-Test-Owner-2026!";
    private const string MemberEmail = "test.member@pastel.local";
    private const string MemberPassword = "Local-Only-Test-Member-2026!";

    private readonly IdentityApiFactory _factory;

    public AgoraDeleteArticleTests(IdentityApiFactory factory) => _factory = factory;

    /// <summary>Lo que cuelga de una pieza completa sembrada: 2 fuentes, dato clave, etiqueta y video, más verificación, guardado, lectura, reacción, aviso de error y corrección.</summary>
    private const int RelatedPerPiece = 11;

    private static string Route(Guid id) => $"/api/agora/editorial/articles/{id}";

    [RequiresPostgresFact]
    public async Task Deleting_a_piece_needs_a_session_and_the_delete_permission_which_managing_does_not_give()
    {
        var clients = await ClientsAsync();
        var id = (await CreatePieceAsync(clients.Owner, archive: true)).Id;

        using var anonymous = QaSupport.NewClient(_factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Delete, Route(id)));
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(clients.Member, HttpMethod.Delete, Route(id)));

        // Quien gestiona el contenido archiva, pero no elimina: ni una pieza que existe ni una que no (no se distingue).
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(clients.Manager, HttpMethod.Delete, Route(id)));
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(clients.Manager, HttpMethod.Delete, Route(Guid.NewGuid())));
        Assert.True(await ExistsAsync(id), "Una petición sin permiso no debe borrar nada.");

        // Quien sí lo tiene: una pieza que no existe es 404 y la existente se elimina.
        using var missing = await QaSupport.SendAsync(clients.Owner, HttpMethod.Delete, Route(Guid.NewGuid()));
        var problem = await QaSupport.AssertProblemAsync(missing, HttpStatusCode.NotFound);
        Assert.Equal("agora.article.not_found", problem.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NoContent, await QaSupport.StatusOfAsync(clients.Owner, HttpMethod.Delete, Route(id)));
        Assert.False(await ExistsAsync(id));
    }

    [RequiresPostgresFact]
    public async Task A_deleted_piece_takes_everything_that_hangs_from_it_and_nothing_else_and_is_audited()
    {
        var clients = await ClientsAsync();
        var piece = await CreatePieceAsync(clients.Owner, archive: true);
        var other = await CreatePieceAsync(clients.Owner, archive: false);
        await SeedRelatedAsync(piece.Id);
        await SeedRelatedAsync(other.Id);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgoraDbContext>();
            Assert.Equal(RelatedPerPiece, await RelatedRowsAsync(db, piece.Id));
        }

        Assert.Equal(HttpStatusCode.NoContent, await QaSupport.StatusOfAsync(clients.Owner, HttpMethod.Delete, Route(piece.Id)));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgoraDbContext>();

            // La pieza y todo lo que colgaba de ella desaparecieron, sin huérfanos.
            Assert.False(await db.Articles.AnyAsync(a => a.Id == piece.Id));
            Assert.Equal(0, await RelatedRowsAsync(db, piece.Id));
            Assert.False(await db.ArticleContributors.AnyAsync(x => x.ArticleId == piece.Id));

            // La otra pieza conserva todo lo suyo, y el tema y la etiqueta de la eliminada siguen: se eliminó una pieza, no su entorno.
            Assert.True(await db.Articles.AnyAsync(a => a.Id == other.Id));
            Assert.Equal(RelatedPerPiece, await RelatedRowsAsync(db, other.Id));
            Assert.True(await db.Categories.AnyAsync(c => c.Id == piece.CategoryId));
            Assert.True(await db.Tags.AnyAsync(t => t.Slug == $"etiqueta-{piece.Suffix}"));
        }

        // Ya no se encuentra por ninguna vía, y repetir la petición responde 404 (idempotente).
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(clients.Owner, HttpMethod.Get, Route(piece.Id)));
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(clients.Owner, HttpMethod.Delete, Route(piece.Id)));
        using var anonymous = QaSupport.NewClient(_factory);
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Get, $"/api/agora/articles/{piece.Slug}"));

        // Auditoría: quién, qué pieza y qué se perdió; nunca el cuerpo.
        using var identityScope = _factory.Services.CreateScope();
        var entries = await identityScope.ServiceProvider.GetRequiredService<IdentityDbContext>().AuditLogs.AsNoTracking()
            .Where(a => a.Action == "agora.article.deleted" && a.Target == piece.Slug).ToListAsync();
        var entry = Assert.Single(entries);
        Assert.Equal("agora", entry.Module);
        Assert.NotNull(entry.ActorUserId);
        using var details = JsonDocument.Parse(entry.DetailsJson!);
        var before = details.RootElement.GetProperty("before");
        Assert.Equal(piece.Title, before.GetProperty("title").GetString());
        Assert.Equal("archived", before.GetProperty("status").GetString());
        var related = before.GetProperty("related");
        Assert.Equal(2, related.GetProperty("sources").GetInt32());
        Assert.Equal(1, related.GetProperty("verifications").GetInt32());
        Assert.Equal(1, related.GetProperty("savedBy").GetInt32());
        Assert.Equal(1, related.GetProperty("errorReports").GetInt32());
        Assert.DoesNotContain("Cuerpo de la pieza", entry.DetailsJson!, StringComparison.Ordinal);
    }

    [RequiresPostgresFact]
    public async Task A_published_piece_cannot_be_deleted_until_it_is_unpublished_and_a_draft_can()
    {
        var clients = await ClientsAsync();
        var piece = await CreatePieceAsync(clients.Owner, archive: false);
        var (id, slug) = (piece.Id, piece.Slug);
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(clients.Owner, HttpMethod.Post, $"{Route(id)}/publish"));
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(clients.Owner, HttpMethod.Put, "/api/agora/editorial/daily-picks", new { articleIds = new[] { id } }));

        // Publicada: 409 con un código propio y sigue visible para cualquiera.
        using var refused = await QaSupport.SendAsync(clients.Owner, HttpMethod.Delete, Route(id));
        var problem = await QaSupport.AssertProblemAsync(refused, HttpStatusCode.Conflict);
        Assert.Equal("agora.article.delete_published", problem.GetProperty("code").GetString());
        Assert.True(await ExistsAsync(id));
        using var anonymous = QaSupport.NewClient(_factory);
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Get, $"/api/agora/articles/{slug}"));

        // Despublicada vuelve a borrador (y sale de «Hoy en 5 minutos»): ahora sí se elimina.
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(clients.Owner, HttpMethod.Post, $"{Route(id)}/unpublish"));
        Assert.Equal(HttpStatusCode.NoContent, await QaSupport.StatusOfAsync(clients.Owner, HttpMethod.Delete, Route(id)));
        Assert.False(await ExistsAsync(id));
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Get, $"/api/agora/articles/{slug}"));

        // Un borrador también se elimina directamente.
        var draftId = (await CreatePieceAsync(clients.Owner, archive: false)).Id;
        Assert.Equal(HttpStatusCode.NoContent, await QaSupport.StatusOfAsync(clients.Owner, HttpMethod.Delete, Route(draftId)));
        Assert.False(await ExistsAsync(draftId));
    }

    // ───────────── Ayudas ─────────────

    private sealed record Clients(HttpClient Owner, HttpClient Manager, HttpClient Member);

    private sealed record Piece(Guid Id, string Slug, string Title, Guid CategoryId, string Suffix);

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static Clients? _clients;

    /// <summary>
    /// Tres sesiones para toda la clase (el limitador admite 12 inicios por minuto por IP): quien tiene todo, quien solo gestiona
    /// contenido (sin eliminar) y una cuenta común sin permisos de Ágora más allá de lo personal.
    /// </summary>
    private async Task<Clients> ClientsAsync()
    {
        await Gate.WaitAsync();
        try
        {
            if (_clients is null)
            {
                _ = _factory.Server; // Arranca el host: aplica las migraciones y sincroniza el catálogo de permisos.
                var owner = QaSupport.NewClient(_factory);
                await QaSupport.LoginAsync(owner, OwnerEmail, OwnerPassword);
                var manager = await CosechaQa.CreateAccountAsync(_factory.Services, ["agora.access", "agora.content.manage"]);
                var managerClient = QaSupport.NewClient(_factory);
                await QaSupport.LoginAsync(managerClient, manager.Email, manager.Password);
                var member = QaSupport.NewClient(_factory);
                await QaSupport.LoginAsync(member, MemberEmail, MemberPassword);
                _clients = new Clients(owner, managerClient, member);
            }

            return _clients;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Crea por la API un tema y una pieza completa (2 fuentes, dato clave, etiqueta y video); la deja en borrador o archivada.</summary>
    private async Task<Piece> CreatePieceAsync(HttpClient owner, bool archive)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        using var category = await QaSupport.SendAsync(owner, HttpMethod.Post, "/api/agora/editorial/categories", new { name = $"Eliminar {suffix}" });
        Assert.Equal(HttpStatusCode.Created, category.StatusCode);
        var categoryId = (await ReadAsync(category)).GetProperty("id").GetGuid();

        using var created = await QaSupport.SendAsync(
            owner,
            HttpMethod.Post,
            "/api/agora/editorial/articles",
            new
            {
                title = $"Pieza por eliminar {suffix}",
                summary = "Un resumen breve de la pieza.",
                contentType = "analysis",
                body = "Cuerpo de la pieza.",
                categoryId,
                tags = new[] { $"etiqueta-{suffix}" },
                facts = new[] { new { label = "Dato", text = "Un dato clave." } },
                video = new { url = "https://www.youtube.com/watch?v=dQw4w9WgXcQ", title = "Un video", note = (string?)null },
                sources = new object[]
                {
                    new { title = "Fuente uno", url = "https://example.org/uno" },
                    new { title = "Fuente dos", url = "https://example.org/dos" },
                },
            });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var card = (await ReadAsync(created)).GetProperty("detail").GetProperty("card");
        var id = card.GetProperty("id").GetGuid();

        if (archive)
        {
            Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(owner, HttpMethod.Post, $"{Route(id)}/archive"));
        }

        return new Piece(id, card.GetProperty("slug").GetString()!, card.GetProperty("title").GetString()!, categoryId, suffix);
    }

    /// <summary>Lo que dejan las demás personas sobre una pieza: verificación, guardado, lectura, reacción, aviso de error y corrección.</summary>
    private async Task SeedRelatedAsync(Guid articleId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AgoraDbContext>();
        var now = DateTimeOffset.UtcNow;
        var person = Guid.NewGuid();
        db.Verifications.Add(new Verification { ArticleId = articleId, ReviewerUserId = person, ReviewerName = "Revisión de prueba", VerifiedAt = now, Scope = "Se revisaron las fuentes." });
        db.SavedArticles.Add(new SavedArticle { ArticleId = articleId, UserId = person, SavedAt = now });
        db.ArticleViews.Add(new ArticleView { ArticleId = articleId, UserId = person, SeenAt = now });
        db.Reactions.Add(new Reaction { ArticleId = articleId, UserId = person, Kind = ReactionKind.Helped, CreatedAt = now });
        db.ErrorReports.Add(new ErrorReport { ArticleId = articleId, ReporterUserId = person, Text = "Hay una cifra que no coincide.", CreatedAt = now });
        db.Corrections.Add(new Correction { ArticleId = articleId, CorrectedAt = now, Text = "Se corrigió una fecha.", CreatedByUserId = person });
        await db.SaveChangesAsync();
    }

    /// <summary>Filas que cuelgan de la pieza en cada tabla relacionada (fuentes, datos clave, etiquetas, video y lo que dejan las personas).</summary>
    private static async Task<int> RelatedRowsAsync(AgoraDbContext db, Guid id) =>
        await db.Sources.CountAsync(x => x.ArticleId == id)
        + await db.ArticleFacts.CountAsync(x => x.ArticleId == id)
        + await db.ArticleTags.CountAsync(x => x.ArticleId == id)
        + await db.VideoEmbeds.CountAsync(x => x.ArticleId == id)
        + await db.Verifications.CountAsync(x => x.ArticleId == id)
        + await db.SavedArticles.CountAsync(x => x.ArticleId == id)
        + await db.ArticleViews.CountAsync(x => x.ArticleId == id)
        + await db.Reactions.CountAsync(x => x.ArticleId == id)
        + await db.ErrorReports.CountAsync(x => x.ArticleId == id)
        + await db.Corrections.CountAsync(x => x.ArticleId == id);

    private async Task<bool> ExistsAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AgoraDbContext>().Articles.AnyAsync(a => a.Id == id);
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }
}
