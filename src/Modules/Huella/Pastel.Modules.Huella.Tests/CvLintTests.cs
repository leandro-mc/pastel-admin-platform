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
    }
}
