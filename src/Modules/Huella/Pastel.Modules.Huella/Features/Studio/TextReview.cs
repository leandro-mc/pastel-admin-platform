using Pastel.Modules.Huella.Cv;
using Pastel.Modules.Huella.Domain;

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

    public static string? CheckInstructions(string instructions) =>
        instructions.Length > CvLint.InstructionsMax ? $"Como máximo {CvLint.InstructionsMax} caracteres." : null;
}
