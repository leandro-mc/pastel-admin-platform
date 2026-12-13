using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Huella.Ai;
using Pastel.Modules.Huella.Cv;
using Pastel.Modules.Huella.Domain;
using Pastel.Modules.Huella.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Huella.Features.Studio;

/// <summary>Revisión compacta y edición parcial que comparten la carta y el correo (párrafos con id <c>p0</c>, <c>p1</c>…).</summary>
internal static class TextReview
{
    /// <summary>
    /// Aplica los cambios de párrafos sobre los actuales (los ids se refieren a los párrafos antes del cambio) y revisa que no
    /// queden oraciones cortadas. Los errores van por id o campo; el resto de las validaciones las hace el guardado normal.
    /// </summary>
    public static List<string> Merge(IReadOnlyList<string> current, TextPatchInput input, Dictionary<string, string[]> errors)
    {
        var paragraphs = current.ToList();
        var removed = new HashSet<int>();
        var patches = input.Paragraphs ?? [];
        for (var i = 0; i < patches.Count; i++)
        {
            var patch = patches[i];
            var key = patch.Id ?? $"paragraphs[{i}]";
            if (CvLint.ParagraphIndex(patch.Id, current.Count) is not { } index)
            {
                errors[key] = ["No existe ese párrafo."];
                continue;
            }

            if (patch.Remove == true)
            {
                removed.Add(index);
                continue;
            }

            var text = TextInput.CleanLine(patch.Text);
            if (text.Length == 0)
            {
                errors[key] = ["Vacío: para quitarlo use remove."];
            }
            else if (CvLint.SentenceProblem(text) is { } problem)
            {
                errors[key] = [problem];
            }
            else
            {
                paragraphs[index] = text;
            }
        }

        foreach (var (field, value) in new[] { ("subject", input.Subject), ("greeting", input.Greeting), ("closing", input.Closing) })
        {
            if (value is not null && CvLint.SentenceProblem(TextInput.CleanLine(value), requireClosing: false) is { } problem)
            {
                errors[field] = [problem];
            }
        }

        return paragraphs.Where((_, i) => !removed.Contains(i)).ToList();
    }

    public static bool IsEmpty(TextPatchInput input) =>
        input.Subject is null && input.Greeting is null && input.Closing is null && (input.Paragraphs?.Count ?? 0) == 0 && input.Recipient is null && input.To is null;

    public static TextReviewView View(Guid id, string language, string? to, IReadOnlyList<string> recipient, string subject, string greeting, IReadOnlyList<string> paragraphs, string closing, bool? fits, IReadOnlyList<CvLintItem> lint) =>
        new(id, language, to, recipient, subject, greeting, paragraphs.Select((p, i) => new TextReviewParagraph(CvLint.ParagraphId(i), p)).ToList(), closing, fits, lint);

    /// <summary>Formas de las empresas de las demás ofertas del perfil, para que la carta o el correo no las nombre.</summary>
    public static async Task<IReadOnlyList<(string Company, string Form, bool Acronym)>> OtherCompaniesAsync(HuellaDbContext db, Guid profileId, Guid? offerId, BankData bank, CancellationToken cancellationToken)
    {
        var offers = await db.JobOffers.Where(o => o.ProfileId == profileId).Select(o => new { o.Id, o.Company, o.RawText }).ToListAsync(cancellationToken);
        var current = offers.SingleOrDefault(o => o.Id == offerId);
        return TextFacts.OtherCompanyForms(offers.Where(o => o.Id != offerId).Select(o => o.Company), current?.Company, current?.RawText ?? string.Empty, bank);
    }

    /// <summary>
    /// Arregla solo los párrafos que nombran otra empresa o una formación sin respaldo: regenera cada uno una vez con la misma
    /// receta y, si la nueva versión tampoco pasa, lo quita mientras queden los párrafos mínimos (si no, el lint lo muestra).
    /// </summary>
    public static async Task RepairFactsAsync(List<string> paragraphs, string language, string basePrompt, int max, int minParagraphs, string? company,
        IReadOnlyList<(string Company, string Form, bool Acronym)> others, AiBank bank, IReadOnlySet<string> known, Func<string, Task<Result<string>>> run, List<string> notes)
    {
        var tag = language.ToUpperInvariant();
        for (var i = paragraphs.Count - 1; i >= 0; i--)
        {
            if (CvLint.FactProblem(paragraphs[i], bank.Data, others) is not { } reason)
            {
                continue;
            }

            var fix = $"Corrige esto: {reason} La empresa de esta oferta es «{company}»: no nombres otras empresas ni formación, títulos o estudios que no estén en el banco.";
            var answer = await run(CvLint.WithInstructions(CvBulletAi.ParagraphPrompt(basePrompt, paragraphs, i, max, language), fix));
            var text = answer.IsSuccess && CvBulletAi.Read(answer.Value) is { } raw ? TextInput.CleanLine(raw) : string.Empty;
            if (text.Length > 0 && CvLint.SentenceProblem(text) is null && CvGuardian.ValidateWritten(text, max, known, bank.Data) is null
                && CvLint.FactProblem(text, bank.Data, others) is null)
            {
                paragraphs[i] = text;
                notes.Add($"{tag} · Párrafo {i + 1} regenerado: {reason}");
            }
            else if (paragraphs.Count > minParagraphs)
            {
                paragraphs.RemoveAt(i);
                notes.Add($"{tag} · Párrafo {i + 1} quitado: {reason}");
            }
        }
    }

    public static string? CheckInstructions(string instructions) =>
        instructions.Length > CvLint.InstructionsMax ? $"Como máximo {CvLint.InstructionsMax} caracteres." : null;
}
