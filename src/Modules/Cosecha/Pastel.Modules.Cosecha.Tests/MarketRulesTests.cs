using Pastel.Modules.Cosecha.Domain;
using Pastel.Modules.Cosecha.Domain.Rules;
using Xunit;

namespace Pastel.Modules.Cosecha.Tests;

/// <summary>Reglas de Mercado que no pueden fallar: precio mínimo, guardas de envío, encaje y calendario de la secuencia (ficha §11).</summary>
public sealed class MarketRulesTests
{
    [Fact]
    public void The_minimum_price_follows_the_cost_model_and_is_never_assumed()
    {
        var full = new CostModel(950, 100, 125, 60, null, 6, 8, 3, 10);
        var result = Costing.Compute(full)!;

        Assert.Equal(1235m, result.BasePerKg);
        Assert.Equal(1313.83m, result.WithShrinkPerKg);
        Assert.Equal(1663.08m, result.MinPricePerKg);
        Assert.Null(Costing.Compute(full with { MarginPct = null }));
        Assert.Null(Costing.Compute(new CostModel()));
    }

    [Theory]
    [InlineData("ES", "maria.perez@frutas.es", false, "LegitimateInterest", "eu_personal")]
    [InlineData("DE", "einkauf@frutas.de", true, "None", "eu_basis")]
    [InlineData("CA", "buyer@fresh.ca", true, "LegitimateInterest", "ca_consent")]
    [InlineData("US", "buyer@fresh.com", true, "None", "basis")]
    public void Cold_email_is_blocked_where_the_law_or_the_basis_do_not_allow_it(string country, string email, bool role, string basis, string code)
    {
        var guards = OutreachGuards.Check(new RecipientState(country, MarketChannel.Email, email, role, Enum.Parse<ContactBasis>(basis), false), ReadySender);

        Assert.Contains(guards, g => g.Level == GuardLevel.Block && g.Code == code);
    }

    [Fact]
    public void Suppressed_contacts_cold_whatsapp_and_unauthenticated_domains_are_blocked()
    {
        var ok = new RecipientState("US", MarketChannel.Email, "buyer@fresh.com", true, ContactBasis.LegitimateInterest, false);

        Assert.DoesNotContain(OutreachGuards.Check(ok, ReadySender), g => g.Level == GuardLevel.Block);
        Assert.Contains(OutreachGuards.Check(ok with { Suppressed = true }, ReadySender), g => g.Code == "suppressed");
        Assert.Contains(OutreachGuards.Check(ok with { Channel = MarketChannel.WhatsApp }, ReadySender), g => g.Level == GuardLevel.Block && g.Code == "whatsapp");
        Assert.Contains(OutreachGuards.Check(ok, ReadySender with { Dkim = false }), g => g.Code == "auth");
        Assert.Contains(OutreachGuards.Check(ok, ReadySender with { OwnDomain = false }), g => g.Code == "own_domain");
        Assert.Contains(OutreachGuards.Check(ok, ReadySender with { BouncePct = 2.5m }), g => g.Code == "bounces");
        Assert.Contains(OutreachGuards.Check(ok, ReadySender with { ComplaintPct = 0.4m }), g => g.Code == "complaints");
    }

    [Fact]
    public void The_fit_score_is_explainable_and_rewards_the_current_rung()
    {
        var context = new ScoreContext(0, 200, [7, 8, 9, 10, 11], ["ficha"]);
        var local = new ScoreInput(LeadType.Fruteria, "CR", 80, [7, 8, 9, 10, 11], ["ficha"], LeadStage.Replied, false, [ContactBasis.Customer], true);
        var faraway = local with { Type = LeadType.Importer, Country = "DE", RequirementCodes = ["fito", "admisibilidad"], Stage = LeadStage.New, ChannelBases = [] };

        var near = LeadScore.Compute(local, context, new ScoreWeights());
        var far = LeadScore.Compute(faraway, context, new ScoreWeights());

        Assert.Equal(100, near.Total);
        Assert.Equal(6, near.Parts.Count);
        Assert.True(far.Total < near.Total);
        Assert.Equal(["fito", "admisibilidad"], far.MissingRequirements);
    }

    [Fact]
    public void Sequence_steps_skip_weekends_and_the_mailbox_warms_up()
    {
        var friday = new DateOnly(2026, 11, 27);

        Assert.Equal(new DateOnly(2026, 11, 30), SequencePlan.DueOn(friday, 1));
        Assert.Equal(new DateOnly(2026, 12, 1), SequencePlan.DueOn(friday, 4));
        Assert.Equal(10, SequencePlan.DailyCap(null, friday));
        Assert.Equal(20, SequencePlan.DailyCap(friday, new DateOnly(2026, 11, 30)));
        Assert.Equal(40, SequencePlan.DailyCap(friday, new DateOnly(2026, 12, 10)));
    }

    [Fact]
    public void Emails_are_validated_and_classified_without_inventing_data()
    {
        Assert.Equal("compras@frutas.cr", EmailCheck.Normalize(" Compras@Frutas.CR "));
        Assert.Null(EmailCheck.Normalize("sin-arroba.test"));
        Assert.True(EmailCheck.IsRole("compras@frutas.cr"));
        Assert.False(EmailCheck.IsRole("juan.perez@frutas.cr"));
        Assert.True(EmailCheck.IsFreeDomain("gmail.com"));
        Assert.Equal("frutas.cr", EmailCheck.DomainFromWebsite("https://www.frutas.cr/contacto"));
    }

    [Fact]
    public void The_qr_code_has_the_standard_structure()
    {
        var qr = QrCode.Encode("https://pastel.example/cosecha/oferta/" + new string('a', 43));

        Assert.Equal(17 + (4 * qr.Version), qr.Size);
        Assert.True(qr.IsDark(0, 0) && qr.IsDark(6, 6) && !qr.IsDark(1, 1) && qr.IsDark(2, 2));
        Assert.True(qr.IsDark(8, qr.Size - 8));
        for (var i = 8; i < qr.Size - 8; i++)
        {
            Assert.Equal(i % 2 == 0, qr.IsDark(i, 6));
        }
    }

    private static readonly SenderState ReadySender = new(true, true, true, true, true, 0, 0);
}
