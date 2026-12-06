using Pastel.Modules.Huella.Cv;
using Xunit;

namespace Pastel.Modules.Huella.Tests;

public sealed class CvPairSyncTests
{
    private static CvDocument Es() => new()
    {
        Language = "es",
        Header = new CvHeader { Name = "Ana Pérez", Headline = "Ingeniera de software", ContactLine1 = ["Heredia", "ana@example.com"] },
        Summary = "Ingeniera con 2 años de experiencia.",
        Experience =
        [
            new CvEntry
            {
                Title = "Desarrolladora", Subtitle = "UCR", Dates = "Ago 2026 - Presente",
                Bullets = [new CvBullet { Text = "Lideré el módulo con 5 expertos.", SourceIds = [Guid.NewGuid()] }, new CvBullet { Text = "Documenté el motor.", SourceIds = [Guid.NewGuid()] }],
            },
        ],
    };

    private static CvDocument En()
    {
        var doc = new CvDocument
        {
            Language = "en",
            Header = new CvHeader { Name = "Ana Pérez", Headline = "Software engineer", ContactLine1 = ["Heredia", "ana@example.com"] },
            Summary = "Engineer with 2 years of experience.",
        };
        doc.Experience.Add(new CvEntry
        {
            Title = "Developer",
            Subtitle = "UCR",
            Dates = "Aug 2026 - Present",
            Bullets = [new CvBullet { Text = "Led the module with 5 experts." }, new CvBullet { Text = "Documented the engine." }],
        });
        return doc;
    }

    private static (CvDocument After, PairPlan Plan) Edited()
    {
        var after = Es();
        after.Experience[0].Bullets[1].Text = "Documenté el motor y lo cubrí con 12 pruebas.";
        var pending = CvPairSync.Record([], Es(), after);
        return (after, CvPairSync.Plan(after, En(), pending, "es", "en"));
    }

    private const string Good =
        """{"sections":{"experience":[{"title":"Developer","subtitle":"UCR","location":"","context":"","dates":"Aug 2026 - Present","bullets":["Led the module with 5 experts.","Documented the engine and covered it with 12 tests."]}]}}""";

    // Solo se anota lo que cambió, y volver al original deja de ser pendiente.
    [Fact]
    public void OnlyChangedSectionsArePendingAndARevertClearsThem()
    {
        var after = Es();
        after.Experience[0].Bullets[1].Text = "Otra cosa.";
        var pending = CvPairSync.Record([], Es(), after);

        Assert.Equal(["experience"], pending.Select(p => p.Section));
        Assert.Empty(CvPairSync.Record(pending, after, Es()));
    }

    // Integridad: la IA traduce lo cambiado y conserva el resto; las viñetas siguen citando su logro de origen.
    [Fact]
    public void AGoodAnswerUpdatesOnlyTheAffectedBullet()
    {
        var (after, plan) = Edited();

        var result = CvPairSync.Apply(plan, Good);

        Assert.Equal(["Trayectoria"], result.Applied);
        Assert.Empty(result.Remaining);
        var bullets = result.Input.Experience![0].Bullets!;
        Assert.Equal("Led the module with 5 experts.", bullets[0].Text);
        Assert.Contains("12 tests", bullets[1].Text);
        Assert.Equal(after.Experience[0].Bullets[1].SourceIds, bullets[1].SourceIds);
    }

    // Verdad: la IA no puede inventar una cifra ni cambiar la estructura; lo rechazado queda pendiente y no se aplica.
    [Fact]
    public void InventedFiguresAndDifferentStructureAreRejectedAndStayPending()
    {
        var (_, plan) = Edited();

        var invented = CvPairSync.Apply(plan, Good.Replace("12 tests", "40 tests"));
        Assert.Empty(invented.Applied);
        Assert.Single(invented.Remaining);
        Assert.Contains(invented.Rejected, r => r.Contains("40"));

        var extra = CvPairSync.Apply(plan, Good.Replace("12 tests.\"]", "12 tests.\",\"Extra.\"]"));
        Assert.Empty(extra.Applied);
        Assert.Contains(extra.Rejected, r => r.Contains("viñetas"));

        var notJson = CvPairSync.Apply(plan, "no puedo");
        Assert.Empty(notJson.Applied);
        Assert.Single(notJson.Remaining);
    }

