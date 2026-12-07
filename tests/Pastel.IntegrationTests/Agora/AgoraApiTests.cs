using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pastel.IntegrationTests.QA;
using Pastel.Modules.Agora.Domain;
using Pastel.Modules.Agora.Persistence;
using Xunit;

namespace Pastel.IntegrationTests.Agora;

/// <summary>
/// Pruebas HTTP esenciales de Ágora (docs/modules/AGORA.md §7, Etapa 1): lo público solo muestra piezas publicadas y las
/// escrituras de personas registradas exigen sesión (toda cuenta tiene el permiso). Necesitan la base aislada (ver <see cref="RequiresPostgresFactAttribute"/>).
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AgoraApiTests : IClassFixture<IdentityApiFactory>
{
    private const string MemberEmail = "test.member@pastel.local";
    private const string MemberPassword = "Local-Only-Test-Member-2026!";
    private const string OwnerEmail = "test.owner@pastel.local";
    private const string OwnerPassword = "Local-Only-Test-Owner-2026!";

    private readonly IdentityApiFactory _factory;

    public AgoraApiTests(IdentityApiFactory factory) => _factory = factory;

    [RequiresPostgresFact]
    public async Task An_anonymous_person_cannot_save_a_piece()
    {
        using var client = QaSupport.NewClient(_factory);

        var status = await QaSupport.StatusOfAsync(client, HttpMethod.Put, "/api/agora/articles/cualquier-pieza/saved");

        Assert.Equal(HttpStatusCode.Unauthorized, status);
    }

    [RequiresPostgresFact]
    public async Task Any_account_may_interact_but_a_piece_that_does_not_exist_answers_404()
    {
        using var client = QaSupport.NewClient(_factory);
        await QaSupport.LoginAsync(client, MemberEmail, MemberPassword);

        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(client, HttpMethod.Put, "/api/agora/articles/cualquier-pieza/saved"));
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(client, HttpMethod.Put, "/api/agora/articles/cualquier-pieza/reactions/helped"));
    }

    [RequiresPostgresFact]
    public async Task Public_reads_show_published_pieces_only_and_a_draft_answers_404()
    {
        var (draftSlug, publishedSlug) = await SeedDraftAndPublishedAsync();
        using var client = QaSupport.NewClient(_factory);

        using var draft = await client.GetAsync($"/api/agora/articles/{draftSlug}");
        using var published = await client.GetAsync($"/api/agora/articles/{publishedSlug}");
        using var draftShare = await client.GetAsync($"/api/agora/share/{draftSlug}");
        using var publishedShare = await client.GetAsync($"/api/agora/share/{publishedSlug}");
        using var list = await client.GetAsync("/api/agora/articles?pageSize=100");

        Assert.Equal(HttpStatusCode.NotFound, draft.StatusCode);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, draftShare.StatusCode);
        Assert.Equal(HttpStatusCode.OK, publishedShare.StatusCode);
        Assert.Contains("og:title", await publishedShare.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        using var document = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        var slugs = document.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("slug").GetString()).ToList();
        Assert.Contains(publishedSlug, slugs);
        Assert.DoesNotContain(draftSlug, slugs);
    }

    [RequiresPostgresFact]
    public async Task The_share_card_is_unavailable_until_the_renderer_exists()
    {
        var (_, publishedSlug) = await SeedDraftAndPublishedAsync();
        using var client = QaSupport.NewClient(_factory);

        using var response = await client.GetAsync($"/api/agora/share/{publishedSlug}/card.png");

        await QaSupport.AssertProblemAsync(response, HttpStatusCode.NotFound);
    }

    [RequiresPostgresFact]
    public async Task Editorial_routes_require_a_session_and_the_manage_permission()
    {
        using var anonymous = QaSupport.NewClient(_factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Get, "/api/agora/editorial/articles"));

        using var member = QaSupport.NewClient(_factory);
        await QaSupport.LoginAsync(member, MemberEmail, MemberPassword);
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Get, "/api/agora/editorial/articles"));
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Post, "/api/agora/editorial/articles", new { title = "Intento sin permiso" }));

        // Cambiar el tema y la serie de una archivada exige lo mismo.
        var placement = $"/api/agora/editorial/articles/{Guid.NewGuid()}/placement";
        var body = new { categoryId = Guid.NewGuid(), version = 1 };
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Put, placement, body));
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Put, placement, body));
    }

    [RequiresPostgresFact]
    public async Task A_piece_needs_two_sources_to_be_published_and_then_it_is_public_and_pending_verification()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var author = await SharedOwnerAsync();

        using var categoryResponse = await QaSupport.SendAsync(author, HttpMethod.Post, "/api/agora/editorial/categories", new { name = $"Historia {suffix}" });
        Assert.Equal(HttpStatusCode.Created, categoryResponse.StatusCode);
        var categoryId = (await ReadAsync(categoryResponse)).GetProperty("id").GetGuid();

        object Article(object[] sources, long? version = null) => new
        {
            title = $"La abolición del ejército {suffix}",
            summary = "En 1948 Costa Rica decidió disolver su ejército.",
            contentType = "facts",
            body = "Un texto con **negrita** y <script>alert(1)</script>.",
            categoryId,
            tags = new[] { "historia", "1948" },
            sources,
            version,
        };

        var oneSource = new object[] { new { title = "Constitución Política", url = "https://example.org/constitucion", kind = "official" } };
        var twoSources = new object[]
        {
            new { title = "Constitución Política", url = "https://example.org/constitucion", kind = "official" },
            new { title = "Archivo Nacional", url = "https://example.org/archivo", kind = "document" },
        };

        using var created = await QaSupport.SendAsync(author, HttpMethod.Post, "/api/agora/editorial/articles", Article(oneSource));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var createdJson = await ReadAsync(created);
        var id = createdJson.GetProperty("detail").GetProperty("card").GetProperty("id").GetGuid();
        var slug = createdJson.GetProperty("detail").GetProperty("card").GetProperty("slug").GetString()!;
        var version = createdJson.GetProperty("version").GetInt64();
        Assert.DoesNotContain("<script", createdJson.GetProperty("detail").GetProperty("body").GetString(), StringComparison.OrdinalIgnoreCase);

        using var notReady = await QaSupport.SendAsync(author, HttpMethod.Post, $"/api/agora/editorial/articles/{id}/publish");
        var problem = await QaSupport.AssertProblemAsync(notReady, HttpStatusCode.BadRequest);
        Assert.Equal("agora.article.not_ready", problem.GetProperty("code").GetString());

        using var updated = await QaSupport.SendAsync(author, HttpMethod.Put, $"/api/agora/editorial/articles/{id}", Article(twoSources, version));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        using var published = await QaSupport.SendAsync(author, HttpMethod.Post, $"/api/agora/editorial/articles/{id}/publish");
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        using var anonymous = QaSupport.NewClient(_factory);
        using var publicPiece = await anonymous.GetAsync($"/api/agora/articles/{slug}");
        Assert.Equal(HttpStatusCode.OK, publicPiece.StatusCode);
        var seal = (await ReadAsync(publicPiece)).GetProperty("card").GetProperty("seal");
        Assert.Equal("pending", seal.GetProperty("state").GetString());
    }

    [RequiresPostgresFact]
    public async Task Key_facts_are_trimmed_limited_to_four_and_shown_on_the_public_card()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        using var author = QaSupport.NewClient(_factory);
        await QaSupport.LoginAsync(author, OwnerEmail, OwnerPassword);

        using var categoryResponse = await QaSupport.SendAsync(author, HttpMethod.Post, "/api/agora/editorial/categories", new { name = $"Datos {suffix}" });
        var categoryId = (await ReadAsync(categoryResponse)).GetProperty("id").GetGuid();

        object Article(object[] facts) => new
        {
            title = $"Datos clave de la pieza {suffix}",
            summary = "Un resumen breve de la pieza.",
            contentType = "facts",
            body = "Cuerpo de la pieza.",
            categoryId,
            facts,
            sources = new object[]
            {
                new { title = "Fuente uno", url = "https://example.org/uno" },
                new { title = "Fuente dos", url = "https://example.org/dos" },
            },
        };

        // Más de cuatro, o un rótulo demasiado largo, se rechazan con el error en su campo.
        var five = Enumerable.Range(1, 5).Select(n => (object)new { label = $"Dato {n}", text = $"Valor {n}" }).ToArray();
        using var tooMany = await QaSupport.SendAsync(author, HttpMethod.Post, "/api/agora/editorial/articles", Article(five));
        var tooManyProblem = await QaSupport.AssertProblemAsync(tooMany, HttpStatusCode.BadRequest);
        Assert.True(tooManyProblem.GetProperty("errors").TryGetProperty("facts", out _));

        using var tooLong = await QaSupport.SendAsync(
            author,
            HttpMethod.Post,
            "/api/agora/editorial/articles",
            Article([new { label = new string('x', 41), text = "Valor" }]));
        var tooLongProblem = await QaSupport.AssertProblemAsync(tooLong, HttpStatusCode.BadRequest);
        Assert.True(tooLongProblem.GetProperty("errors").TryGetProperty("facts[0].label", out _));

        // Las filas en blanco se ignoran y el resto se guarda recortado y en orden.
        using var created = await QaSupport.SendAsync(
            author,
            HttpMethod.Post,
            "/api/agora/editorial/articles",
            Article([new { label = "  Inicio ", text = " 1 dic 1948 " }, new { label = "", text = "" }, new { label = "Cierre", text = "7 nov 1949" }]));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var card = (await ReadAsync(created)).GetProperty("detail").GetProperty("card");
        var id = card.GetProperty("id").GetGuid();
        var slug = card.GetProperty("slug").GetString()!;

        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(author, HttpMethod.Post, $"/api/agora/editorial/articles/{id}/publish"));
        using var anonymous = QaSupport.NewClient(_factory);
        using var publicPiece = await anonymous.GetAsync($"/api/agora/articles/{slug}");
        var facts = (await ReadAsync(publicPiece)).GetProperty("card").GetProperty("facts").EnumerateArray().ToList();

        Assert.Equal(2, facts.Count);
        Assert.Equal("Inicio", facts[0].GetProperty("label").GetString());
        Assert.Equal("1 dic 1948", facts[0].GetProperty("text").GetString());
        Assert.Equal("Cierre", facts[1].GetProperty("label").GetString());
    }

    [RequiresPostgresFact]
    public async Task Nobody_verifies_their_own_piece_and_verifying_needs_the_review_permission()
    {
        using var author = QaSupport.NewClient(_factory);
        await QaSupport.LoginAsync(author, OwnerEmail, OwnerPassword);
        var id = await CreateAndPublishAsync(author);

        // La persona que escribió la pieza no puede verificarla, aunque tenga el permiso de revisión (el Owner lo tiene).
        using var self = await QaSupport.SendAsync(
            author, HttpMethod.Post, $"/api/agora/editorial/articles/{id}/verify", new { scope = "Revisé las fuentes y las cifras citadas." });
        var problem = await QaSupport.AssertProblemAsync(self, HttpStatusCode.Forbidden);
        Assert.Equal("agora.verification.self", problem.GetProperty("code").GetString());

        using var member = QaSupport.NewClient(_factory);
        await QaSupport.LoginAsync(member, MemberEmail, MemberPassword);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            await QaSupport.StatusOfAsync(member, HttpMethod.Post, $"/api/agora/editorial/articles/{id}/verify", new { scope = "Revisé las fuentes y las cifras citadas." }));
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Get, "/api/agora/editorial/review"));
    }

    [RequiresPostgresFact]
    public async Task Saved_slugs_need_a_session_and_list_only_what_the_person_saved()
    {
        var (_, publishedSlug) = await SeedDraftAndPublishedAsync();
        using var anonymous = QaSupport.NewClient(_factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Get, "/api/agora/me/saved/slugs"));

        using var member = QaSupport.NewClient(_factory);
        await QaSupport.LoginAsync(member, MemberEmail, MemberPassword);
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(member, HttpMethod.Get, "/api/agora/me/saved/slugs"));

        using var owner = QaSupport.NewClient(_factory);
        await QaSupport.LoginAsync(owner, OwnerEmail, OwnerPassword);
        Assert.Equal(HttpStatusCode.NoContent, await QaSupport.StatusOfAsync(owner, HttpMethod.Put, $"/api/agora/articles/{publishedSlug}/saved"));
        using var response = await owner.GetAsync("/api/agora/me/saved/slugs");
        var slugs = (await ReadAsync(response)).GetProperty("slugs").EnumerateArray().Select(item => item.GetString());
        Assert.Contains(publishedSlug, slugs);
    }

    [RequiresPostgresFact]
    public async Task A_topic_or_series_is_deleted_only_when_it_has_no_pieces_of_any_status()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid draftCategoryId;
        Guid archivedSeriesId;
        using (var scope = OpenScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgoraDbContext>();
            var draftCategory = new Category { Slug = $"con-borrador-{suffix}", Name = $"Con borrador {suffix}" };
            var holder = new Category { Slug = $"anfitrion-{suffix}", Name = $"Anfitrión {suffix}" };
            var archivedSeries = new Series { Slug = $"archivada-{suffix}", Name = $"Archivada {suffix}" };
            db.Categories.AddRange(draftCategory, holder);
            db.Series.Add(archivedSeries);
            db.Articles.Add(NewArticle($"borrador-{suffix}", ArticleStatus.Draft, draftCategory.Id));
            db.Articles.Add(NewArticle($"archivada-{suffix}", ArticleStatus.Archived, holder.Id, archivedSeries.Id));
            await db.SaveChangesAsync();
            draftCategoryId = draftCategory.Id;
            archivedSeriesId = archivedSeries.Id;
        }

        var owner = await SharedOwnerAsync();

        // Con una pieza (borrador o archivada) no se puede eliminar.
        using var blockedCategory = await QaSupport.SendAsync(owner, HttpMethod.Delete, $"/api/agora/editorial/categories/{draftCategoryId}");
        var categoryProblem = await QaSupport.AssertProblemAsync(blockedCategory, HttpStatusCode.Conflict);
        Assert.Equal("agora.category.in_use", categoryProblem.GetProperty("code").GetString());
        using var blockedSeries = await QaSupport.SendAsync(owner, HttpMethod.Delete, $"/api/agora/editorial/series/{archivedSeriesId}");
        var seriesProblem = await QaSupport.AssertProblemAsync(blockedSeries, HttpStatusCode.Conflict);
        Assert.Equal("agora.series.in_use", seriesProblem.GetProperty("code").GetString());

        using var listed = await owner.GetAsync("/api/agora/editorial/taxonomy");
        var taxonomy = await ReadAsync(listed);
        Assert.Contains($"con-borrador-{suffix}", SlugsOf(taxonomy, "categories"));
        Assert.Contains($"archivada-{suffix}", SlugsOf(taxonomy, "series"));

        // Vacíos sí se eliminan, una sola vez.
        using var newCategory = await QaSupport.SendAsync(owner, HttpMethod.Post, "/api/agora/editorial/categories", new { name = $"Vacío {suffix}" });
        var emptyCategoryId = (await ReadAsync(newCategory)).GetProperty("id").GetGuid();
        using var newSeries = await QaSupport.SendAsync(owner, HttpMethod.Post, "/api/agora/editorial/series", new { name = $"Vacía {suffix}" });
        var emptySeriesId = (await ReadAsync(newSeries)).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NoContent, await QaSupport.StatusOfAsync(owner, HttpMethod.Delete, $"/api/agora/editorial/categories/{emptyCategoryId}"));
        Assert.Equal(HttpStatusCode.NoContent, await QaSupport.StatusOfAsync(owner, HttpMethod.Delete, $"/api/agora/editorial/series/{emptySeriesId}"));
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(owner, HttpMethod.Delete, $"/api/agora/editorial/categories/{emptyCategoryId}"));
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(owner, HttpMethod.Delete, $"/api/agora/editorial/series/{emptySeriesId}"));
    }

    [RequiresPostgresFact]
    public async Task An_archived_piece_can_change_topic_and_series_and_that_frees_the_old_ones_for_deletion()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid oldCategoryId, oldSeriesId, newCategoryId, newSeriesId, archivedId, draftId;
        using (var scope = OpenScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgoraDbContext>();
            var oldCategory = new Category { Slug = $"vieja-{suffix}", Name = $"Vieja {suffix}" };
            var oldSeries = new Series { Slug = $"vieja-serie-{suffix}", Name = $"Vieja serie {suffix}" };
            var newCategory = new Category { Slug = $"nueva-{suffix}", Name = $"Nueva {suffix}" };
            var newSeries = new Series { Slug = $"nueva-serie-{suffix}", Name = $"Nueva serie {suffix}" };
            db.Categories.AddRange(oldCategory, newCategory);
            db.Series.AddRange(oldSeries, newSeries);
            var archived = NewArticle($"archivada-{suffix}", ArticleStatus.Archived, oldCategory.Id, oldSeries.Id);
            var draft = NewArticle($"borrador-{suffix}", ArticleStatus.Draft, oldCategory.Id);
            db.Articles.AddRange(archived, draft);
            await db.SaveChangesAsync();
            (oldCategoryId, oldSeriesId, newCategoryId, newSeriesId, archivedId, draftId) =
                (oldCategory.Id, oldSeries.Id, newCategory.Id, newSeries.Id, archived.Id, draft.Id);
        }

        var owner = await SharedOwnerAsync();
        var path = $"/api/agora/editorial/articles/{archivedId}/placement";
        async Task<long> VersionOfAsync(Guid id)
        {
            using var response = await owner.GetAsync($"/api/agora/editorial/articles/{id}");
            return (await ReadAsync(response)).GetProperty("version").GetInt64();
        }

        var version = await VersionOfAsync(archivedId);

        // Con el tema viejo ocupado por la archivada no se puede eliminar.
        Assert.Equal(HttpStatusCode.Conflict, await QaSupport.StatusOfAsync(owner, HttpMethod.Delete, $"/api/agora/editorial/series/{oldSeriesId}"));

        // Rechazos: sin versión, tema o serie que no existen, número de serie fuera de rango y versión ajena.
        using var noVersion = await QaSupport.SendAsync(owner, HttpMethod.Put, path, new { categoryId = newCategoryId });
        Assert.Contains("version", (await QaSupport.AssertProblemAsync(noVersion, HttpStatusCode.BadRequest)).GetProperty("errors").EnumerateObject().Select(e => e.Name));
        using var noCategory = await QaSupport.SendAsync(owner, HttpMethod.Put, path, new { categoryId = Guid.NewGuid(), version });
        Assert.Contains("categoryId", (await QaSupport.AssertProblemAsync(noCategory, HttpStatusCode.BadRequest)).GetProperty("errors").EnumerateObject().Select(e => e.Name));
        using var noSeries = await QaSupport.SendAsync(owner, HttpMethod.Put, path, new { categoryId = newCategoryId, seriesId = Guid.NewGuid(), version });
        Assert.Contains("seriesId", (await QaSupport.AssertProblemAsync(noSeries, HttpStatusCode.BadRequest)).GetProperty("errors").EnumerateObject().Select(e => e.Name));
        using var badOrder = await QaSupport.SendAsync(owner, HttpMethod.Put, path, new { categoryId = newCategoryId, seriesId = newSeriesId, seriesOrder = 0, version });
        Assert.Contains("seriesOrder", (await QaSupport.AssertProblemAsync(badOrder, HttpStatusCode.BadRequest)).GetProperty("errors").EnumerateObject().Select(e => e.Name));
        using var stale = await QaSupport.SendAsync(owner, HttpMethod.Put, path, new { categoryId = newCategoryId, version = version + 1000 });
        Assert.Equal("agora.article.concurrency", (await QaSupport.AssertProblemAsync(stale, HttpStatusCode.Conflict)).GetProperty("code").GetString());

        // Solo vale para archivadas: un borrador se edita por la vía normal.
        using var notArchived = await QaSupport.SendAsync(
            owner, HttpMethod.Put, $"/api/agora/editorial/articles/{draftId}/placement", new { categoryId = newCategoryId, version = await VersionOfAsync(draftId) });
        Assert.Equal("agora.article.invalid_state", (await QaSupport.AssertProblemAsync(notArchived, HttpStatusCode.Conflict)).GetProperty("code").GetString());

        // El cambio válido mueve la pieza, la deja archivada y no toca el contenido sustantivo.
        using var moved = await QaSupport.SendAsync(owner, HttpMethod.Put, path, new { categoryId = newCategoryId, seriesId = newSeriesId, seriesOrder = 2, version });
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        var result = await ReadAsync(moved);
        Assert.Equal("archived", result.GetProperty("status").GetString());
        Assert.Equal(newCategoryId, result.GetProperty("categoryId").GetGuid());
        Assert.Equal(newSeriesId, result.GetProperty("seriesId").GetGuid());
        Assert.Equal(1, result.GetProperty("substantiveVersion").GetInt32());

        // La serie vieja ya no tiene piezas: se puede eliminar. El tema viejo sigue en uso por el borrador.
        Assert.Equal(HttpStatusCode.NoContent, await QaSupport.StatusOfAsync(owner, HttpMethod.Delete, $"/api/agora/editorial/series/{oldSeriesId}"));
        Assert.Equal(HttpStatusCode.Conflict, await QaSupport.StatusOfAsync(owner, HttpMethod.Delete, $"/api/agora/editorial/categories/{oldCategoryId}"));

        // Una pieza sin serie la quita del todo.
        using var withoutSeries = await QaSupport.SendAsync(
            owner, HttpMethod.Put, path, new { categoryId = newCategoryId, seriesId = (Guid?)null, version = await VersionOfAsync(archivedId) });
        Assert.Equal(HttpStatusCode.OK, withoutSeries.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await ReadAsync(withoutSeries)).GetProperty("seriesId").ValueKind);
    }

    [RequiresPostgresFact]
    public async Task Deleting_a_topic_or_series_needs_a_session_and_the_manage_permission()
    {
        using var anonymous = QaSupport.NewClient(_factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Delete, $"/api/agora/editorial/categories/{Guid.NewGuid()}"));
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Delete, $"/api/agora/editorial/series/{Guid.NewGuid()}"));

        using var member = QaSupport.NewClient(_factory);
        await QaSupport.LoginAsync(member, MemberEmail, MemberPassword);
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Delete, $"/api/agora/editorial/categories/{Guid.NewGuid()}"));
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Delete, $"/api/agora/editorial/series/{Guid.NewGuid()}"));
    }

    [RequiresPostgresFact]
    public async Task Public_topics_and_series_appear_only_when_they_have_a_published_piece()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        string emptyTopic = $"vacio-{suffix}", draftTopic = $"borrador-{suffix}", publishedTopic = $"publicado-{suffix}";
        string emptySeries = $"serie-vacia-{suffix}", draftSeries = $"serie-borrador-{suffix}", publishedSeries = $"serie-publicada-{suffix}";
        using (var scope = OpenScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgoraDbContext>();
            var categories = new[] { emptyTopic, draftTopic, publishedTopic }.ToDictionary(slug => slug, slug => new Category { Slug = slug, Name = slug });
            var series = new[] { emptySeries, draftSeries, publishedSeries }.ToDictionary(slug => slug, slug => new Series { Slug = slug, Name = slug });
            db.Categories.AddRange(categories.Values);
            db.Series.AddRange(series.Values);
            db.Articles.Add(NewArticle($"pieza-borrador-{suffix}", ArticleStatus.Draft, categories[draftTopic].Id, series[draftSeries].Id));
            db.Articles.Add(NewArticle($"pieza-publicada-{suffix}", ArticleStatus.Published, categories[publishedTopic].Id, series[publishedSeries].Id));
            await db.SaveChangesAsync();
        }

        using var anonymous = QaSupport.NewClient(_factory);
        async Task AssertPublicAsync(bool draftVisible)
        {
            foreach (var path in new[] { "/api/agora/taxonomy", "/api/agora/home" })
            {
                using var response = await anonymous.GetAsync(path);
                var json = await ReadAsync(response);
                var topics = SlugsOf(json, "categories");
                var seriesSlugs = SlugsOf(json, "series");
                Assert.Contains(publishedTopic, topics);
                Assert.Contains(publishedSeries, seriesSlugs);
                Assert.DoesNotContain(emptyTopic, topics);
                Assert.DoesNotContain(emptySeries, seriesSlugs);
                Assert.Equal(draftVisible, topics.Contains(draftTopic));
                Assert.Equal(draftVisible, seriesSlugs.Contains(draftSeries));
            }
        }

        // Vacío o solo con un borrador: no se ve. El panel, en cambio, los lista todos con sus cuentas.
        await AssertPublicAsync(draftVisible: false);
        var owner = await SharedOwnerAsync();
        using var panel = await owner.GetAsync("/api/agora/editorial/taxonomy");
        var panelJson = await ReadAsync(panel);
        var draftItem = panelJson.GetProperty("categories").EnumerateArray().Single(item => item.GetProperty("slug").GetString() == draftTopic);
        Assert.Equal(1, draftItem.GetProperty("articleCount").GetInt32());
        Assert.Equal(0, draftItem.GetProperty("publishedCount").GetInt32());
        Assert.Contains(emptyTopic, SlugsOf(panelJson, "categories"));
        Assert.Contains(emptySeries, SlugsOf(panelJson, "series"));

        // Al publicar su borrador, aparecen.
        using (var scope = OpenScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgoraDbContext>();
            var now = DateTimeOffset.UtcNow;
            await db.Articles.Where(a => a.Slug == $"pieza-borrador-{suffix}")
                .ExecuteUpdateAsync(set => set.SetProperty(a => a.Status, ArticleStatus.Published).SetProperty(a => a.PublishedAt, now));
        }

        await AssertPublicAsync(draftVisible: true);
    }

    private const string ImportPath = "/api/agora/editorial/import";

    private static object ImportItem(string topic, string series, string title, object? publishedAt, int? order, bool withTopic = true) => new
    {
        title,
        summary = "Un resumen breve de la investigación.",
        contentType = "hechos",
        body = "Cuerpo de la investigación.",
        topic = withTopic ? topic : null,
        topicDescription = "Tema creado por la importación.",
        series,
        seriesDescription = "Serie creada por la importación.",
        seriesOrder = order,
        tags = new[] { "importada" },
        sources = new object[]
        {
            new { title = "Fuente uno", url = "https://example.org/uno", kind = "oficial" },
            new { title = "Fuente dos", url = "https://example.org/dos", kind = "academic" },
        },
        video = new { url = "https://www.youtube.com/watch?v=abcdefghijk", title = "Video de la investigación", note = "Canal de prueba." },
        publishedAt,
    };

    [RequiresPostgresFact]
    public async Task Importing_investigations_needs_the_import_permission()
    {
        var body = new { items = new object[] { new { title = "Intento sin permiso" } }, dryRun = true };

        using var anonymous = QaSupport.NewClient(_factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Post, ImportPath, body));

        // Toda cuenta tiene el permiso de interactuar y nada más: no basta para importar.
        using var member = QaSupport.NewClient(_factory);
        await QaSupport.LoginAsync(member, MemberEmail, MemberPassword);
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Post, ImportPath, body));

        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(await SharedOwnerAsync(), HttpMethod.Post, ImportPath, body));
    }

    [RequiresPostgresFact]
    public async Task An_import_creates_drafts_with_their_topic_series_and_date_and_publishing_keeps_that_date()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var owner = await SharedOwnerAsync();
        var topic = $"Historia importada {suffix}";
        var series = $"Serie importada {suffix}";

        using var response = await QaSupport.SendAsync(owner, HttpMethod.Post, ImportPath, new
        {
            items = new[]
            {
                ImportItem(topic, series, $"Primera investigación {suffix}", "2026-03-14T09:30:00-06:00", 1),
                ImportItem(topic, series, $"Segunda investigación {suffix}", "no es una fecha", null),
            },
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await ReadAsync(response);
        Assert.Equal(2, result.GetProperty("imported").GetInt32());
        Assert.Equal(topic, result.GetProperty("newTopics")[0].GetString());
        Assert.Equal(series, result.GetProperty("newSeries")[0].GetString());
        var items = result.GetProperty("items").EnumerateArray().ToList();
        Assert.All(items, item => Assert.Equal("created", item.GetProperty("status").GetString()));
        Assert.Equal(1, items[0].GetProperty("seriesOrder").GetInt32());
        Assert.Equal(2, items[1].GetProperty("seriesOrder").GetInt32()); // sin número: sigue al último de la serie
        Assert.Equal(JsonValueKind.Null, items[1].GetProperty("publishedAt").ValueKind);
        Assert.False(string.IsNullOrWhiteSpace(items[1].GetProperty("dateNote").GetString()));

        // Entran como borrador, no públicas, con el tema y la serie ya asociados.
        var firstId = items[0].GetProperty("articleId").GetGuid();
        var secondId = items[1].GetProperty("articleId").GetGuid();
        using var draft = await QaSupport.SendAsync(owner, HttpMethod.Get, $"/api/agora/editorial/articles/{firstId}");
        var draftJson = await ReadAsync(draft);
        Assert.Equal("draft", draftJson.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, draftJson.GetProperty("seriesId").ValueKind);
        var firstSlug = items[0].GetProperty("slug").GetString();
        using var anonymous = QaSupport.NewClient(_factory);
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Get, $"/api/agora/articles/{firstSlug}"));

        // Al publicar, la fecha indicada se conserva; la que no la traía toma la hora de publicación.
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(owner, HttpMethod.Post, $"/api/agora/editorial/articles/{firstId}/publish"));
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(owner, HttpMethod.Post, $"/api/agora/editorial/articles/{secondId}/publish"));
        var first = await ReadAsync(await anonymous.GetAsync($"/api/agora/articles/{firstSlug}"));
        var second = await ReadAsync(await anonymous.GetAsync($"/api/agora/articles/{items[1].GetProperty("slug").GetString()}"));
        Assert.Equal(
            new DateTimeOffset(2026, 3, 14, 15, 30, 0, TimeSpan.Zero),
            first.GetProperty("card").GetProperty("publishedAt").GetDateTimeOffset());
        Assert.InRange(
            (DateTimeOffset.UtcNow - second.GetProperty("card").GetProperty("publishedAt").GetDateTimeOffset()).TotalMinutes, -1, 5);
    }

    [RequiresPostgresFact]
    public async Task A_dry_run_saves_nothing_and_repeated_or_invalid_items_are_skipped_without_stopping_the_rest()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var owner = await SharedOwnerAsync();
        var topic = $"Tema de revisión {suffix}";
        var title = $"Investigación de revisión {suffix}";
        var items = new[]
        {
            ImportItem(topic, "", title, null, null),
            ImportItem(topic, "", $"Sin tema {suffix}", null, null, withTopic: false),
        };

        using var review = await QaSupport.SendAsync(owner, HttpMethod.Post, ImportPath, new { items, dryRun = true });
        var reviewJson = await ReadAsync(review);
        Assert.Equal(1, reviewJson.GetProperty("imported").GetInt32());
        Assert.Equal(1, reviewJson.GetProperty("invalid").GetInt32());
        Assert.Equal("ready", reviewJson.GetProperty("items")[0].GetProperty("status").GetString());
        Assert.True(reviewJson.GetProperty("items")[1].GetProperty("errors").TryGetProperty("topic", out _));
        using (var scope = OpenScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgoraDbContext>();
            Assert.False(await db.Articles.AnyAsync(a => a.Title == title));
            Assert.False(await db.Categories.AnyAsync(c => c.Name == topic));
        }

        using var first = await QaSupport.SendAsync(owner, HttpMethod.Post, ImportPath, new { items });
        Assert.Equal(1, (await ReadAsync(first)).GetProperty("imported").GetInt32());

        using var again = await QaSupport.SendAsync(owner, HttpMethod.Post, ImportPath, new { items });
        var againJson = await ReadAsync(again);
        Assert.Equal(0, againJson.GetProperty("imported").GetInt32());
        Assert.Equal(1, againJson.GetProperty("duplicates").GetInt32());
        using (var scope = OpenScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgoraDbContext>();
            Assert.Equal(1, await db.Articles.CountAsync(a => a.Title == title));
        }
    }

    [RequiresPostgresFact]
    public async Task Importing_with_publish_publishes_the_complete_pieces_and_keeps_the_incomplete_ones_as_drafts()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var owner = await SharedOwnerAsync();
        var topic = $"Tema publicado {suffix}";
        var incomplete = new
        {
            title = $"Incompleta al importar {suffix}",
            summary = "Un resumen breve de la investigación.",
            contentType = "hechos",
            body = "Cuerpo de la investigación.",
            topic,
            sources = new object[] { new { title = "Una sola fuente", url = "https://example.org/uno", kind = "oficial" } },
        };
        var items = new[]
        {
            ImportItem(topic, "", $"Con fecha al importar {suffix}", "2026-03-14T09:30:00-06:00", null),
            ImportItem(topic, "", $"Sin fecha al importar {suffix}", null, null),
            incomplete,
        };
        using var anonymous = QaSupport.NewClient(_factory);

        // La revisión dice qué se publicaría, pero no guarda ni publica nada.
        using var review = await QaSupport.SendAsync(owner, HttpMethod.Post, ImportPath, new { items, dryRun = true, publish = true });
        var reviewItems = (await ReadAsync(review)).GetProperty("items").EnumerateArray().ToList();
        Assert.Equal([true, true, false], reviewItems.Select(i => i.GetProperty("published").GetBoolean()).ToArray());
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Get, $"/api/agora/articles/{reviewItems[0].GetProperty("slug").GetString()}"));

        using var response = await QaSupport.SendAsync(owner, HttpMethod.Post, ImportPath, new { items, publish = true });
        var result = await ReadAsync(response);
        Assert.Equal(3, result.GetProperty("imported").GetInt32());
        Assert.Equal(2, result.GetProperty("published").GetInt32());
        var created = result.GetProperty("items").EnumerateArray().ToList();

        // Con fecha indicada se conserva; sin fecha toma la hora de la importación.
        var dated = await ReadAsync(await anonymous.GetAsync($"/api/agora/articles/{created[0].GetProperty("slug").GetString()}"));
        Assert.Equal(new DateTimeOffset(2026, 3, 14, 15, 30, 0, TimeSpan.Zero), dated.GetProperty("card").GetProperty("publishedAt").GetDateTimeOffset());
        var undated = await ReadAsync(await anonymous.GetAsync($"/api/agora/articles/{created[1].GetProperty("slug").GetString()}"));
        Assert.InRange((DateTimeOffset.UtcNow - undated.GetProperty("card").GetProperty("publishedAt").GetDateTimeOffset()).TotalMinutes, -1, 5);

        // La que no cumple lo mínimo para publicar queda como borrador y se avisa.
        Assert.False(created[2].GetProperty("published").GetBoolean());
        Assert.Contains(created[2].GetProperty("warnings").EnumerateArray(), w => w.GetString()!.StartsWith("No se publicó", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Get, $"/api/agora/articles/{created[2].GetProperty("slug").GetString()}"));
        using var draft = await QaSupport.SendAsync(owner, HttpMethod.Get, $"/api/agora/editorial/articles/{created[2].GetProperty("articleId").GetGuid()}");
        Assert.Equal("draft", (await ReadAsync(draft)).GetProperty("status").GetString());
    }

    [RequiresPostgresFact]
    public async Task The_feed_pages_by_cursor_without_repeating_or_skipping_and_rejects_a_foreign_cursor()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var category = $"flujo-{suffix}";
        using (var scope = OpenScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgoraDbContext>();
            var topic = new Category { Slug = category, Name = $"Flujo {suffix}" };
            db.Categories.Add(topic);
            // Cinco publicadas en el mismo instante (como una importación): el identificador desempata. Más un borrador que no sale.
            var at = DateTimeOffset.UtcNow.AddMinutes(-1);
            for (var i = 0; i < 5; i++)
            {
                var article = NewArticle($"flujo-{suffix}-{i}", ArticleStatus.Published, topic.Id);
                article.PublishedAt = at;
                db.Articles.Add(article);
            }

            db.Articles.Add(NewArticle($"flujo-{suffix}-borrador", ArticleStatus.Draft, topic.Id));
            await db.SaveChangesAsync();
        }

        using var anonymous = QaSupport.NewClient(_factory);
        var seen = new List<string?>();
        string? cursor = null;
        for (var page = 0; page < 5; page++)
        {
            var path = $"/api/agora/feed?category={category}&limit=2" + (cursor is null ? "" : $"&cursor={cursor}");
            var json = await ReadAsync(await anonymous.GetAsync(path));
            seen.AddRange(SlugsOf(json, "items"));
            // Solo la primera tanda cuenta el total.
            Assert.Equal(page == 0 ? JsonValueKind.Number : JsonValueKind.Null, json.GetProperty("totalCount").ValueKind);
            if (page == 0)
            {
                Assert.Equal(5, json.GetProperty("totalCount").GetInt32());
            }

            cursor = json.GetProperty("nextCursor").GetString();
            if (cursor is null)
            {
                break;
            }
        }

        Assert.Null(cursor);
        Assert.Equal(5, seen.Count);
        Assert.Equal(5, seen.Distinct().Count());
        Assert.DoesNotContain($"flujo-{suffix}-borrador", seen);

        using var foreign = await anonymous.GetAsync($"/api/agora/feed?category={category}&cursor=no-es-un-cursor");
        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task The_mixed_home_pages_without_repeating_and_puts_what_the_person_read_at_the_end()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var slugs = Enumerable.Range(0, 4).Select(i => $"mezcla-{suffix}-{i}").ToList();
        using (var scope = OpenScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgoraDbContext>();
            var topic = new Category { Slug = $"mezcla-{suffix}", Name = $"Mezcla {suffix}" };
            db.Categories.Add(topic);
            foreach (var slug in slugs)
            {
                var article = NewArticle(slug, ArticleStatus.Published, topic.Id);
                article.PublishedAt = DateTimeOffset.UtcNow.AddHours(-1);
                db.Articles.Add(article);
            }

            await db.SaveChangesAsync();
        }

        using var anonymous = QaSupport.NewClient(_factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Put, $"/api/agora/articles/{slugs[0]}/seen"));

        var owner = await SharedOwnerAsync();
        Assert.Equal(HttpStatusCode.NoContent, await QaSupport.StatusOfAsync(owner, HttpMethod.Put, $"/api/agora/articles/{slugs[0]}/seen"));
        Assert.Equal(HttpStatusCode.NoContent, await QaSupport.StatusOfAsync(owner, HttpMethod.Put, $"/api/agora/articles/{slugs[0]}/seen"));

        async Task<(List<string?> Slugs, int Total)> ReadAllAsync(int seed)
        {
            var seen = new List<string?>();
            var total = 0;
            string? cursor = null;
            for (var page = 0; page < 500; page++)
            {
                using var response = await QaSupport.SendAsync(
                    owner, HttpMethod.Get, $"/api/agora/feed?order=mixed&seed={seed}&limit=5" + (cursor is null ? "" : $"&cursor={cursor}"));
                var json = await ReadAsync(response);
                if (page == 0)
                {
                    total = json.GetProperty("totalCount").GetInt32();
                }

                seen.AddRange(SlugsOf(json, "items"));
                cursor = json.GetProperty("nextCursor").GetString();
                if (cursor is null)
                {
                    break;
                }
            }

            return (seen, total);
        }

        var (order, total) = await ReadAllAsync(42);
        Assert.Equal(total, order.Count);
        Assert.Equal(order.Count, order.Distinct().Count());
        // Lo leído baja al final; lo nuevo sin leer va antes.
        Assert.All(slugs.Skip(1), slug => Assert.True(order.IndexOf(slug) < order.IndexOf(slugs[0])));
    }

    private const string NewsImportPath = "/api/agora/editorial/news/import";
    private const string NewsCatalogPath = "/api/agora/editorial/news/import/catalog";

    [RequiresPostgresFact]
    public async Task Importing_news_needs_a_session_and_the_import_permission()
    {
        var body = new { items = new object[] { new { headline = "Intento sin permiso" } }, dryRun = true };

        using var anonymous = QaSupport.NewClient(_factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Post, NewsImportPath, body));
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Get, NewsCatalogPath));

        using var member = QaSupport.NewClient(_factory);
        await QaSupport.LoginAsync(member, MemberEmail, MemberPassword);
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Post, NewsImportPath, body));
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Get, NewsCatalogPath));

        var owner = await SharedOwnerAsync();
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(owner, HttpMethod.Post, NewsImportPath, body));
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(owner, HttpMethod.Get, NewsCatalogPath));
        Assert.Equal(HttpStatusCode.BadRequest, await QaSupport.StatusOfAsync(owner, HttpMethod.Post, NewsImportPath, new { items = Array.Empty<object>() }));
    }

    [RequiresPostgresFact]
    public async Task Importing_news_accepts_only_official_or_authorized_press_skips_repeats_and_feeds_the_topic_catalog()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var cr = DateTime.UtcNow.AddHours(-6).Date;
        string Day(int daysAgo) => cr.AddDays(-daysAgo).ToString("yyyy-MM-dd");
        var topic = $"Presupuesto nacional {suffix}";
        object News(string headline, string url, string date, string? topicName = null) => new
        {
            headline,
            outlet = "Banco Central de Costa Rica",
            publishedOn = date,
            url,
            contextNote = "Resumen propio de Ágora: qué se anunció y por qué le importa a la población.",
            topic = topicName,
        };

        var items = new[]
        {
            News($"Primera noticia oficial {suffix}", $"https://www.bccr.fi.cr/noticias/{suffix}-a?utm_source=correo#parte", Day(3), topic),
            News($"Nota de un medio autorizado {suffix}", $"https://www.nacion.com/economia/{suffix}", Day(1), topic),
            News($"Medio no autorizado {suffix}", $"https://elblogdealguien.blogspot.com/{suffix}", Day(1), topic),
            News($"Sin cifrado {suffix}", $"http://www.bccr.fi.cr/noticias/{suffix}-b", Day(1), topic),
            News($"Fecha futura {suffix}", $"https://www.bccr.fi.cr/noticias/{suffix}-c", Day(-2), topic),
            News($"Fecha mal escrita {suffix}", $"https://www.bccr.fi.cr/noticias/{suffix}-d", "03/12/2026", topic),
            News($"Sin tema {suffix}", $"https://www.bccr.fi.cr/noticias/{suffix}-e", Day(1)),
            News($"Segunda noticia oficial {suffix}", $"https://www.hacienda.go.cr/{suffix}", Day(1), topic.ToLowerInvariant()),
            News($"Repetida por enlace {suffix}", $"https://bccr.fi.cr/noticias/{suffix}-a/", Day(2), topic),
        };
        var owner = await SharedOwnerAsync();

        // Revisión: dice qué pasaría y no guarda nada.
        using var review = await QaSupport.SendAsync(owner, HttpMethod.Post, NewsImportPath, new { items, dryRun = true });
        var preview = await ReadAsync(review);
        List<string?> expected = ["ready", "ready", "invalid", "invalid", "invalid", "invalid", "invalid", "ready", "duplicate"];
        Assert.Equal(expected, preview.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("status").GetString()).ToList());
        Assert.Equal(3, preview.GetProperty("imported").GetInt32());
        Assert.Equal(5, preview.GetProperty("invalid").GetInt32());
        Assert.Equal(1, preview.GetProperty("duplicates").GetInt32());
        // La institución es fuente oficial; el medio autorizado, prensa; el resto no se admite.
        Assert.Equal("official", preview.GetProperty("items")[0].GetProperty("sourceKind").GetString());
        Assert.Equal("press", preview.GetProperty("items")[1].GetProperty("sourceKind").GetString());
        var rejected = preview.GetProperty("items")[2].GetProperty("errors").GetProperty("url")[0].GetString();
        Assert.Contains("fuente permitida", rejected, StringComparison.Ordinal);
        using var none = await owner.GetAsync($"/api/agora/news?topic={Uri.EscapeDataString(suffix)}");
        Assert.Equal(0, (await ReadAsync(none)).GetProperty("totalCount").GetInt32());

        // Importación real: entran la oficial, la de prensa autorizada y la otra oficial, con el enlace limpio y el tema con su ortografía original.
        using var done = await QaSupport.SendAsync(owner, HttpMethod.Post, NewsImportPath, new { items });
        var result = await ReadAsync(done);
        Assert.Equal(3, result.GetProperty("imported").GetInt32());
        Assert.Equal(new List<string?> { topic }, result.GetProperty("newTopics").EnumerateArray().Select(t => t.GetString()).ToList());
        using var anonymous = QaSupport.NewClient(_factory);
        var listed = await ReadAsync(await anonymous.GetAsync($"/api/agora/news?topic={Uri.EscapeDataString(suffix)}"));
        var stored = listed.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(3, stored.Count);
        Assert.All(stored, n => Assert.Equal(topic, n.GetProperty("topic").GetString()));
        Assert.Contains(stored, n => n.GetProperty("url").GetString() == $"https://www.bccr.fi.cr/noticias/{suffix}-a");

        // Importar otra vez lo mismo no repite nada.
        using var again = await QaSupport.SendAsync(owner, HttpMethod.Post, NewsImportPath, new { items });
        var repeated = await ReadAsync(again);
        Assert.Equal(0, repeated.GetProperty("imported").GetInt32());
        Assert.Equal(4, repeated.GetProperty("duplicates").GetInt32());

        // El catálogo para el prompt: la fecha de hoy, lo que se acepta como oficial y el tema con su última fecha y sus titulares.
        var catalog = await ReadAsync(await owner.GetAsync(NewsCatalogPath));
        Assert.Equal(cr.ToString("yyyy-MM-dd"), catalog.GetProperty("today").GetString());
        Assert.Contains(catalog.GetProperty("officialHosts").EnumerateArray(), h => h.GetString() == "*.go.cr");
        Assert.Contains(catalog.GetProperty("pressHosts").EnumerateArray(), h => h.GetString() == "nacion.com");
        var entry = catalog.GetProperty("topics").EnumerateArray().Single(t => t.GetProperty("name").GetString() == topic);
        Assert.Equal(3, entry.GetProperty("count").GetInt32());
        Assert.Equal(Day(1), entry.GetProperty("lastPublishedOn").GetString());
        Assert.Equal(3, entry.GetProperty("recent").GetArrayLength());
    }

    [RequiresPostgresFact]
    public async Task Saved_instructions_for_news_are_separate_from_research_and_have_their_own_rules()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var owner = await SharedOwnerAsync();
        var name = $"Seguimiento semanal {suffix}";

        // Sin tema: en noticias es opcional. Hasta 30 noticias (investigación admite 10).
        using var created = await QaSupport.SendAsync(owner, HttpMethod.Post, BriefsPath, new { kind = "news", name, count = 25 });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var brief = await ReadAsync(created);
        Assert.Equal("news", brief.GetProperty("kind").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, await QaSupport.StatusOfAsync(owner, HttpMethod.Post, BriefsPath, new { kind = "news", name = $"Demasiadas {suffix}", count = 31 }));
        Assert.Equal(HttpStatusCode.BadRequest, await QaSupport.StatusOfAsync(owner, HttpMethod.Post, BriefsPath, new { name = $"Sin tema {suffix}", count = 3 }));
        Assert.Equal(HttpStatusCode.BadRequest, await QaSupport.StatusOfAsync(owner, HttpMethod.Post, BriefsPath, new { kind = "otro", name = $"Tipo raro {suffix}", count = 3 }));

        // Cada lista muestra solo lo suyo, y el mismo nombre puede existir en las dos.
        var news = await ReadAsync(await owner.GetAsync($"{BriefsPath}?kind=news"));
        var research = await ReadAsync(await owner.GetAsync(BriefsPath));
        Assert.Contains(news.EnumerateArray(), b => b.GetProperty("name").GetString() == name);
        Assert.DoesNotContain(research.EnumerateArray(), b => b.GetProperty("name").GetString() == name);
        Assert.Equal(HttpStatusCode.Created, await QaSupport.StatusOfAsync(owner, HttpMethod.Post, BriefsPath, new { name, topics = "Algo que investigar", count = 3 }));
        Assert.Equal(HttpStatusCode.Conflict, await QaSupport.StatusOfAsync(owner, HttpMethod.Post, BriefsPath, new { kind = "news", name = name.ToUpperInvariant(), count = 3 }));
    }

    private const string BriefsPath = "/api/agora/editorial/research-briefs";
    private const string CatalogPath = "/api/agora/editorial/import/catalog";

    [RequiresPostgresFact]
    public async Task Research_instructions_and_the_catalog_need_the_import_permission()
    {
        var brief = new { name = "Intento sin permiso", topics = "Algo que investigar", count = 5 };
        var someId = Guid.NewGuid();

        using var anonymous = QaSupport.NewClient(_factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Get, BriefsPath));
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Get, CatalogPath));

        // Toda cuenta tiene el permiso de interactuar y nada más: no basta para las instrucciones ni para el catálogo.
        using var member = QaSupport.NewClient(_factory);
        await QaSupport.LoginAsync(member, MemberEmail, MemberPassword);
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Get, BriefsPath));
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Post, BriefsPath, brief));
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Put, $"{BriefsPath}/{someId}", brief));
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Delete, $"{BriefsPath}/{someId}"));
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Get, CatalogPath));

        var owner = await SharedOwnerAsync();
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(owner, HttpMethod.Get, BriefsPath));
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(owner, HttpMethod.Get, CatalogPath));
    }

    [RequiresPostgresFact]
    public async Task Research_instructions_are_validated_saved_edited_and_deleted()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var owner = await SharedOwnerAsync();

        using var invalid = await QaSupport.SendAsync(owner, HttpMethod.Post, BriefsPath, new { name = "", topics = "", count = 99 });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var errors = (await ReadAsync(invalid)).GetProperty("errors");
        Assert.True(errors.TryGetProperty("name", out _));
        Assert.True(errors.TryGetProperty("topics", out _));
        Assert.True(errors.TryGetProperty("count", out _));

        using var created = await QaSupport.SendAsync(
            owner, HttpMethod.Post, BriefsPath, new { name = $"Hitos {suffix}", topics = "Serie de hitos", count = 5, dateRange = "", delivered = "  " });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await ReadAsync(created)).GetProperty("id").GetGuid();

        // El nombre no se repite, sin importar mayúsculas ni minúsculas.
        Assert.Equal(
            HttpStatusCode.Conflict,
            await QaSupport.StatusOfAsync(owner, HttpMethod.Post, BriefsPath, new { name = $"HITOS {suffix}", topics = "Otra", count = 5 }));

        using var other = await QaSupport.SendAsync(owner, HttpMethod.Post, BriefsPath, new { name = $"Otras {suffix}", topics = "Otra serie", count = 3 });
        var otherId = (await ReadAsync(other)).GetProperty("id").GetGuid();
        Assert.Equal(
            HttpStatusCode.Conflict,
            await QaSupport.StatusOfAsync(owner, HttpMethod.Put, $"{BriefsPath}/{otherId}", new { name = $"Hitos {suffix}", topics = "Otra serie", count = 3 }));

        using var edited = await QaSupport.SendAsync(
            owner, HttpMethod.Put, $"{BriefsPath}/{id}", new { name = $"Hitos {suffix}", topics = "Serie de hitos, segunda tanda", count = 7, dateRange = "sin fechas" });
        var editedJson = await ReadAsync(edited);
        Assert.Equal(7, editedJson.GetProperty("count").GetInt32());
        Assert.Equal("sin fechas", editedJson.GetProperty("dateRange").GetString());
        Assert.Equal(JsonValueKind.Null, editedJson.GetProperty("delivered").ValueKind); // lo vacío no se guarda

        using var list = await QaSupport.SendAsync(owner, HttpMethod.Get, BriefsPath);
        var listed = (await ReadAsync(list)).EnumerateArray().ToList();
        Assert.Contains(listed, item => item.GetProperty("id").GetGuid() == id && item.GetProperty("topics").GetString() == "Serie de hitos, segunda tanda");

        Assert.Equal(HttpStatusCode.NoContent, await QaSupport.StatusOfAsync(owner, HttpMethod.Delete, $"{BriefsPath}/{id}"));
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(owner, HttpMethod.Delete, $"{BriefsPath}/{id}"));
        Assert.Equal(HttpStatusCode.NoContent, await QaSupport.StatusOfAsync(owner, HttpMethod.Delete, $"{BriefsPath}/{otherId}"));
    }

    [RequiresPostgresFact]
    public async Task The_catalog_lists_existing_topics_and_series_with_the_next_order()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var owner = await SharedOwnerAsync();
        var topic = $"Tema del catálogo {suffix}";
        var series = $"Serie del catálogo {suffix}";

        using var import = await QaSupport.SendAsync(owner, HttpMethod.Post, ImportPath, new
        {
            items = new[]
            {
                ImportItem(topic, series, $"Primera del catálogo {suffix}", null, 1),
                ImportItem(topic, series, $"Segunda del catálogo {suffix}", null, 4),
            },
        });
        Assert.Equal(2, (await ReadAsync(import)).GetProperty("imported").GetInt32());

        using var response = await QaSupport.SendAsync(owner, HttpMethod.Get, CatalogPath);
        var catalog = await ReadAsync(response);
        Assert.Contains(catalog.GetProperty("topics").EnumerateArray(), t => t.GetProperty("name").GetString() == topic);
        var entry = catalog.GetProperty("series").EnumerateArray().Single(s => s.GetProperty("name").GetString() == series);
        Assert.Equal(topic, entry.GetProperty("topic").GetString());
        Assert.Equal(2, entry.GetProperty("pieces").GetInt32());
        Assert.Equal(5, entry.GetProperty("nextOrder").GetInt32()); // sigue al número más alto, no a la cantidad
    }

    private static readonly SemaphoreSlim OwnerGate = new(1, 1);
    private static HttpClient? _sharedOwner;

    /// <summary>
    /// Una sola sesión de la persona propietaria para varias pruebas: el limitador admite 12 inicios por minuto por IP y esta clase
    /// ya hace varios (docs/TESTING.md §3). El cliente vive hasta que termina el proceso de pruebas.
    /// </summary>
    private async Task<HttpClient> SharedOwnerAsync()
    {
        await OwnerGate.WaitAsync();
        try
        {
            if (_sharedOwner is null)
            {
                var client = QaSupport.NewClient(_factory);
                await QaSupport.LoginAsync(client, OwnerEmail, OwnerPassword);
                _sharedOwner = client;
            }

            return _sharedOwner;
        }
        finally
        {
            OwnerGate.Release();
        }
    }

    private static List<string?> SlugsOf(JsonElement json, string property) =>
        json.GetProperty(property).EnumerateArray().Select(item => item.GetProperty("slug").GetString()).ToList();

    private IServiceScope OpenScope()
    {
        _ = _factory.Server; // Arranca el host: aplica las migraciones en la base aislada.
        return _factory.Services.CreateScope();
    }

    private async Task<Guid> CreateAndPublishAsync(HttpClient author)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        using var category = await QaSupport.SendAsync(author, HttpMethod.Post, "/api/agora/editorial/categories", new { name = $"Sociedad {suffix}" });
        var categoryId = (await ReadAsync(category)).GetProperty("id").GetGuid();
        using var created = await QaSupport.SendAsync(
            author,
            HttpMethod.Post,
            "/api/agora/editorial/articles",
            new
            {
                title = $"Pieza para verificar {suffix}",
                summary = "Un resumen breve de la pieza.",
                contentType = "analysis",
                body = "Cuerpo de la pieza.",
                categoryId,
                sources = new object[]
                {
                    new { title = "Fuente uno", url = "https://example.org/uno" },
                    new { title = "Fuente dos", url = "https://example.org/dos" },
                },
            });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await ReadAsync(created)).GetProperty("detail").GetProperty("card").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(author, HttpMethod.Post, $"/api/agora/editorial/articles/{id}/publish"));
        return id;
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private async Task<(string DraftSlug, string PublishedSlug)> SeedDraftAndPublishedAsync()
    {
        using var client = _factory.CreateClient(); // Arranca el host: aplica las migraciones en la base aislada.
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AgoraDbContext>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var category = new Category { Slug = $"prueba-{suffix}", Name = $"Prueba {suffix}" };
        db.Categories.Add(category);
        db.Articles.Add(NewArticle($"borrador-{suffix}", ArticleStatus.Draft, category.Id));
        db.Articles.Add(NewArticle($"publicada-{suffix}", ArticleStatus.Published, category.Id));
        await db.SaveChangesAsync();
        return ($"borrador-{suffix}", $"publicada-{suffix}");
    }

    private static Article NewArticle(string slug, ArticleStatus status, Guid categoryId, Guid? seriesId = null)
    {
        var now = DateTimeOffset.UtcNow;
        return new Article
        {
            Slug = slug,
            Title = $"Pieza {slug}",
            Summary = "Resumen de prueba.",
            Status = status,
            CategoryId = categoryId,
            SeriesId = seriesId,
            AuthorUserId = Guid.NewGuid(),
            AuthorName = "Autoría de prueba",
            CreatedAt = now,
            UpdatedAt = now,
            PublishedAt = status == ArticleStatus.Published ? now : null,
        };
    }
}
