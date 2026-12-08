using Pastel.Modules.Huella.Cv;
using Xunit;

namespace Pastel.Modules.Huella.Tests;

public sealed class CvLintTests
{
    // Un perfil truncado dejaba «…precisos y.»: el lint lo detecta y el recorte ahora corta en la última oración completa.
    [Fact]
    public void CutSentencesAreDetectedAndLongTextIsTrimmedOnASentence()
    {
        Assert.NotNull(CvLint.SentenceProblem("Destaco por levantar requerimientos precisos y."));
        Assert.NotNull(CvLint.SentenceProblem("Experienced in testing with. Strong background."));
        Assert.NotNull(CvLint.SentenceProblem("Soporte técnico a usuarios finales"));
        Assert.Null(CvLint.SentenceProblem("Desarrollé una plataforma con Java, Kotlin y React."));
        Assert.NotNull(CvLint.SentenceProblem("Configuré equipos de cómputo y", requireClosing: false));
        Assert.Null(CvLint.SentenceProblem("Eliminé las constancias que el personal redactaba una por una."));
        Assert.Equal("Lenguajes", CvPolish.SkillLabel("Lenguajes de programación"));

        var text = "Ingeniero en Sistemas con cerca de 2 años de experiencia. Destaco por levantar requerimientos precisos y documentarlos.";
        Assert.Equal("Ingeniero en Sistemas con cerca de 2 años de experiencia.", CvLint.TrimToSentence(text, 100));
        Assert.DoesNotContain(" y.", CvLint.TrimToSentence("Experiencia en soporte técnico, inventario y atención de usuarios y redes internas", 50));
    }

    // Decisión del propietario: las frases prohibidas no distinguen mayúsculas ni tildes y cubren variantes con otros conectores.
    [Fact]
    public void BannedPhrasesMatchVariants()
    {
        var phrase = TermMatcher.Fold("administración de sistemas y redes");
        Assert.True(CvGuardian.ContainsPhrase(TermMatcher.Fold("Técnico | Administración de Sistemas, Redes y Soporte"), phrase));
        Assert.True(CvGuardian.ContainsPhrase(TermMatcher.Fold("Especialista de Soporte Técnico"), TermMatcher.Fold("Especialista")));
        Assert.False(CvGuardian.ContainsPhrase(TermMatcher.Fold("Soporte de sistemas web"), phrase));
    }

    // Trazabilidad: un tema que la oferta empuja (respaldos, redes) no se afirma si los hechos citados no lo nombran.
    [Fact]
    public void ClaimsWithoutSupportInTheBankAreFlagged()
    {
        var sources = TermMatcher.Fold("Brindé soporte técnico a usuarios, configuré equipos e inventario de activos.");
        Assert.Equal("respaldos", CvSupport.Unsupported("Administré los respaldos y la seguridad de la información.", sources));
        Assert.Equal("conectividad", CvSupport.Unsupported("Atendí incidencias de conectividad y redes.", sources));
        Assert.Null(CvSupport.Unsupported("Configuré equipos y llevé el inventario de activos.", sources));
        Assert.Equal("networks", CvSupport.Unsupported("Supported users and networks.", sources));
        Assert.Null(CvSupport.Unsupported("Atendí incidencias de red.", TermMatcher.Fold("Configuré la red del laboratorio.")));
        // En inglés vale igual: tickets o SLA que los hechos citados no nombran no se afirman.
        Assert.Equal("tickets", CvSupport.Unsupported("Resolved support tickets for end users.", sources));
        Assert.Equal("sla", CvSupport.Unsupported("Improved SLA adherence across the team.", sources));
    }

    // Un CV en inglés salía con viñetas y habilidades copiadas del banco en español: el lint las marca y se traducen.
    [Fact]
    public void TextInTheOtherLanguageIsDetected()
    {
        Assert.True(CvTranslate.IsOtherLanguage("Desarrollé una plataforma para la gestión de inventario con Java", "en"));
        Assert.True(CvTranslate.IsOtherLanguage("Bases de datos", "en"));
        Assert.True(CvTranslate.IsOtherLanguage("Lenguajes de programación", "en"));
        Assert.False(CvTranslate.IsOtherLanguage("Developed an inventory platform with Java and React", "en"));
        Assert.False(CvTranslate.IsOtherLanguage("PostgreSQL", "en"));
        Assert.False(CvTranslate.IsOtherLanguage("Java, Kotlin, React", "es"));
        Assert.True(CvTranslate.IsOtherLanguage("Developed a platform for the management of the inventory", "es"));
    }
}