    // Un cambio solo de nombre o contacto no necesita IA: se copia tal cual y el titular traducido se conserva.
    [Fact]
    public void ContactChangesAreCopiedWithoutAskingTheAi()
    {
        var after = Es();
        after.Header.ContactLine1 = ["Heredia", "ana@nuevo.example.com"];
        var pending = CvPairSync.Record([], Es(), after);
        var plan = CvPairSync.Plan(after, En(), pending, "es", "en");

        Assert.Null(plan.Prompt);
        var result = CvPairSync.Apply(plan, null);
        Assert.Contains("ana@nuevo.example.com", result.Input.Header!.ContactLine1!);
        Assert.Equal("Software engineer", result.Input.Header.Headline);
        Assert.Empty(result.Remaining);
    }

    private static readonly Guid TeamworkId = Guid.NewGuid();

    // Todos los tipos de CV: en el de competencias la IA traduce el grupo cambiado y cada competencia conserva su id y su tipo.
    [Fact]
    public void CompetenciesCvKeepsIdsAndKindsWhenANoteIsTranslated()
    {
        var es = Es();
        es.Competencies = [new CvCompetencyGroup { Kind = "personal", Label = "Competencias personales", Items = [new CvCompetency { Id = TeamworkId, Name = "Trabajo en equipo", Note = "Coordiné a 4 personas" }] }];
        var en = En();
        en.Competencies = [new CvCompetencyGroup { Kind = "personal", Label = "Personal skills", Items = [new CvCompetency { Id = TeamworkId, Name = "Teamwork", Note = "Coordinated 4 people" }] }];
        var after = Es();
        after.Competencies = [new CvCompetencyGroup { Kind = "personal", Label = "Competencias personales", Items = [new CvCompetency { Id = TeamworkId, Name = "Trabajo en equipo", Note = "Coordiné a 4 personas en un proyecto" }] }];
        var pending = CvPairSync.Record([], es, after);

        var result = CvPairSync.Apply(
            CvPairSync.Plan(after, en, pending, "es", "en"),
            """{"sections":{"competencies":[{"kind":"personal","label":"Personal skills","items":[{"name":"Teamwork","note":"Coordinated 4 people on a project"}]}]}}""");

        Assert.Equal(["Competencias"], result.Applied);
        var group = result.Input.Competencies![0];
        Assert.Equal("personal", group.Kind);
        Assert.Equal(TeamworkId, group.Items![0].Id);
        Assert.Equal("Coordinated 4 people on a project", group.Items[0].Note);
    }

    // En el combinado, la categoría de competencias personales sigue marcada como blanda aunque se renombre al traducir.
    [Fact]
    public void CombinedCvKeepsTheSoftSkillGroupMark()
    {
        var es = Es();
        es.Skills = [new CvSkillGroup { Label = "Competencias personales", Soft = true, Items = ["Trabajo en equipo"] }, new CvSkillGroup { Label = "Lenguajes", Items = ["C#"] }];
        var en = En();
        en.Skills = [new CvSkillGroup { Label = "Soft skills", Soft = true, Items = ["Teamwork"] }, new CvSkillGroup { Label = "Languages", Items = ["C#"] }];
        var after = Es();
        after.Skills = [new CvSkillGroup { Label = "Competencias personales", Soft = true, Items = ["Comunicación"] }, new CvSkillGroup { Label = "Lenguajes", Items = ["C#"] }];

        var result = CvPairSync.Apply(
            CvPairSync.Plan(after, en, CvPairSync.Record([], es, after), "es", "en"),
            """{"sections":{"skills":[{"label":"Soft skills","items":["Communication"]},{"label":"Languages","items":["C#"]}]}}""");

        Assert.Equal(["Herramientas"], result.Applied);
        Assert.True(result.Input.Skills![0].Soft);
        Assert.False(result.Input.Skills[1].Soft);
        Assert.Equal(["Communication"], result.Input.Skills[0].Items!);
    }
}
