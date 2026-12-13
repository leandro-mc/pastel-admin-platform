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
        Assert.Null(CvSupport.Unsupported("Atendí a los usuarios de la red.", TermMatcher.Fold("Configuré la red del laboratorio.")));
        // En inglés vale igual: tickets o SLA que los hechos citados no nombran no se afirman.
        Assert.Equal("tickets", CvSupport.Unsupported("Resolved support tickets for end users.", sources));
        Assert.Equal("sla", CvSupport.Unsupported("Improved SLA adherence across the team.", sources));
    }

    // Una carta para una oferta nombró la empresa de otra oferta guardada y una «formación en comunicación» que el banco no tiene.
    [Fact]
    public void LettersFlagOtherOffersCompaniesAndUnsupportedTraining()
    {
        var bank = SampleBank.Create();
        var forms = TextFacts.OtherCompanyForms(["ZTX Seguros S.A.", "Connect", "Empresa Ejemplo S.A."], "Centro Norte", "Agente de contacto en Centro Norte.", bank);
        Assert.Equal("ZTX Seguros S.A.", TextFacts.ForeignCompany("Me interesa aportar en ZTX Seguros desde el primer día.", forms));
        Assert.Equal("ZTX Seguros S.A.", TextFacts.ForeignCompany("Quiero sumarme al equipo de ZTX.", forms));
        Assert.Equal("Connect", TextFacts.ForeignCompany("Me motiva el trabajo de Connect.", forms));
        Assert.Null(TextFacts.ForeignCompany("I want to connect with customers.", forms));
        // La empresa del banco donde trabajó la persona no cuenta como ajena.
        Assert.Null(TextFacts.ForeignCompany("En Empresa Ejemplo automaticé pruebas.", forms));

        Assert.NotNull(TextFacts.UnsupportedTraining("Mi formación en comunicación me ayuda a atender clientes.", bank));
        Assert.Null(TextFacts.UnsupportedTraining("Mi formación en ingeniería informática me dio bases sólidas.", bank));
        Assert.Null(TextFacts.UnsupportedTraining("Tengo la certificación de ISTQB.", bank));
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
