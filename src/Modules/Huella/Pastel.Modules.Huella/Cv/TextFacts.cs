using System.Text.RegularExpressions;

namespace Pastel.Modules.Huella.Cv;

/// <summary>
/// Hechos que una carta o un correo no deben afirmar: el nombre de otra empresa (la de otra oferta guardada, que el modelo
/// arrastra) y una formación o un título que el banco no tiene («formación en comunicación»).
/// </summary>
internal static partial class TextFacts
{
    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex NonWord();

    [GeneratedRegex(@"\b(?:s\s?a|s\s?r\s?l|ltda|ltd|inc|llc|corp|corporation|limitada|co)\s*$")]
    private static partial Regex LegalSuffix();

    // «formación en X», «título de X», «degree in X»… hasta un signo o un conector. Sobre texto plegado (sin tildes ni mayúsculas).
    [GeneratedRegex(@"\b(?:formacion|titulo|titulado|titulada|graduado|graduada|egresado|egresada|licenciatura|licenciado|licenciada|bachillerato|diplomado|maestria|posgrado|estudios|certificacion|certificado|certificada|degree|diploma|bachelor\w*|master\w*|studies|certification|certified)\s+(?:(?:universitari[oa]s?|academic[oa]s?|formal(?:es)?|profesional(?:es)?|tecnic[oa]s?)\s+)?(?:en|de|in)\s+([\p{L}\s]{3,60}?)(?=[,.;:()]|\s+(?:y|e|que|con|para|por|lo|la|el|and|with|for|which|that|from|at|to)\b|$)")]
    private static partial Regex Training();

    private static readonly HashSet<string> Filler = new(StringComparer.Ordinal) { "las", "los", "del", "una", "the", "and", "area", "areas", "field" };

    private static string Plain(string text) => NonWord().Replace(TermMatcher.Fold(text), " ").Trim();

    /// <summary>
    /// Formas con que puede aparecer cada empresa de otra oferta: el nombre completo, sin sufijo legal y, si empieza con una
    /// sigla («MNK Seguros»), la sigla. Se omiten las que son la empresa actual, una del banco o aparecen en la oferta actual.
    /// </summary>
    public static IReadOnlyList<(string Company, string Form, bool Acronym)> OtherCompanyForms(IEnumerable<string?> others, string? current, string offerText, BankData bank)
    {
        var allowed = new[] { current ?? string.Empty }
            .Concat(bank.Experiences.Select(e => e.Company)).Concat(bank.Education.Select(e => e.Institution)).Concat(bank.Projects.Select(p => p.Name))
            .Select(Plain).Where(s => s.Length > 0).ToList();
        var offer = " " + Plain(offerText) + " ";
        var forms = new List<(string, string, bool)>();
        foreach (var company in others.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var full = Plain(company);
            var stripped = LegalSuffix().Replace(full, string.Empty).Trim();
            var candidates = new List<(string Form, bool Acronym)> { (full, false), (stripped, false) };
            var first = company.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
            if (first.Length is >= 3 and <= 4 && first.All(char.IsUpper) && stripped.Contains(' ', StringComparison.Ordinal))
            {
                candidates.Add((first, true));
            }

            foreach (var (form, acronym) in candidates.DistinctBy(c => c.Form))
            {
                var folded = acronym ? Plain(form) : form;
                if (folded.Length < 3 || allowed.Any(a => a == folded || a.Contains(folded, StringComparison.Ordinal) || folded.Contains(a, StringComparison.Ordinal))
                    || offer.Contains(" " + folded + " ", StringComparison.Ordinal))
                {
                    continue;
                }

                forms.Add((company, acronym ? form : folded, acronym));
            }
        }

        return forms;
    }

    /// <summary>La primera empresa ajena que nombra el texto, o null. Una sigla o un nombre de una palabra deben coincidir con sus mayúsculas.</summary>
    public static string? ForeignCompany(string text, IReadOnlyList<(string Company, string Form, bool Acronym)> forms)
    {
        var plain = " " + Plain(text) + " ";
        foreach (var (company, form, acronym) in forms)
        {
            // Una palabra sola («Connect») cuenta solo escrita como nombre propio: así no choca con el verbo «connect».
            var hit = acronym ? WordMatch(text, form)
                : form.Contains(' ', StringComparison.Ordinal) ? plain.Contains(" " + form + " ", StringComparison.Ordinal)
                : WordMatch(text, company.Split(' ')[0]);
            if (hit)
            {
                return company;
            }
        }

        return null;
    }

    private static bool WordMatch(string text, string word) =>
        Regex.IsMatch(text, @"(?<![\p{L}\p{N}])" + Regex.Escape(word) + @"(?![\p{L}\p{N}])", RegexOptions.CultureInvariant);

    /// <summary>Formación o título que el texto afirma y que la educación y las certificaciones del banco no nombran, o null.</summary>
    public static string? UnsupportedTraining(string text, BankData bank)
    {
        var known = Plain(string.Join(" ", bank.Education.Select(e => $"{e.Degree} {e.Institution} {e.Note}")
            .Concat(bank.Certifications.Select(c => $"{c.Name} {c.Issuer}")))).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (Match match in Training().Matches(TermMatcher.Fold(text)))
        {
            // Solo cuenta la primera palabra con contenido («formación en comunicación»): las siguientes suelen ser otra frase.
            var first = Plain(match.Groups[1].Value).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(w => w.Length >= 4 && !Filler.Contains(w));
            if (first is not null && !known.Any(k => k.StartsWith(first[..Math.Min(5, first.Length)], StringComparison.Ordinal)))
            {
                return $"{match.Value[..(match.Groups[1].Index - match.Index)].Trim()} {first}";
            }
        }

        return null;
    }

    public static string CompanyReason(string company) => $"Nombra otra empresa: «{company}» (es de otra oferta).";

    public static string TrainingReason(string claim) => $"Formación sin respaldo en el banco: «{claim}».";
}
