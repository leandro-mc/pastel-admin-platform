using Pastel.Modules.Agora.Features.Public;
using Xunit;

namespace Pastel.Modules.Agora.Tests;

/// <summary>
/// Orden del inicio mezclado: estable para una misma semilla (las tandas no se mezclan entre sí), distinto con otra, lo nuevo arriba,
/// lo ya leído al final y las series en su orden.
/// </summary>
public sealed class FeedRankingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly Dictionary<Guid, DateTimeOffset> NoneSeen = [];
    private static readonly HashSet<Guid> NoneFollowed = [];

    private static FeedCandidate Piece(double daysAgo, Guid? category = null, Guid? series = null, int? order = null) =>
        new(Guid.CreateVersion7(), Now.AddDays(-daysAgo), category ?? Guid.CreateVersion7(), series, order);

    private static List<FeedCandidate> Many(int count) => Enumerable.Range(0, count).Select(i => Piece(i * 1.5)).ToList();

    [Fact]
    public void TheSameSeedGivesTheSameOrderAndAnotherSeedADifferentOne()
    {
        var pieces = Many(40);

        var first = FeedRanking.Order(pieces, 7, Now, NoneSeen, NoneFollowed);
        var again = FeedRanking.Order(pieces.AsEnumerable().Reverse().ToList(), 7, Now, NoneSeen, NoneFollowed);
        var other = FeedRanking.Order(pieces, 8, Now, NoneSeen, NoneFollowed);

        Assert.Equal(first, again);
        Assert.NotEqual(first, other);
        Assert.Equal(pieces.Count, first.Distinct().Count());
    }

    [Fact]
    public void WhatIsNewComesFirstButNotAlwaysInTheSameOrder()
    {
        var fresh = Enumerable.Range(0, 6).Select(i => Piece(i * 0.4)).ToList(); // últimas 72 h
        var older = Enumerable.Range(0, 20).Select(i => Piece(4 + i)).ToList();
        var pieces = fresh.Concat(older).ToList();

        var tops = new HashSet<Guid>();
        for (uint seed = 1; seed <= 20; seed++)
        {
            var order = FeedRanking.Order(pieces, seed, Now, NoneSeen, NoneFollowed);
            Assert.Equal(fresh.Select(p => p.Id).ToHashSet(), order.Take(fresh.Count).ToHashSet());
            tops.Add(order[0]);
        }

        Assert.True(tops.Count > 1, "con semillas distintas no siempre abre la misma pieza");
    }

    [Fact]
    public void WhatThePersonAlreadyReadGoesToTheEndAndOldReadsAreForgotten()
    {
        var pieces = Many(12);
        var readNow = pieces[0];
        var readLongAgo = pieces[1];
        var seen = new Dictionary<Guid, DateTimeOffset>
        {
            [readNow.Id] = Now.AddHours(-2),
            [readLongAgo.Id] = Now - FeedRanking.SeenWindow - TimeSpan.FromDays(1),
        };

        for (uint seed = 1; seed <= 10; seed++)
        {
            var order = FeedRanking.Order(pieces, seed, Now, seen, NoneFollowed);
            Assert.Equal(readNow.Id, order[^1]);
            Assert.Contains(readLongAgo.Id, order.Take(order.Count - 1));
        }
    }

    [Fact]
    public void ALongSeriesDoesNotOpenTheHomeWithTheSamePieceNorGoTogether()
    {
        // Como una importación: muchas partes de una serie publicadas a la vez, más algunas sueltas.
        var series = Guid.CreateVersion7();
        var parts = Enumerable.Range(1, 12).Select(i => Piece(0.5, series: series, order: i)).ToList();
        var pieces = parts.Concat(Enumerable.Range(0, 8).Select(i => Piece(0.5 + (i * 0.1)))).ToList();
        var inSeries = parts.Select(p => p.Id).ToHashSet();

        var openers = new HashSet<Guid>();
        for (uint seed = 1; seed <= 12; seed++)
        {
            var order = FeedRanking.Order(pieces, seed, Now, NoneSeen, NoneFollowed);
            openers.Add(order[0]);
            Assert.False(inSeries.Contains(order[0]) && inSeries.Contains(order[1]), "dos partes seguidas al abrir");
        }

        Assert.True(openers.Count >= 4, $"aperturas distintas: {openers.Count}");
    }

    [Fact]
    public void TwoPiecesOfTheSameTopicAreNotTogetherWhenThereIsAnother()
    {
        var topicA = Guid.CreateVersion7();
        var topicB = Guid.CreateVersion7();
        var pieces = Enumerable.Range(0, 10).Select(i => Piece(5 + i, category: i < 5 ? topicA : topicB)).ToList();

        var order = FeedRanking.Order(pieces, 3, Now, NoneSeen, NoneFollowed);
        var topicOf = pieces.ToDictionary(p => p.Id, p => p.CategoryId);
        var together = order.Zip(order.Skip(1)).Count(pair => topicOf[pair.First] == topicOf[pair.Second]);

        Assert.True(together <= 1, $"temas repetidos seguidos: {together}");
    }

    [Fact]
    public void TheRandomNumberStaysInsideZeroAndOne()
    {
        for (uint seed = 0; seed < 200; seed++)
        {
            var u = FeedRanking.UnitRandom(seed, Guid.CreateVersion7());
            Assert.InRange(u, double.Epsilon, 1 - double.Epsilon);
        }
    }

    [Fact]
    public void AMixedCursorRoundTripsAndRejectsTamperedText()
    {
        var cursor = new MixedCursor(4_000_000_000, new DateTimeOffset(2026, 12, 7, 15, 30, 12, TimeSpan.Zero), 20);

        Assert.True(MixedCursor.TryParse(cursor.ToString(), out var parsed));
        Assert.Equal(cursor, parsed);
        Assert.False(MixedCursor.TryParse("MS4wLnh5eg", out _)); // «1.0.xyz»
        Assert.False(MixedCursor.TryParse(new MixedCursor(1, Now, FeedEndpoint.MaxCandidates + 1).ToString(), out _));
    }
}
