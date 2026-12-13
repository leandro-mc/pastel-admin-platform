using System.Text;
using System.Text.RegularExpressions;

namespace Pastel.Modules.Huella.Cv;

/// <summary>
/// Trazabilidad: lo que el CV afirma debe apoyarse en el banco. Revisa los temas que una oferta suele empujar a inventar
/// (redes, servidores, respaldos, seguridad, nube, infraestructura…) y, en el titular, cargos y niveles («Administrador»,
/// «Senior»). Un tema solo se acepta si aparece en los hechos de respaldo: los logros y relatos citados para una viñeta, o todo
/// el banco para el titular y el perfil. Español e inglés cuentan como el mismo tema. Devuelve el término sin respaldo o <c>null</c>.
/// </summary>
internal static partial class CvSupport
{
    // Cada grupo es un tema: si el texto nombra alguno de sus términos, los hechos de respaldo deben nombrar alguno también.
    private static readonly Regex[] Topics =
    [
        Topic(@"redes|red|networks?|networking|conectividad|connectivity|lan|wan|wi-?fi|router(es|s)?|switch(es)?"),
        Topic(@"infraestructura|infrastructure"),
        Topic(@"administracion de (?:sistemas|servidores|redes|infraestructura)|system administration|sysadmin"),
        Topic(@"servidor(es)?|servers?"),
        Topic(@"respaldos?|backups?|copias? de seguridad|recuperacion ante desastres|disaster recovery"),
        Topic(@"seguridad de la informacion|seguridad informatica|ciberseguridad|cybersecurity|information security|firewalls?|vpn"),
        Topic(@"nube|cloud|aws|azure|gcp"),
        Topic(@"linux|unix|windows server"),
        Topic(@"active directory|directorio activo"),
        Topic(@"servicenow|itil"),
        Topic(@"virtualizacion|virtualization|vmware|hyper-v"),
        Topic(@"kubernetes|devops"),
        Topic(@"telefonia|cableado|cabling|telephony"),
        Topic(@"tickets?|ticketing|mesa de (?:ayuda|servicio)|help ?desk|service ?desk"),
        Topic(@"incidencias|incidentes|incidents?"),
        Topic(@"sla|slas|acuerdos? de nivel de servicio|service level(?: agreements?)?"),
    ];

    // Cargos y niveles que el titular no puede afirmar si el banco no los tiene (en cargos, títulos o titular del perfil).
    private static readonly Regex[] Roles =
    [
        Topic(@"administrador(a|es)?|administrator"),
        Topic(@"especialista|specialist"),
        Topic(@"expert[oa]s?|expert"),
        Topic(@"arquitect[oa]|architect"),
        Topic(@"gerente|manager"),
        Topic(@"jef[ea]|lider|lead|head of"),
        Topic(@"coordinador(a)?|coordinator"),
        Topic(@"director(a)?"),
        Topic(@"senior|sr"),
        Topic(@"supervisor(a)?"),
        Topic(@"consultor(a)?|consultant"),
    ];

    private static Regex Topic(string terms) =>
        new(@"(?<![\p{L}\p{N}])(?:" + terms + @")(?![\p{L}\p{N}])", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>El primer tema que el texto afirma y los hechos (ya sin tildes ni mayúsculas) no respaldan.</summary>
    public static string? Unsupported(string text, string foldedSources) => FirstMissing(Topics, TermMatcher.Fold(text), foldedSources);

    /// <summary>Titular: además de los temas, ningún cargo o nivel que el banco no tenga.</summary>
    public static string? UnsupportedHeadline(string headline, BankData bank) =>
        FirstMissing(Roles, TermMatcher.Fold(headline), RoleSources(bank)) ?? Unsupported(headline, BankSources(bank));

    private static string? FirstMissing(IEnumerable<Regex> topics, string folded, string sources)
    {
        foreach (var topic in topics)
        {
            if (topic.Match(folded) is { Success: true } claim && !topic.IsMatch(sources))
            {
                return claim.Value;
            }
        }

        return null;
    }

    /// <summary>Hechos de una viñeta: los logros citados, los relatos de su experiencia o proyecto y sus habilidades.</summary>
    public static string BulletSources(BankData bank, IReadOnlyCollection<Guid> ids)
    {
        var sb = new StringBuilder();
        void Entry(Guid entryId, string title, IReadOnlyList<BankAchievement> achievements)
        {
            var whole = ids.Contains(entryId);
            if (!whole && !achievements.Any(a => ids.Contains(a.Id)))
            {
                return;
            }

            sb.Append(title).Append(' ');
            if (bank.EntryTexts is not null && bank.EntryTexts.TryGetValue(entryId, out var text))
            {
                sb.Append(text).Append(' ');
            }

            foreach (var a in achievements.Where(a => whole || ids.Contains(a.Id)))
            {
                sb.Append(a.ShortText).Append(' ').Append(a.LongText).Append(' ').Append(a.RawText).Append(' ').AppendJoin(' ', a.Skills).Append(' ');
            }
        }

        foreach (var e in bank.Experiences)
        {
            Entry(e.Id, e.Role, e.Achievements);
        }

        foreach (var p in bank.Projects)
        {
            Entry(p.Id, p.Name + " " + p.Stack, p.Achievements);
        }

        return TermMatcher.Fold(sb.ToString());
    }

    /// <summary>Hechos de todo el banco: para el titular y el perfil.</summary>
    public static string BankSources(BankData bank) =>
        TermMatcher.Fold(string.Join(' ', [bank.AllText ?? string.Empty, bank.Header.Headline, bank.ProfileSummary, .. bank.Skills.Select(s => s.Name + " " + string.Join(' ', s.Aliases)), .. bank.AllAchievements().Select(a => a.LongText + " " + a.RawText)]));

    private static string RoleSources(BankData bank) =>
        TermMatcher.Fold(string.Join(' ', [bank.Header.Headline, .. bank.Experiences.Select(e => e.Role), .. bank.Education.Select(e => e.Degree)]));

    /// <summary>Motivo de lint o de rechazo para un término sin respaldo.</summary>
    public static string Reason(string term) => $"Sin respaldo en el banco: «{term}».";
}
