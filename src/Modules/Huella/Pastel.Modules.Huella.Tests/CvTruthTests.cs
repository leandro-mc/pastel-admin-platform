using Pastel.Modules.Huella.Cv;
using Xunit;

namespace Pastel.Modules.Huella.Tests;

public sealed class CvTruthTests
{
    // Regla de negocio crítica: un CV no puede afirmar lo que el banco no respalda (cifras, fuentes, frases prohibidas).
    [Fact]
    public void GuardianRejectsWhatTheBankDoesNotSupport()
    {
        var bank = SampleBank.Create();
        var limits = CvLimits.For("mid", "letter");
        var source = bank.AllAchievements().First(a => a.LongText.Contains("140", StringComparison.Ordinal));

        Assert.Null(CvGuardian.ValidateBullet(source.LongText, [source.Id], bank, limits));
        Assert.NotNull(CvGuardian.ValidateBullet("Automaticé 500 pruebas con Playwright.", [source.Id], bank, limits));
        Assert.NotNull(CvGuardian.ValidateBullet("Automaticé 140 pruebas con Playwright.", [], bank, limits));
        Assert.NotNull(CvGuardian.ValidateBullet("Automaticé 140 pruebas con Playwright.", [Guid.NewGuid()], bank, limits));
        Assert.NotNull(CvGuardian.ValidateBullet("Automaticé 140 pruebas con sinergia.", [source.Id], bank, limits));
    }

    // Frases prohibidas: las siglas cortas se comparan como palabra completa; las demás admiten plurales.
    [Theory]
    [InlineData("migre el sistema sig", "sig", true)]
    [InlineData("el paso siguiente y consiguiente", "sig", false)]
    [InlineData("equipos proactivos", "proactivo", true)]
    [InlineData("fui responsable del modulo", "responsable de", true)]
    [InlineData("corresponsable de", "responsable de", false)]
    public void BannedPhrasesMatchFromWordStart(string text, string phrase, bool expected) =>
        Assert.Equal(expected, CvGuardian.ContainsPhrase(text, phrase));

    // Reglas del cv-spec: el CV generado cabe en su cupo y cumple todas las comprobaciones, en cada nivel y papel.
    [Fact]
    public void GeneratedCvFitsItsBudgetAndPassesEveryCheck()
    {
        var bank = SampleBank.Create();
        foreach (var (level, paper) in new[] { ("junior", "letter"), ("mid", "letter"), ("senior", "a4") })
        {
            var limits = CvLimits.For(level, paper);
            var analysis = OfferAnalyzer.Analyze("Buscamos QA con Playwright, k6 y GitHub Actions.", isFocus: false, bank);
            var document = CvComposer.Compose(bank, new CvRequestOptions(level, paper, "es"), analysis, limits);
            CvLayout.Fit(document, limits);

            var failed = CvGuardian.Checks(document, bank, limits, "es").Where(c => !c.Passed).Select(c => c.Label).ToList();
            Assert.Empty(failed);
            Assert.True(CvLayout.Total(document, limits) <= limits.CapacityLu);
            Assert.NotEmpty(document.AllBullets());
        }
    }

    // Presentación del CV: un proyecto muestra sus tecnologías principales (no 20) y una formación no repite institución ni fechas.
    [Fact]
    public void CvShowsShortStackAndNoRepeatedEducationDetail()
    {
        var stack = "Kotlin 1.9, Spring Boot 3.5, Spring Security con JWT, Spring AI (OpenAI), PostgreSQL 16, Flyway, Docker/Railway, Testcontainers, Next.js 16, React 19";

        var shortStack = CvComposer.ShortStack(stack);

        Assert.True(shortStack.Length <= 90);
        Assert.StartsWith("Kotlin 1.9, Spring Boot 3.5", shortStack, StringComparison.Ordinal);
        Assert.DoesNotContain("React", shortStack, StringComparison.Ordinal);
        Assert.True(CvComposer.RepeatsEducation("Universidad Nacional, 2022-2026", "Universidad Nacional", "2022 - 2026"));
        Assert.True(CvComposer.RepeatsEducation("Promedio 9,2 (2022)", "UNA", "2022 - 2026"));
        Assert.False(CvComposer.RepeatsEducation("Graduado con honores", "Universidad Nacional", "2022 - 2026"));
    }
}
