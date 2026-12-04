using System.Text.Json.Nodes;
using Pastel.Modules.Huella.Cv;
using Xunit;

namespace Pastel.Modules.Huella.Tests;

public sealed class TextPairSyncTests
{
    private static LetterDoc EsLetter() => new()
    {
        Language = "es",
        Date = "2026-12-04",
        Recipient = ["Equipo de selección", "Empresa Demo"],
        Subject = "Postulación al puesto",
        Greeting = "Estimado equipo:",
        Paragraphs = ["Tengo 2 años de experiencia en desarrollo web.", "Me interesa trabajar con su equipo."],
        Closing = "Atentamente,",
    };

    private static LetterDoc EnLetter() => new()
    {
        Language = "en",
        Date = "2026-12-04",
        Recipient = ["Hiring team", "Empresa Demo"],
        Subject = "Application for the position",
        Greeting = "Dear team,",
        Paragraphs = ["I have 2 years of experience in web development.", "I am interested in working with your team."],
        Closing = "Sincerely,",
    };

    private static EmailDoc EsEmail() => new()
    {
        Language = "es",
        To = "seleccion@empresa.com",
        Subject = "Postulación",
        Greeting = "Hola:",
        Paragraphs = ["Adjunto mi CV.", "Quedo atenta."],
        Closing = "Saludos,",
    };

    private static EmailDoc EnEmail() => new()
    {
        Language = "en",
        To = "seleccion@empresa.com",
        Subject = "Application",
        Greeting = "Hello,",
        Paragraphs = ["Please find my CV attached.", "I look forward to hearing from you."],
        Closing = "Regards,",
    };

    private static (LetterDoc After, TextPairPlan Plan) EditedLetter()
    {
        var after = EsLetter();
        after.Paragraphs[1] = "Me interesa trabajar con su equipo desde hace 3 meses.";
        var pending = TextPairSync.Record(TextPairSpec.Letter, [], TextPairSync.SectionsOf(EsLetter()), TextPairSync.SectionsOf(after));
        return (after, TextPairSync.Plan(TextPairSpec.Letter, TextPairSync.SectionsOf(after), TextPairSync.SectionsOf(EnLetter()), pending, "es", "en"));
    }

    private const string GoodLetter =
        """{"sections":{"paragraphs":["I have 2 years of experience in web development.","I have wanted to work with your team for 3 months."]}}""";

    // Solo se anota lo que cambió, y volver al original deja de ser pendiente.
    [Fact]
    public void OnlyChangedSectionsArePendingAndARevertClearsThem()
    {
        var after = EsLetter();
        after.Greeting = "Buenos días:";
        var pending = TextPairSync.Record(TextPairSpec.Letter, [], TextPairSync.SectionsOf(EsLetter()), TextPairSync.SectionsOf(after));

        Assert.Equal(["greeting"], pending.Select(p => p.Section));
        Assert.Empty(TextPairSync.Record(TextPairSpec.Letter, pending, TextPairSync.SectionsOf(after), TextPairSync.SectionsOf(EsLetter())));
    }

    // Integridad: la IA traduce solo el párrafo cambiado y el resto de la carta destino queda tal cual.
    [Fact]
    public void AGoodAnswerUpdatesOnlyTheAffectedLetterSection()
    {
        var (_, plan) = EditedLetter();

        var result = TextPairSync.Apply(plan, GoodLetter);

        Assert.Equal(["Cuerpo de la carta"], result.Applied);
        Assert.Empty(result.Remaining);
        var target = EnLetter();
        TextPairSync.Write(target, result.Values);
        Assert.Contains("3 months", target.Paragraphs[1]);
        Assert.Equal("Dear team,", target.Greeting);
        Assert.Equal("Hiring team", target.Recipient[0]);
    }

    // Verdad: ninguna cifra inventada, mismo número de párrafos y respuesta en JSON; lo rechazado queda pendiente.
    [Fact]
    public void InventedFiguresAndDifferentStructureAreRejectedAndStayPending()
    {
        var (_, plan) = EditedLetter();

        var invented = TextPairSync.Apply(plan, GoodLetter.Replace("3 months", "9 months"));
        Assert.Empty(invented.Applied);
        Assert.Single(invented.Remaining);
        Assert.Contains(invented.Rejected, r => r.Contains('9'));

        var extra = TextPairSync.Apply(plan, GoodLetter.Replace("3 months.\"]", "3 months.\",\"Extra.\"]"));
        Assert.Empty(extra.Applied);
        Assert.Contains(extra.Rejected, r => r.Contains("líneas"));

        var notJson = TextPairSync.Apply(plan, "no puedo");
        Assert.Empty(notJson.Applied);
        Assert.Single(notJson.Remaining);
    }

    // Un cambio solo de fecha (carta) o de destinatario (correo) no necesita IA: se copia tal cual del origen.
    [Fact]
    public void NeutralFieldsAreCopiedWithoutAskingTheAi()
    {
        var letter = EsLetter();
        letter.Date = "2026-12-10";
        var plan = TextPairSync.Plan(TextPairSpec.Letter, TextPairSync.SectionsOf(letter), TextPairSync.SectionsOf(EnLetter()),
            TextPairSync.Record(TextPairSpec.Letter, [], TextPairSync.SectionsOf(EsLetter()), TextPairSync.SectionsOf(letter)), "es", "en");
        Assert.Null(plan.Prompt);
        var target = EnLetter();
        TextPairSync.Write(target, TextPairSync.Apply(plan, null).Values);
        Assert.Equal("2026-12-10", target.Date);
        Assert.Equal("Dear team,", target.Greeting);

        var email = EsEmail();
        email.To = "nuevo@empresa.com";
        var emailPlan = TextPairSync.Plan(TextPairSpec.Email, TextPairSync.SectionsOf(email), TextPairSync.SectionsOf(EnEmail()),
            TextPairSync.Record(TextPairSpec.Email, [], TextPairSync.SectionsOf(EsEmail()), TextPairSync.SectionsOf(email)), "es", "en");
        var targetEmail = EnEmail();
        TextPairSync.Write(targetEmail, TextPairSync.Apply(emailPlan, null).Values);
        Assert.Equal("nuevo@empresa.com", targetEmail.To);
    }

    // El correo se sincroniza igual: asunto y cuerpo traducidos, firma y resto intactos.
    [Fact]
    public void AnEditedEmailSubjectAndBodyAreTranslatedAndTheRestIsKept()
    {
        var after = EsEmail();
        after.Subject = "Postulación al puesto de desarrollo";
        after.Paragraphs[0] = "Adjunto mi CV actualizado.";
        var pending = TextPairSync.Record(TextPairSpec.Email, [], TextPairSync.SectionsOf(EsEmail()), TextPairSync.SectionsOf(after));
        var plan = TextPairSync.Plan(TextPairSpec.Email, TextPairSync.SectionsOf(after), TextPairSync.SectionsOf(EnEmail()), pending, "es", "en");

        var answer = new JsonObject
        {
            ["sections"] = new JsonObject
            {
                ["subject"] = "Application for the development position",
                ["paragraphs"] = new JsonArray("Please find my updated CV attached.", "I look forward to hearing from you."),
            },
        };
        var result = TextPairSync.Apply(plan, answer.ToJsonString());

        Assert.Empty(result.Remaining);
        var target = EnEmail();
        TextPairSync.Write(target, result.Values);
        Assert.Equal("Application for the development position", target.Subject);
        Assert.Equal("Please find my updated CV attached.", target.Paragraphs[0]);
        Assert.Equal("Hello,", target.Greeting);
        Assert.Equal("Regards,", target.Closing);
    }
}
