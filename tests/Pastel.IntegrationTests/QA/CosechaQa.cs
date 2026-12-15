using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Xunit;
using static Pastel.IntegrationTests.QA.QaSupport;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Ayudas de las pruebas de Cosecha por HTTP y por MCP: cuentas con exactamente los permisos de la prueba (excepciones individuales,
/// así no dependen de qué roles existan en la base) y datos mínimos creados por la API como lo haría el gestor.
/// </summary>
internal static class CosechaQa
{
    public static readonly string[] ManagerPermissions =
    [
        "cosecha.access",
        "cosecha.catalog.read", "cosecha.catalog.manage",
        "cosecha.producers.read", "cosecha.producers.manage",
        "cosecha.buyers.read", "cosecha.buyers.manage",
        "cosecha.orders.read", "cosecha.orders.manage",
        "cosecha.shipments.read", "cosecha.shipments.manage",
        "cosecha.settlements.read", "cosecha.settlements.manage",
        "cosecha.reports.read",
    ];

    /// <summary>La gestión completa de Cosecha más Mercado (lo que tiene un gestor con el rol de Mercado).</summary>
    public static readonly string[] AllPermissions = [.. ManagerPermissions, "cosecha.market.read", "cosecha.market.manage"];

    public static readonly string[] BuyerPermissions = ["cosecha.access", "cosecha.orders.read.own"];

    public static readonly string[] CommercialPermissions = ["cosecha.access", "cosecha.market.read", "cosecha.market.manage"];

    public sealed record Seed(Guid SeasonId, Guid ProducerId, Guid OrderAId, Guid OrderBId);

    /// <summary>Datos mínimos creados por la API como lo haría el gestor: producto, temporada, un productor con capacidad y dos compradores con un pedido confirmado cada uno.</summary>
    public static async Task<Seed> SeedAsync(HttpClient manager, Guid buyerAUserId, Guid buyerBUserId)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var product = await CreateAsync(manager, "/api/cosecha/products", new { name = $"Rambután {suffix}" });
        var productId = product.GetProperty("id").GetGuid();
        var season = await CreateAsync(
            manager,
            "/api/cosecha/seasons",
            new { name = $"Temporada {suffix}", productId, startsOn = "2026-07-01", endsOn = "2026-12-31", defaultProducerPricePerKg = 650m });
        var seasonId = season.GetProperty("id").GetGuid();
        var producer = await CreateAsync(
            manager,
            "/api/cosecha/producers",
            new { name = $"Productor {suffix}", phones = new[] { new { phone = "88881234", isPrimary = true } } });
        var producerId = producer.GetProperty("id").GetGuid();
        using (var capacity = await SendAsync(manager, HttpMethod.Put, $"/api/cosecha/producers/{producerId}/capacities/{seasonId}", new { estimatedCapacityKg = 100m }))
        {
            Assert.Equal(HttpStatusCode.OK, capacity.StatusCode);
        }

        var orderA = await CreateOrderAsync(manager, $"Comprador A {suffix}", buyerAUserId, seasonId, productId);
        var orderB = await CreateOrderAsync(manager, $"Comprador B {suffix}", buyerBUserId, seasonId, productId);
        return new Seed(seasonId, producerId, orderA, orderB);
    }

    public static async Task<Guid> CreateOrderAsync(HttpClient manager, string buyerName, Guid userId, Guid seasonId, Guid productId)
    {
        var buyer = await CreateAsync(
            manager,
            "/api/cosecha/buyers",
            new { name = buyerName, userId, contacts = new[] { new { name = "Ana", phone = "88885678", isPrimary = true } } });
        var order = await CreateAsync(
            manager,
            "/api/cosecha/orders",
            new
            {
                buyerId = buyer.GetProperty("id").GetGuid(),
                seasonId,
                requiredOn = "2026-11-20",
                confirm = true,
                lines = new[] { new { productId, kilograms = 100m, pricePerKg = 900m } },
            });
        return order.GetProperty("summary").GetProperty("id").GetGuid();
    }

    public static async Task<JsonElement> CreateAsync(HttpClient client, string path, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, path, body);
        return await ReadJsonAsync(response, HttpStatusCode.Created);
    }

    public static async Task<JsonElement> GetJsonAsync(HttpClient client, string path)
    {
        using var response = await SendAsync(client, HttpMethod.Get, path);
        return await ReadJsonAsync(response, HttpStatusCode.OK);
    }

    public static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Se esperaba {(int)expected} y se obtuvo {(int)response.StatusCode}: {body}");
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }

    /// <summary>
    /// <paramref name="timeZoneId"/> es la zona de «Mi cuenta» (nulo = la predeterminada); se guarda tal cual, así una prueba puede
    /// dejar un valor que la API de Mi cuenta no aceptaría.
    /// </summary>
    public static async Task<(Guid Id, string Email, string Password)> CreateAccountAsync(IServiceProvider services, string[] permissionCodes, string? timeZoneId = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"qa.cosecha.{suffix}@pastel.test";
        var password = $"Qa-Cosecha-{suffix}-Passphrase-2026!";
        var now = DateTimeOffset.UtcNow;
        var memberRoleId = await db.Roles.Where(role => role.NormalizedName == "MEMBER").Select(role => role.Id).SingleAsync();
        var permissions = await db.Permissions.Where(permission => permissionCodes.Contains(permission.Code)).ToListAsync();
        Assert.Equal(permissionCodes.Length, permissions.Count);

        var user = new AppUser
        {
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = "QA Cosecha",
            TimeZoneId = timeZoneId,
            IsActive = true,
            MustChangePassword = false,
            CreatedAt = now,
            UpdatedAt = now,
        };
        user.PasswordHash = hasher.HashPassword(user, password);
        db.Users.Add(user);
        db.UserRoles.Add(new UserRole { User = user, RoleId = memberRoleId });
        foreach (var permission in permissions)
        {
            db.UserPermissionOverrides.Add(new UserPermissionOverride { User = user, PermissionId = permission.Id, Effect = PermissionEffect.Grant });
        }

        await db.SaveChangesAsync();
        return (user.Id, email, password);
    }
}
