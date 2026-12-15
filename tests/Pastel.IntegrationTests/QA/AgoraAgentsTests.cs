using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Agora.Agents;
using Pastel.Modules.Agora.Domain;
using Pastel.Modules.Agora.Persistence;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Servidor MCP de Ágora (<c>/mcp/agora</c>): niveles, permiso exacto por herramienta evaluado en vivo, aislamiento entre cuentas,
/// herramientas que pasan por los mismos manejadores y validaciones que la API web (mismos códigos de error) y revocación inmediata.
/// El flujo OAuth, los tokens y los límites generales los prueba <see cref="AgentsMcpTests"/> con Huella; aquí solo lo propio de Ágora.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AgoraAgentsTests : IClassFixture<IdentityApiFactory>, IDisposable
{
    private const string OwnerEmail = "test.owner@pastel.local";
    private const string OwnerPassword = "Local-Only-Test-Owner-2026!";
    private const string MemberEmail = "test.member@pastel.local";
    private const string MemberPassword = "Local-Only-Test-Member-2026!";

    private const string Access = "agora.access";
    private const string Manage = "agora.content.manage";
    private const string Review = "agora.content.review";
    private const string Import = "agora.content.import";
    private const string Delete = "agora.content.delete";

    private readonly AgentsKit _kit;

    public AgoraAgentsTests(IdentityApiFactory factory) => _kit = new AgentsKit(factory, "agora");

    public void Dispose() => _kit.Dispose();

    // ───────────── Niveles ─────────────

    [RequiresPostgresFact]
    public async Task Each_level_lists_only_its_tools_and_nothing_public_or_secret_is_exposed()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var expected = ToolsByScope();

        var read = await _kit.ConnectAsync(owner, "read");
        var readNames = await _kit.ToolNamesAsync(read.Token);
        Assert.Equal(expected[AgentScope.Read].Order(), readNames.Order());
        Assert.Contains("agora_list_articles", readNames);
        Assert.DoesNotContain("agora_create_article", readNames);
        Assert.DoesNotContain(readNames, n => n.Contains("_delete_", StringComparison.Ordinal));

        // Una herramienta de solo lectura se anuncia como tal al cliente.
        var listed = (await _kit.McpAsync(read.Token, "tools/list")).GetProperty("result").GetProperty("tools").EnumerateArray().ToList();
        Assert.All(listed, tool => Assert.True(tool.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean(), tool.GetProperty("name").GetString()));

        var write = await _kit.ConnectAsync(owner, "read", "write");
        var writeNames = await _kit.ToolNamesAsync(write.Token);
        Assert.Equal(expected[AgentScope.Read].Concat(expected[AgentScope.Write]).Order(), writeNames.Order());
        Assert.Contains("agora_publish_article", writeNames);
        foreach (var delete in expected[AgentScope.Delete])
        {
            Assert.DoesNotContain(delete, writeNames);
        }

        var all = await _kit.ConnectAsync(owner, "read", "write", "delete");
        var allNames = await _kit.ToolNamesAsync(all.Token);
        Assert.Equal(expected.Values.SelectMany(x => x).Order(), allNames.Order());
        Assert.Equal(5, expected[AgentScope.Delete].Count);
        Assert.Contains("agora_delete_article", expected[AgentScope.Delete]);

        // Nada anónimo, de secretos ni la marca de lectura de la persona.
        Assert.DoesNotContain(allNames, n => new[] { "_home", "_feed", "_seen", "_share", "_card", "secret", "password", "token" }.Any(part => n.Contains(part, StringComparison.Ordinal)));
        Assert.All(allNames, n => Assert.StartsWith("agora_", n, StringComparison.Ordinal));
    }

    [RequiresPostgresFact]
    public async Task A_delete_tool_called_by_name_with_only_the_write_level_does_nothing()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var grant = await _kit.ConnectAsync(owner, "read", "write");
        var created = await OkAsync(grant.Token, "agora_create_category", new { input = new { name = "Tema " + Suffix() } });
        var categoryId = created.GetProperty("id").GetString();

        var attempt = await _kit.McpAsync(grant.Token, "tools/call", new { name = "agora_delete_category", arguments = new { categoryId } });
        Assert.True(AgentsKit.IsFailure(attempt), attempt.ToString());
        var taxonomy = await OkAsync(grant.Token, "agora_get_taxonomy");
        Assert.Contains(taxonomy.GetProperty("categories").EnumerateArray(), c => c.GetProperty("id").GetString() == categoryId);

        // Con el nivel «eliminar» el mismo tema se elimina (y vuelve a leerse como inexistente).
        var withDelete = await _kit.ConnectAsync(owner, "read", "write", "delete");
        await OkAsync(withDelete.Token, "agora_delete_category", new { categoryId });
        var again = await FailsAsync(withDelete.Token, "agora_delete_category", new { categoryId }, "agora.category.not_found");
        Assert.False(string.IsNullOrWhiteSpace(again.GetProperty("message").GetString()));
    }

    // ───────────── La API web y las herramientas dicen lo mismo ─────────────

    [RequiresPostgresFact]
    public async Task Every_authenticated_route_has_exactly_one_tool_asking_for_the_same_permission()
    {
        _ = _kit.Factory.Server;
        var tools = AllTools();
        var byName = tools.ToDictionary(t => t.Name);
        var routes = RouteTable.ToDictionary(x => x.Key, x => x.Value);

        var actual = _kit.Factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/agora/", StringComparison.Ordinal) == true)
            .SelectMany(e =>
            {
                var methods = e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
                var path = e.RoutePattern.RawText!["/api/agora".Length..];
                var policy = e.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).FirstOrDefault(p => p is not null);
                return methods.Select(method => (Key: $"{method} {path}", Permission: policy?.Replace("permission:", string.Empty, StringComparison.Ordinal)));
            })
            .ToDictionary(x => x.Key, x => x.Permission);

        // Ninguna ruta nueva queda sin herramienta ni sin omisión explícita, y ninguna herramienta apunta a una ruta que ya no existe.
        Assert.Equal(routes.Keys.Order(), actual.Keys.Order());
        var mapped = routes.Values.Where(t => t is not null).ToList();
        Assert.Equal(mapped.Count, mapped.Distinct().Count());
        Assert.Equal(tools.Select(t => t.Name).Order(), mapped.Select(name => name!).Order());

        foreach (var (route, toolName) in routes)
        {
            if (toolName is null)
            {
                // Omitida: o es anónima o es la marca de lectura de la persona frente a la pantalla (no se expone).
                Assert.True(actual[route] is null || route.EndsWith("/seen", StringComparison.Ordinal), $"{route}: omitida con permiso.");
                continue;
            }

            Assert.True(byName.TryGetValue(toolName, out var tool), $"{route}: falta {toolName}.");
            Assert.Equal(actual[route], tool!.Agent.Permission);
        }
    }

    [RequiresPostgresFact]
    public async Task Invalid_input_is_rejected_with_the_same_code_and_fields_as_the_web()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var grant = await _kit.ConnectAsync(owner, "read", "write");
        var bad = new { title = "x", summary = "", contentType = "poema", sources = new[] { new { title = "", url = "javascript:alert(1)" } } };

        using var web = await QaSupport.SendAsync(owner, HttpMethod.Post, "/api/agora/editorial/articles", bad);
        var problem = await QaSupport.AssertProblemAsync(web, HttpStatusCode.BadRequest);
        var viaTool = await FailsAsync(grant.Token, "agora_create_article", new { input = bad }, problem.GetProperty("code").GetString()!);

        Assert.Equal("agora.article.invalid", problem.GetProperty("code").GetString());
        var webFields = problem.GetProperty("errors").EnumerateObject().Select(p => p.Name).Order().ToList();
        var toolFields = viaTool.GetProperty("fields").EnumerateObject().Select(p => p.Name).Order().ToList();
        Assert.Equal(webFields, toolFields);
        Assert.Contains("title", toolFields);
        Assert.Contains("sources[0].url", toolFields);
        // Sin detalles internos.
        Assert.DoesNotContain("   at ", viaTool.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("Npgsql", viaTool.GetRawText(), StringComparison.Ordinal);

        // Importar: el mismo resultado por elemento (sin tema el elemento se informa inválido y no frena al resto).
        var suffix = Suffix();
        var items = new object[]
        {
            new { title = $"Pieza importada {suffix}", summary = "Resumen.", contentType = "facts", body = "Cuerpo.", topic = $"Tema {suffix}", sources = Sources() },
            new { title = $"Sin tema {suffix}", summary = "Resumen.", contentType = "facts", body = "Cuerpo.", sources = Sources() },
        };
        using var webImport = await QaSupport.SendAsync(owner, HttpMethod.Post, "/api/agora/editorial/import", new { items, dryRun = true });
        var webJson = JsonDocument.Parse(await webImport.Content.ReadAsStringAsync()).RootElement;
        var toolJson = await OkAsync(grant.Token, "agora_import_articles", new { items, dryRun = true });
        foreach (var field in new[] { "imported", "invalid", "duplicates", "published" })
        {
            Assert.Equal(webJson.GetProperty(field).GetInt32(), toolJson.GetProperty(field).GetInt32());
        }

        Assert.Equal(1, toolJson.GetProperty("imported").GetInt32());
        Assert.Equal(1, toolJson.GetProperty("invalid").GetInt32());
        Assert.Equal("invalid", toolJson.GetProperty("items")[1].GetProperty("status").GetString());
        Assert.True(toolJson.GetProperty("items")[1].GetProperty("errors").TryGetProperty("topic", out _));
    }

    // ───────────── Permisos: el exacto de cada herramienta, en vivo ─────────────

    [RequiresPostgresFact]
    public async Task Each_tool_asks_for_exactly_its_own_permission_and_a_missing_one_never_reaches_the_handler()
    {
        var author = await CreateAccountAsync("autor", Access, Manage);
        var reviewer = await CreateAccountAsync("revisor", Access, Review);
        var importer = await CreateAccountAsync("importador", Access, Import);
        var reader = await CreateAccountAsync("lector", Access);

        var authorGrant = await ConnectAsync(author, "read", "write", "delete");
        var reviewerGrant = await ConnectAsync(reviewer, "read", "write");
        var importerGrant = await ConnectAsync(importer, "read", "write", "delete");
        var readerGrant = await ConnectAsync(reader, "read", "write");

        // Quien solo gestiona contenido no revisa ni importa.
        await FailsAsync(authorGrant.Token, "agora_get_review_queue", new { }, "agents.permission.missing");
        await FailsAsync(authorGrant.Token, "agora_verify_article", new { articleId = Guid.NewGuid(), scope = "Revisé las fuentes y las cifras." }, "agents.permission.missing");
        await FailsAsync(authorGrant.Token, "agora_import_articles", new { items = Array.Empty<object>() }, "agents.permission.missing");
        await FailsAsync(authorGrant.Token, "agora_list_research_briefs", new { }, "agents.permission.missing");
        await OkAsync(authorGrant.Token, "agora_list_articles", new { });

        // Quien solo revisa no gestiona ni lee el panel.
        await OkAsync(reviewerGrant.Token, "agora_get_review_queue", new { });
        await FailsAsync(reviewerGrant.Token, "agora_create_category", new { input = new { name = "No debe crearse " + Suffix() } }, "agents.permission.missing");
        await FailsAsync(reviewerGrant.Token, "agora_list_articles", new { }, "agents.permission.missing");
        await FailsAsync(reviewerGrant.Token, "agora_publish_article", new { articleId = Guid.NewGuid() }, "agents.permission.missing");

        // Quien solo importa: el permiso de la herramienta alcanza, pero el manejador de la web exige además gestionar para publicar.
        var one = new object[] { new { title = $"Importada {Suffix()}", summary = "Resumen.", contentType = "facts", body = "Cuerpo.", topic = "Tema de importación", sources = Sources() } };
        await OkAsync(importerGrant.Token, "agora_import_articles", new { items = one, dryRun = true });
        await FailsAsync(importerGrant.Token, "agora_import_articles", new { items = one, dryRun = true, publish = true }, "agora.import.publish_forbidden");
        var news = new object[] { new { headline = "Titular de prueba de noticias", outlet = "Ministerio", publishedOn = Today(), url = "https://www.mep.go.cr/noticias/prueba", contextNote = "Contexto escrito con palabras propias.", topic = "Educación" } };
        await FailsAsync(importerGrant.Token, "agora_import_news", new { items = news, dryRun = true }, "agora.news_import.manage_required");
        await FailsAsync(importerGrant.Token, "agora_create_news", new { input = new { headline = "x" } }, "agents.permission.missing");
        await OkAsync(importerGrant.Token, "agora_get_news_import_catalog", new { });

        // Una persona con acceso pero sin más permisos solo hace lo suyo.
        await FailsAsync(readerGrant.Token, "agora_create_category", new { input = new { name = "No debe crearse " + Suffix() } }, "agents.permission.missing");
        await FailsAsync(readerGrant.Token, "agora_list_articles", new { }, "agents.permission.missing");
        await FailsAsync(readerGrant.Token, "agora_save_article", new { slug = "no-existe-" + Suffix() }, "agora.article.not_found");
        await OkAsync(readerGrant.Token, "agora_list_saved_slugs", new { });
    }

    [RequiresPostgresFact]
    public async Task A_person_cannot_grant_a_level_their_permissions_do_not_allow()
    {
        var reviewer = await CreateAccountAsync("revisor", Access, Review);
        var author = await CreateAccountAsync("autor", Access, Manage);
        var importer = await CreateAccountAsync("importador", Access, Import);
        var eraser = await CreateAccountAsync("eliminador", Access, Delete);
        var noAccess = await CreateAccountAsync("sinacceso", Review);

        // «Eliminar» lo habilita gestionar contenido, importar o eliminar piezas; revisar o guardar no.
        using (var denied = await _kit.TryApproveAsync(await _kit.SessionAsync(reviewer.Email, reviewer.Password), ["read", "delete"]))
        {
            Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
        }

        foreach (var allowed in new[] { author, importer, eraser })
        {
            using var ok = await _kit.TryApproveAsync(await _kit.SessionAsync(allowed.Email, allowed.Password), ["read", "write", "delete"]);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        // Sin el acceso a Ágora no se conecta ningún agente, ni con permisos de revisión, ni siendo una cuenta común.
        using var noAccessApproval = await _kit.TryApproveAsync(await _kit.SessionAsync(noAccess.Email, noAccess.Password), ["read"]);
        Assert.Equal(HttpStatusCode.Forbidden, noAccessApproval.StatusCode);
        using var memberApproval = await _kit.TryApproveAsync(await _kit.SessionAsync(MemberEmail, MemberPassword), ["read"]);
        Assert.Equal(HttpStatusCode.Forbidden, memberApproval.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task Removing_a_permission_after_approval_denies_that_tool_on_the_next_call_and_only_that_one()
    {
        var author = await CreateAccountAsync("autor", Access, Manage);
        var grant = await ConnectAsync(author, "read", "write");
        await OkAsync(grant.Token, "agora_create_category", new { input = new { name = "Tema vivo " + Suffix() } });

        await RemovePermissionAsync(author, Manage);
        await FailsAsync(grant.Token, "agora_create_category", new { input = new { name = "Tema vivo " + Suffix() } }, "agents.permission.missing");
        await FailsAsync(grant.Token, "agora_list_articles", new { }, "agents.permission.missing");
        // Lo personal lo tiene toda cuenta con acceso: sigue funcionando.
        await OkAsync(grant.Token, "agora_list_saved_slugs", new { });

        // Sin el acceso a Ágora no queda nada, tampoco lo personal.
        await RemovePermissionAsync(author, Access);
        await FailsAsync(grant.Token, "agora_list_saved_slugs", new { }, "agents.permission.missing");
    }

    // ───────────── Aislamiento entre cuentas ─────────────

    [RequiresPostgresFact]
    public async Task Two_accounts_never_see_each_others_saved_followed_or_reactions()
    {
        var (slug, categorySlug) = await SeedPublishedAsync();
        var alice = await CreateAccountAsync("lectora-a", Access);
        var bruno = await CreateAccountAsync("lector-b", Access);
        var aliceGrant = await ConnectAsync(alice, "read", "write");
        var brunoGrant = await ConnectAsync(bruno, "read", "write");

        await OkAsync(aliceGrant.Token, "agora_save_article", new { slug });
        await OkAsync(aliceGrant.Token, "agora_follow_category", new { slug = categorySlug });
        await OkAsync(aliceGrant.Token, "agora_react_article", new { slug, kind = "helped" });
        await OkAsync(aliceGrant.Token, "agora_save_article", new { slug });

        var aliceSaved = await OkAsync(aliceGrant.Token, "agora_list_saved_slugs");
        Assert.Contains(aliceSaved.GetProperty("slugs").EnumerateArray(), s => s.GetString() == slug);
        Assert.Contains(slug, (await OkAsync(aliceGrant.Token, "agora_list_saved", new { })).GetRawText(), StringComparison.Ordinal);
        Assert.Contains(categorySlug, (await OkAsync(aliceGrant.Token, "agora_list_followed")).GetRawText(), StringComparison.Ordinal);
        var aliceView = await OkAsync(aliceGrant.Token, "agora_get_article_viewer", new { slug });
        Assert.True(aliceView.GetProperty("saved").GetBoolean());
        Assert.True(aliceView.GetProperty("followingCategory").GetBoolean());
        Assert.Equal(["helped"], aliceView.GetProperty("reactions").EnumerateArray().Select(x => x.GetString()));

        // Bruno no ve nada de Alicia y sus acciones no las tocan.
        Assert.DoesNotContain(slug, (await OkAsync(brunoGrant.Token, "agora_list_saved_slugs")).GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(slug, (await OkAsync(brunoGrant.Token, "agora_list_saved", new { })).GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(categorySlug, (await OkAsync(brunoGrant.Token, "agora_list_followed")).GetRawText(), StringComparison.Ordinal);
        var brunoView = await OkAsync(brunoGrant.Token, "agora_get_article_viewer", new { slug });
        Assert.False(brunoView.GetProperty("saved").GetBoolean());
        Assert.False(brunoView.GetProperty("followingCategory").GetBoolean());
        Assert.Empty(brunoView.GetProperty("reactions").EnumerateArray());

        await OkAsync(brunoGrant.Token, "agora_unsave_article", new { slug });
        await OkAsync(brunoGrant.Token, "agora_unfollow_category", new { slug = categorySlug });
        await OkAsync(brunoGrant.Token, "agora_remove_reaction", new { slug, kind = "helped" });
        var after = await OkAsync(aliceGrant.Token, "agora_get_article_viewer", new { slug });
        Assert.True(after.GetProperty("saved").GetBoolean());
        Assert.True(after.GetProperty("followingCategory").GetBoolean());
        Assert.Single(after.GetProperty("reactions").EnumerateArray());

        // Alicia sí puede deshacer lo suyo.
        await OkAsync(aliceGrant.Token, "agora_unsave_article", new { slug });
        Assert.False((await OkAsync(aliceGrant.Token, "agora_get_article_viewer", new { slug })).GetProperty("saved").GetBoolean());

        // Los datos personales inválidos se rechazan como en la web.
        await FailsAsync(aliceGrant.Token, "agora_react_article", new { slug, kind = "enojo" }, "agora.reaction.invalid");
        await FailsAsync(aliceGrant.Token, "agora_follow_category", new { slug = "no-existe-" + Suffix() }, "agora.category.not_found");
    }

    // ───────────── Cada área pasa por los manejadores reales ─────────────

    [RequiresPostgresFact]
    public async Task Topics_series_news_and_saved_instructions_follow_the_web_rules()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var grant = await _kit.ConnectAsync(owner, "read", "write", "delete");
        var suffix = Suffix();

        // Temas y series.
        await FailsAsync(grant.Token, "agora_create_category", new { input = new { name = "x" } }, "agora.taxonomy.invalid");
        var category = await OkAsync(grant.Token, "agora_create_category", new { input = new { name = $"Historia {suffix}", description = "Tema de prueba." } });
        await FailsAsync(grant.Token, "agora_create_category", new { input = new { name = $"Historia {suffix}" } }, "agora.taxonomy.name_taken");
        var series = await OkAsync(grant.Token, "agora_create_series", new { input = new { name = $"Serie {suffix}" } });
        var renamed = await OkAsync(grant.Token, "agora_update_category", new { categoryId = category.GetProperty("id").GetString(), input = new { name = $"Historia viva {suffix}", description = "Cambió." } });
        Assert.Equal(category.GetProperty("slug").GetString(), renamed.GetProperty("slug").GetString());
        await OkAsync(grant.Token, "agora_update_series", new { seriesId = series.GetProperty("id").GetString(), input = new { name = $"Serie viva {suffix}" } });
        var taxonomy = await OkAsync(grant.Token, "agora_get_taxonomy");
        Assert.Contains(taxonomy.GetProperty("series").EnumerateArray(), s => s.GetProperty("name").GetString() == $"Serie viva {suffix}");
        await OkAsync(grant.Token, "agora_delete_series", new { seriesId = series.GetProperty("id").GetString() });
        await OkAsync(grant.Token, "agora_delete_category", new { categoryId = category.GetProperty("id").GetString() });
        await FailsAsync(grant.Token, "agora_delete_series", new { seriesId = series.GetProperty("id").GetString() }, "agora.series.not_found");

        // Un tema con piezas no se elimina (la regla de la web).
        var used = await OkAsync(grant.Token, "agora_create_category", new { input = new { name = $"Con piezas {suffix}" } });
        await OkAsync(grant.Token, "agora_create_article", new { input = Article(used.GetProperty("id").GetString()!, suffix) });
        await FailsAsync(grant.Token, "agora_delete_category", new { categoryId = used.GetProperty("id").GetString() }, "agora.category.in_use");

        // Noticias enlazadas.
        var badNews = new { headline = "Corto", outlet = "M", publishedOn = Today(), url = "ftp://x", contextNote = "breve" };
        var invalid = await FailsAsync(grant.Token, "agora_create_news", new { input = badNews }, "agora.news.invalid");
        Assert.True(invalid.GetProperty("fields").TryGetProperty("url", out _));
        var news = await OkAsync(grant.Token, "agora_create_news", new
        {
            input = new { headline = $"Titular de actualidad {suffix}", outlet = "Medio de prueba", publishedOn = Today(), url = "https://example.org/noticia", contextNote = "Contexto escrito con palabras propias.", topic = "Economía" },
        });
        var newsId = news.GetProperty("id").GetString();
        await OkAsync(grant.Token, "agora_update_news", new
        {
            newsId,
            input = new { headline = $"Titular de actualidad {suffix}", outlet = "Medio de prueba", publishedOn = Today(), url = "https://example.org/noticia", contextNote = "Contexto actualizado con palabras propias.", topic = "Economía", isFeatured = true },
        });
        using (var publicNews = await _kit.Anonymous().GetAsync("/api/agora/news?pageSize=100"))
        {
            Assert.Contains($"Titular de actualidad {suffix}", await publicNews.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        await OkAsync(grant.Token, "agora_delete_news", new { newsId });
        await FailsAsync(grant.Token, "agora_delete_news", new { newsId }, "agora.news.not_found");

        // Instrucciones guardadas.
        await FailsAsync(grant.Token, "agora_create_research_brief", new { input = new { name = "x", topics = "tema" } }, "agora.research_brief.invalid");
        var brief = await OkAsync(grant.Token, "agora_create_research_brief", new { input = new { name = $"Sesión {suffix}", topics = "Historia de las instituciones", count = 3 } });
        await FailsAsync(grant.Token, "agora_create_research_brief", new { input = new { name = $"sesión {suffix}", topics = "Otra" } }, "agora.research_brief.name_taken");
        var briefId = brief.GetProperty("id").GetString();
        await OkAsync(grant.Token, "agora_update_research_brief", new { briefId, input = new { name = $"Sesión {suffix}", topics = "Historia política", count = 4 } });
        var briefNames = (await OkAsync(grant.Token, "agora_list_research_briefs", new { })).EnumerateArray().Select(item => item.GetProperty("name").GetString());
        Assert.Contains($"Sesión {suffix}", briefNames);
        await FailsAsync(grant.Token, "agora_list_research_briefs", new { kind = "otra" }, "agora.research_brief.invalid");
        await OkAsync(grant.Token, "agora_delete_research_brief", new { briefId });
        await FailsAsync(grant.Token, "agora_delete_research_brief", new { briefId }, "agora.research_brief.not_found");
        Assert.Contains("topics", (await OkAsync(grant.Token, "agora_get_import_catalog")).GetRawText(), StringComparison.Ordinal);
    }

    [RequiresPostgresFact]
    public async Task An_article_follows_the_editorial_rules_from_draft_to_publication_correction_and_archive()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var grant = await _kit.ConnectAsync(owner, "read", "write");
        var suffix = Suffix();
        var category = await OkAsync(grant.Token, "agora_create_category", new { input = new { name = $"Sociedad {suffix}" } });
        var categoryId = category.GetProperty("id").GetString()!;

        // Borrador con una sola fuente: no se puede publicar (mismas reglas que la web).
        var created = await OkAsync(grant.Token, "agora_create_article", new
        {
            input = Article(categoryId, suffix, sources: [new { title = "Fuente uno", url = "https://example.org/uno" }]),
        });
        var id = created.GetProperty("detail").GetProperty("card").GetProperty("id").GetString()!;
        var slug = created.GetProperty("detail").GetProperty("card").GetProperty("slug").GetString()!;
        Assert.Equal("draft", created.GetProperty("status").GetString());
        var notReady = await FailsAsync(grant.Token, "agora_publish_article", new { articleId = id }, "agora.article.not_ready");
        Assert.True(notReady.GetProperty("fields").TryGetProperty("sources", out _));
        using (var hidden = await _kit.Anonymous().GetAsync($"/api/agora/articles/{slug}"))
        {
            Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        }

        // Editar exige la versión que se leyó; con una vieja, conflicto.
        var read = await OkAsync(grant.Token, "agora_get_article", new { articleId = id });
        var version = read.GetProperty("version").GetInt64();
        await FailsAsync(grant.Token, "agora_update_article", new { articleId = id, input = Article(categoryId, suffix) }, "agora.article.invalid");
        var updated = await OkAsync(grant.Token, "agora_update_article", new { articleId = id, input = Article(categoryId, suffix, version: version) });
        Assert.NotEqual(version, updated.GetProperty("version").GetInt64());
        await FailsAsync(grant.Token, "agora_update_article", new { articleId = id, input = Article(categoryId, suffix, version: version) }, "agora.article.concurrency");

        // Publicada: la ve cualquiera, con el sello pendiente y el cuerpo saneado.
        var published = await OkAsync(grant.Token, "agora_publish_article", new { articleId = id });
        Assert.Equal("published", published.GetProperty("status").GetString());
        using (var visible = await _kit.Anonymous().GetAsync($"/api/agora/articles/{slug}"))
        {
            Assert.Equal(HttpStatusCode.OK, visible.StatusCode);
            var body = await visible.Content.ReadAsStringAsync();
            Assert.DoesNotContain("<script", body, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("pending", body, StringComparison.Ordinal);
        }

        // Correcciones visibles; «Hoy en 5 minutos» solo con publicadas.
        await FailsAsync(grant.Token, "agora_add_correction", new { articleId = id, text = "corta" }, "agora.correction.invalid");
        await OkAsync(grant.Token, "agora_add_correction", new { articleId = id, text = "Se corrigió la fecha del segundo párrafo." });
        using (var corrected = await _kit.Anonymous().GetAsync($"/api/agora/articles/{slug}"))
        {
            Assert.Contains("Se corrigió la fecha", await corrected.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        var draft = await OkAsync(grant.Token, "agora_create_article", new { input = Article(categoryId, "b" + suffix) });
        var draftId = draft.GetProperty("detail").GetProperty("card").GetProperty("id").GetString();
        await FailsAsync(grant.Token, "agora_set_daily_picks", new { articleIds = new[] { draftId } }, "agora.daily_pick.not_published");
        var picks = await OkAsync(grant.Token, "agora_set_daily_picks", new { articleIds = new[] { id } });
        Assert.Equal(id, picks[0].GetProperty("id").GetString());
        Assert.Equal(id, (await OkAsync(grant.Token, "agora_get_daily_picks"))[0].GetProperty("id").GetString());

        // Despublicar la saca de lo público y de «Hoy en 5 minutos»; archivada ya no se edita, solo se reubica.
        await OkAsync(grant.Token, "agora_unpublish_article", new { articleId = id });
        using (var gone = await _kit.Anonymous().GetAsync($"/api/agora/articles/{slug}"))
        {
            Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        }

        Assert.DoesNotContain((await OkAsync(grant.Token, "agora_get_daily_picks")).EnumerateArray(), x => x.GetProperty("id").GetString() == id);
        await OkAsync(grant.Token, "agora_publish_article", new { articleId = id });
        await OkAsync(grant.Token, "agora_archive_article", new { articleId = id });
        var archived = await OkAsync(grant.Token, "agora_get_article", new { articleId = id });
        Assert.Equal("archived", archived.GetProperty("status").GetString());
        await FailsAsync(grant.Token, "agora_update_article", new { articleId = id, input = Article(categoryId, suffix, version: archived.GetProperty("version").GetInt64()) }, "agora.article.invalid_state");
        var other = await OkAsync(grant.Token, "agora_create_category", new { input = new { name = $"Otro tema {suffix}" } });
        var placed = await OkAsync(grant.Token, "agora_place_archived_article", new
        {
            articleId = id,
            input = new { categoryId = other.GetProperty("id").GetString(), version = archived.GetProperty("version").GetInt64() },
        });
        Assert.Equal(other.GetProperty("id").GetString(), placed.GetProperty("categoryId").GetString());

        var listed = await OkAsync(grant.Token, "agora_list_articles", new { status = "archived", q = $"Pieza {suffix}" });
        Assert.Contains(listed.GetProperty("items").EnumerateArray(), x => x.GetProperty("card").GetProperty("id").GetString() == id);
    }

    [RequiresPostgresFact]
    public async Task Deleting_a_piece_by_tool_needs_its_own_permission_the_delete_level_and_follows_the_web_rules()
    {
        var manager = await CreateAccountAsync("gestor", Access, Manage);
        var admin = await CreateAccountAsync("administracion", Access, Manage, Delete);
        var managerGrant = await ConnectAsync(manager, "read", "write", "delete");
        var adminWrite = await ConnectAsync(admin, "read", "write");
        var adminGrant = await ConnectAsync(admin, "read", "write", "delete");

        var suffix = Suffix();
        var category = await OkAsync(adminGrant.Token, "agora_create_category", new { input = new { name = $"Eliminar {suffix}" } });
        var created = await OkAsync(adminGrant.Token, "agora_create_article", new { input = Article(category.GetProperty("id").GetString()!, suffix) });
        var id = created.GetProperty("detail").GetProperty("card").GetProperty("id").GetString()!;

        // Gestionar no basta: aun con el nivel «eliminar» concedido, la herramienta exige su propio permiso y no llega al manejador.
        await FailsAsync(managerGrant.Token, "agora_delete_article", new { articleId = id }, "agents.permission.missing");

        // Con solo el nivel «escribir», llamarla por su nombre no hace nada.
        var attempt = await _kit.McpAsync(adminWrite.Token, "tools/call", new { name = "agora_delete_article", arguments = new { articleId = id } });
        Assert.True(AgentsKit.IsFailure(attempt), attempt.ToString());
        Assert.Equal("draft", (await OkAsync(adminGrant.Token, "agora_get_article", new { articleId = id })).GetProperty("status").GetString());

        // Misma regla que la web: una publicada no se elimina; archivada sí, y repetirlo es 404.
        await OkAsync(adminGrant.Token, "agora_publish_article", new { articleId = id });
        await FailsAsync(adminGrant.Token, "agora_delete_article", new { articleId = id }, "agora.article.delete_published");
        await OkAsync(adminGrant.Token, "agora_archive_article", new { articleId = id });
        await OkAsync(adminGrant.Token, "agora_delete_article", new { articleId = id });
        await FailsAsync(adminGrant.Token, "agora_get_article", new { articleId = id }, "agora.article.not_found");
        await FailsAsync(adminGrant.Token, "agora_delete_article", new { articleId = id }, "agora.article.not_found");
    }

    [RequiresPostgresFact]
    public async Task Verification_keeps_the_separation_of_duties_and_the_alcance_requirement()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var author = await _kit.ConnectAsync(owner, "read", "write");
        var reviewerAccount = await CreateAccountAsync("revisor", Access, Review);
        var reviewer = await ConnectAsync(reviewerAccount, "read", "write");
        var suffix = Suffix();

        var category = await OkAsync(author.Token, "agora_create_category", new { input = new { name = $"Revisión {suffix}" } });
        var created = await OkAsync(author.Token, "agora_create_article", new { input = Article(category.GetProperty("id").GetString()!, suffix) });
        var id = created.GetProperty("detail").GetProperty("card").GetProperty("id").GetString()!;
        var slug = created.GetProperty("detail").GetProperty("card").GetProperty("slug").GetString()!;

        // Solo piezas publicadas.
        await FailsAsync(reviewer.Token, "agora_verify_article", new { articleId = id, scope = "Revisé todas las fuentes citadas." }, "agora.verification.not_published");
        await OkAsync(author.Token, "agora_publish_article", new { articleId = id });

        // Quien escribió la pieza no la verifica aunque su cuenta tenga el permiso de revisar (el Owner lo tiene).
        await FailsAsync(author.Token, "agora_verify_article", new { articleId = id, scope = "Revisé todas las fuentes citadas." }, "agora.verification.self");

        // El alcance es obligatorio; con él, la verificación queda con el nombre de la cuenta.
        await FailsAsync(reviewer.Token, "agora_verify_article", new { articleId = id, scope = "corto" }, "agora.verification.invalid");
        var verified = await OkAsync(reviewer.Token, "agora_verify_article", new { articleId = id, scope = "Revisé todas las fuentes citadas y las cifras.", note = "Sin observaciones." });
        Assert.True(verified.GetProperty("isCurrent").GetBoolean());
        await FailsAsync(reviewer.Token, "agora_verify_article", new { articleId = id, scope = "Revisé todas las fuentes citadas." }, "agora.verification.duplicate");
        using (var visible = await _kit.Anonymous().GetAsync($"/api/agora/articles/{slug}"))
        {
            Assert.Contains("\"state\":\"verified\"", await visible.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        var listed = await OkAsync(reviewer.Token, "agora_list_verifications", new { pageSize = 100 });
        Assert.Contains(listed.GetProperty("items").EnumerateArray(), x => x.GetProperty("articleSlug").GetString() == slug);
        Assert.True((await OkAsync(reviewer.Token, "agora_get_review_queue", new { })).TryGetProperty("items", out _));

        // Retirar exige una nota; después el sello vuelve a pendiente.
        var verificationId = verified.GetProperty("id").GetString();
        await FailsAsync(reviewer.Token, "agora_withdraw_verification", new { verificationId, note = "corta" }, "agora.verification.invalid");
        await OkAsync(reviewer.Token, "agora_withdraw_verification", new { verificationId, note = "Encontré una cifra sin respaldo." });
        await FailsAsync(reviewer.Token, "agora_withdraw_verification", new { verificationId, note = "Encontré una cifra sin respaldo." }, "agora.verification.already_withdrawn");
        using (var after = await _kit.Anonymous().GetAsync($"/api/agora/articles/{slug}"))
        {
            Assert.Contains("\"state\":\"pending\"", await after.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
    }

    [RequiresPostgresFact]
    public async Task Error_reports_travel_from_a_reader_to_the_editorial_inbox_and_close_once()
    {
        var (slug, _) = await SeedPublishedAsync();
        var reader = await ConnectAsync(await CreateAccountAsync("lectora", Access), "read", "write");
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var editor = await _kit.ConnectAsync(owner, "read", "write");

        await FailsAsync(reader.Token, "agora_report_article_error", new { slug, text = "corto" }, "agora.error_report.invalid");
        await FailsAsync(reader.Token, "agora_report_article_error", new { slug = "no-existe-" + Suffix(), text = "La fecha del primer párrafo no coincide." }, "agora.article.not_found");
        var text = $"La fecha del primer párrafo no coincide {Suffix()}.";
        var report = await OkAsync(reader.Token, "agora_report_article_error", new { slug, text });
        var reportId = report.GetProperty("id").GetString();

        // El aviso llega a la bandeja editorial, sin quién lo envió.
        var inbox = await OkAsync(editor.Token, "agora_list_error_reports", new { pageSize = 100 });
        var row = inbox.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("id").GetString() == reportId);
        Assert.Equal(text, row.GetProperty("text").GetString());
        Assert.DoesNotContain("reporter", row.GetRawText(), StringComparison.OrdinalIgnoreCase);

        await FailsAsync(editor.Token, "agora_resolve_error_report", new { reportId, outcome = "received" }, "agora.error_report.invalid");
        var closed = await OkAsync(editor.Token, "agora_resolve_error_report", new { reportId, outcome = "resolved", note = "Corregido." });
        Assert.Equal("resolved", closed.GetProperty("status").GetString());
        await FailsAsync(editor.Token, "agora_resolve_error_report", new { reportId, outcome = "dismissed" }, "agora.error_report.already_closed");
        Assert.DoesNotContain(reportId!, (await OkAsync(editor.Token, "agora_list_error_reports", new { pageSize = 100 })).GetRawText(), StringComparison.Ordinal);
    }

    [RequiresPostgresFact]
    public async Task Imports_create_drafts_skip_repeats_and_only_accept_the_news_sources_the_web_accepts()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var grant = await _kit.ConnectAsync(owner, "read", "write");
        var suffix = Suffix();

        // Piezas: borrador por defecto, repetidas omitidas.
        var items = new object[]
        {
            new { title = $"Investigación importada {suffix}", summary = "Resumen.", contentType = "analysis", body = "Cuerpo.", topic = $"Tema importado {suffix}", series = $"Serie importada {suffix}", sources = Sources() },
        };
        var first = await OkAsync(grant.Token, "agora_import_articles", new { items });
        Assert.Equal(1, first.GetProperty("imported").GetInt32());
        Assert.Equal(0, first.GetProperty("published").GetInt32());
        Assert.Equal("created", first.GetProperty("items")[0].GetProperty("status").GetString());
        var second = await OkAsync(grant.Token, "agora_import_articles", new { items });
        Assert.Equal(1, second.GetProperty("duplicates").GetInt32());
        var drafts = await OkAsync(grant.Token, "agora_list_articles", new { status = "draft", q = $"Investigación importada {suffix}" });
        Assert.Single(drafts.GetProperty("items").EnumerateArray());
        await FailsAsync(grant.Token, "agora_import_articles", new { items = Array.Empty<object>() }, "agora.import.invalid");
        await FailsAsync(grant.Token, "agora_import_articles", new { items = Enumerable.Range(0, 31).Select(i => new { title = "x" + i }).ToArray() }, "agora.import.invalid");

        // Noticias: solo fuentes oficiales o prensa autorizada; el servidor decide por el dominio y nunca descarga el enlace.
        var catalog = await OkAsync(grant.Token, "agora_get_news_import_catalog");
        Assert.Contains("nacion.com", catalog.GetProperty("pressHosts").EnumerateArray().Select(x => x.GetString()));
        object News(string url, int n = 0) => new { headline = $"Titular de prueba {n} {suffix}", outlet = "Fuente", publishedOn = Today(), url, contextNote = "Contexto escrito con palabras propias.", topic = "Economía" };
        var rejected = await OkAsync(grant.Token, "agora_import_news", new
        {
            items = new[] { News("https://blog.example.com/nota", 1), News("http://www.mep.go.cr/nota", 2), News("https://bccr.fi.cr.otro.com/nota", 3), News("https://10.0.0.1/nota", 4) },
            dryRun = true,
        });
        Assert.Equal(4, rejected.GetProperty("invalid").GetInt32());
        Assert.All(rejected.GetProperty("items").EnumerateArray(), item => Assert.True(item.GetProperty("errors").TryGetProperty("url", out _)));
        var accepted = await OkAsync(grant.Token, "agora_import_news", new { items = new[] { News("https://www.mep.go.cr/noticias/prueba") }, dryRun = true });
        Assert.Equal(1, accepted.GetProperty("imported").GetInt32());
        Assert.Equal("official", accepted.GetProperty("items")[0].GetProperty("sourceKind").GetString());

        // Igual que en la web: un enlace con usuario y contraseña se limpia antes de guardarse, así que las credenciales nunca se conservan.
        var withCredentials = await OkAsync(grant.Token, "agora_import_news", new { items = new[] { News("https://usuario:clave@www.mep.go.cr/nota", 6) }, dryRun = true });
        Assert.DoesNotContain("clave", withCredentials.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(suffix, (await _kit.Anonymous().GetStringAsync("/api/agora/news?pageSize=100")), StringComparison.Ordinal);
    }

    // ───────────── Límites y revocación ─────────────

    [RequiresPostgresFact]
    public async Task Bulk_imports_count_as_heavy_calls_and_stop_after_the_limit()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var grant = await _kit.ConnectAsync(owner, "read", "write");
        var empty = new { items = Array.Empty<object>(), dryRun = true };

        for (var i = 0; i < 10; i++)
        {
            await FailsAsync(grant.Token, "agora_import_news", empty, "agora.news_import.invalid");
        }

        await FailsAsync(grant.Token, "agora_import_news", empty, "agents.rate_limited");
        // Las demás herramientas de la concesión siguen funcionando: el límite de las pesadas es aparte.
        await OkAsync(grant.Token, "agora_get_taxonomy");
    }

    [RequiresPostgresFact]
    public async Task Lowering_the_level_or_revoking_the_grant_takes_effect_on_the_next_call()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var grant = await _kit.ConnectAsync(owner, "read", "write");
        await OkAsync(grant.Token, "agora_create_category", new { input = new { name = "Tema nivel " + Suffix() } });

        using var lower = await _kit.SetScopesAsync(owner, grant.GrantId, "read");
        Assert.Equal(HttpStatusCode.OK, lower.StatusCode);
        Assert.DoesNotContain("agora_create_category", await _kit.ToolNamesAsync(grant.Token));
        var attempt = await _kit.McpAsync(grant.Token, "tools/call", new { name = "agora_create_category", arguments = new { input = new { name = "Tema que no debe existir " + Suffix() } } });
        Assert.True(AgentsKit.IsFailure(attempt), attempt.ToString());
        await OkAsync(grant.Token, "agora_get_taxonomy");

        using var revoke = await _kit.RevokeGrantAsync(owner, grant.GrantId);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        using var after = await _kit.PostMcpAsync(grant.Token, "tools/call", new { name = "agora_get_taxonomy", arguments = new { } });
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    // ───────────── Ayudas ─────────────

    private static readonly (string Route, string? Tool)[] Routes =
    [
        // Personal (agora.saved.manage)
        ("GET /me/saved", "agora_list_saved"),
        ("GET /me/saved/slugs", "agora_list_saved_slugs"),
        ("GET /me/followed", "agora_list_followed"),
        ("GET /articles/{slug}/viewer", "agora_get_article_viewer"),
        ("PUT /articles/{slug}/saved", "agora_save_article"),
        ("DELETE /articles/{slug}/saved", "agora_unsave_article"),
        ("PUT /articles/{slug}/seen", null),
        ("PUT /categories/{slug}/follow", "agora_follow_category"),
        ("DELETE /categories/{slug}/follow", "agora_unfollow_category"),
        ("PUT /articles/{slug}/reactions/{kind}", "agora_react_article"),
        ("DELETE /articles/{slug}/reactions/{kind}", "agora_remove_reaction"),
        ("POST /articles/{slug}/error-reports", "agora_report_article_error"),
        // Panel (agora.content.manage)
        ("GET /editorial/articles", "agora_list_articles"),
        ("GET /editorial/articles/{id:guid}", "agora_get_article"),
        ("POST /editorial/articles", "agora_create_article"),
        ("PUT /editorial/articles/{id:guid}", "agora_update_article"),
        ("PUT /editorial/articles/{id:guid}/placement", "agora_place_archived_article"),
        ("POST /editorial/articles/{id:guid}/publish", "agora_publish_article"),
        ("POST /editorial/articles/{id:guid}/unpublish", "agora_unpublish_article"),
        ("POST /editorial/articles/{id:guid}/archive", "agora_archive_article"),
        ("POST /editorial/articles/{id:guid}/corrections", "agora_add_correction"),
        ("GET /editorial/daily-picks", "agora_get_daily_picks"),
        ("PUT /editorial/daily-picks", "agora_set_daily_picks"),
        ("GET /editorial/taxonomy", "agora_get_taxonomy"),
        ("POST /editorial/categories", "agora_create_category"),
        ("PUT /editorial/categories/{id:guid}", "agora_update_category"),
        ("DELETE /editorial/articles/{id:guid}", "agora_delete_article"),
        ("DELETE /editorial/categories/{id:guid}", "agora_delete_category"),
        ("POST /editorial/series", "agora_create_series"),
        ("PUT /editorial/series/{id:guid}", "agora_update_series"),
        ("DELETE /editorial/series/{id:guid}", "agora_delete_series"),
        ("POST /editorial/news", "agora_create_news"),
        ("PUT /editorial/news/{id:guid}", "agora_update_news"),
        ("DELETE /editorial/news/{id:guid}", "agora_delete_news"),
        ("GET /editorial/error-reports", "agora_list_error_reports"),
        ("POST /editorial/error-reports/{id:guid}/resolve", "agora_resolve_error_report"),
        // Revisión (agora.content.review)
        ("GET /editorial/review", "agora_get_review_queue"),
        ("GET /editorial/review/verifications", "agora_list_verifications"),
        ("POST /editorial/articles/{id:guid}/verify", "agora_verify_article"),
        ("POST /editorial/verifications/{id:guid}/withdraw", "agora_withdraw_verification"),
        // Importación (agora.content.import)
        ("POST /editorial/import", "agora_import_articles"),
        ("GET /editorial/import/catalog", "agora_get_import_catalog"),
        ("GET /editorial/research-briefs", "agora_list_research_briefs"),
        ("POST /editorial/research-briefs", "agora_create_research_brief"),
        ("PUT /editorial/research-briefs/{id:guid}", "agora_update_research_brief"),
        ("DELETE /editorial/research-briefs/{id:guid}", "agora_delete_research_brief"),
        ("POST /editorial/news/import", "agora_import_news"),
        ("GET /editorial/news/import/catalog", "agora_get_news_import_catalog"),
        // Anónimas: no son para agentes.
        ("GET /home", null),
        ("GET /taxonomy", null),
        ("GET /articles", null),
        ("GET /articles/{slug}", null),
        ("GET /feed", null),
        ("GET /news", null),
        ("GET /share/{slug}", null),
        ("GET /share/{slug}/card.png", null),
    ];

    private static IEnumerable<KeyValuePair<string, string?>> RouteTable => Routes.Select(x => KeyValuePair.Create(x.Route, x.Tool));

    private sealed record Tool(string Name, string Scope, AgentToolAttribute Agent);

    private static List<Tool> AllTools() => typeof(AgoraTools).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null)
        .Select(m =>
        {
            var agent = m.GetCustomAttributes<AgentToolAttribute>(inherit: true).Single();
            return new Tool(m.GetCustomAttribute<McpServerToolAttribute>()!.Name!, agent.Scope, agent);
        })
        .ToList();

    private static Dictionary<string, List<string>> ToolsByScope() =>
        AllTools().GroupBy(t => t.Scope).ToDictionary(g => g.Key, g => g.Select(t => t.Name).ToList());

    private static string Suffix() => Guid.NewGuid().ToString("N")[..8];

    private static string Today() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-6)).ToString("yyyy-MM-dd");

    private static object[] Sources() =>
    [
        new { title = "Fuente uno", url = "https://example.org/uno", kind = "official" },
        new { title = "Fuente dos", url = "https://example.org/dos", kind = "document" },
    ];

    /// <summary>Una pieza válida y publicable (dos fuentes y cuerpo). El cuerpo trae un script para comprobar que se sanea.</summary>
    private static object Article(string categoryId, string suffix, object[]? sources = null, long? version = null) => new
    {
        title = $"Pieza {suffix}",
        summary = "En 1948 Costa Rica decidió disolver su ejército.",
        contentType = "facts",
        body = "Un texto con **negrita** y <script>alert(1)</script>.",
        categoryId,
        tags = new[] { "historia", "1948" },
        sources = sources ?? Sources(),
        version,
    };

    private async Task<JsonElement> OkAsync(string token, string tool, object? arguments = null)
    {
        var outcome = await _kit.CallAsync(token, tool, arguments);
        Assert.False(outcome.IsError, $"{tool}: {outcome.Text}");
        return JsonDocument.Parse(outcome.Text).RootElement.Clone();
    }

    /// <summary>La herramienta falla con el código dado; devuelve el <c>error</c> (code, message y fields).</summary>
    private async Task<JsonElement> FailsAsync(string token, string tool, object? arguments, string code)
    {
        var outcome = await _kit.CallAsync(token, tool, arguments);
        Assert.True(outcome.IsError, $"{tool} debía fallar con {code} y respondió: {outcome.Text}");
        var error = JsonDocument.Parse(outcome.Text).RootElement.GetProperty("error").Clone();
        Assert.Equal(code, error.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("message").GetString()));
        return error;
    }

    private async Task<AgentsKit.Connected> ConnectAsync(Account account, params string[] scopes) =>
        await _kit.ConnectAsync(await _kit.SessionAsync(account.Email, account.Password), scopes);

    private sealed record Account(string Email, string Password, Guid RoleId);

    /// <summary>Cuenta nueva con un rol que tiene exactamente estos permisos (más lo que toda cuenta tiene).</summary>
    private async Task<Account> CreateAccountAsync(string label, params string[] permissions)
    {
        _ = _kit.Factory.Server;
        using var scope = _kit.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>();
        var suffix = Suffix();
        var roleName = $"QA agentes {label} {suffix}";
        var role = new AppRole
        {
            Name = roleName,
            NormalizedName = roleName.ToUpperInvariant(),
            Description = "Rol de prueba de los agentes de Ágora",
            IsSystemRole = false,
        };
        db.Roles.Add(role);
        var permissionIds = await db.Permissions.Where(p => permissions.Contains(p.Code)).Select(p => p.Id).ToListAsync();
        Assert.Equal(permissions.Length, permissionIds.Count);
        foreach (var permissionId in permissionIds)
        {
            db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permissionId });
        }

        var email = $"qa.agora.{label}.{suffix}@pastel.test";
        var password = $"Qa-Agora-{suffix}-Passphrase-2026!";
        var now = DateTimeOffset.UtcNow;
        var user = new AppUser
        {
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = $"QA Ágora {label}",
            IsActive = true,
            MustChangePassword = false,
            CreatedAt = now,
            UpdatedAt = now,
        };
        user.PasswordHash = hasher.HashPassword(user, password);
        db.Users.Add(user);
        db.UserRoles.Add(new UserRole { User = user, RoleId = role.Id });
        await db.SaveChangesAsync();
        return new Account(email, password, role.Id);
    }

    private async Task RemovePermissionAsync(Account account, string code)
    {
        using var scope = _kit.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var removed = await db.RolePermissions.Where(x => x.RoleId == account.RoleId && x.Permission.Code == code).ExecuteDeleteAsync();
        Assert.Equal(1, removed);
    }

    /// <summary>Una pieza publicada y su tema, sembrados directo en la base (lo que ve cualquier lector).</summary>
    private async Task<(string Slug, string CategorySlug)> SeedPublishedAsync()
    {
        _ = _kit.Factory.Server;
        using var scope = _kit.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AgoraDbContext>();
        var suffix = Suffix();
        var category = new Category { Slug = $"prueba-agentes-{suffix}", Name = $"Prueba agentes {suffix}" };
        db.Categories.Add(category);
        var now = DateTimeOffset.UtcNow;
        db.Articles.Add(new Article
        {
            Slug = $"publicada-agentes-{suffix}",
            Title = $"Pieza publicada {suffix}",
            Summary = "Resumen de prueba.",
            Status = ArticleStatus.Published,
            CategoryId = category.Id,
            AuthorUserId = Guid.NewGuid(),
            AuthorName = "Autoría de prueba",
            CreatedAt = now,
            UpdatedAt = now,
            PublishedAt = now,
        });
        await db.SaveChangesAsync();
        return ($"publicada-agentes-{suffix}", category.Slug);
    }
}
