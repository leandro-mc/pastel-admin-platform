using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pastel.Modules.Huella.Domain;

namespace Pastel.Modules.Huella.Cv;

/// <summary>Qué se mantiene al día entre las dos versiones (español e inglés) de un texto: qué secciones se traducen, cuáles se copian tal cual y sus topes.</summary>
internal sealed record TextPairSpec(
    string Noun,
    IReadOnlyList<string> Translated,
    IReadOnlyList<string> Copied,
    IReadOnlyDictionary<string, int> Max,
    IReadOnlyDictionary<string, string> Titles)
{
    public static readonly TextPairSpec Letter = new(
        "cartas de presentación",
        ["recipient", "subject", "greeting", "paragraphs", "closing"],
        ["date"],
        new Dictionary<string, int> { ["recipient"] = LetterLimits.RecipientLine, ["subject"] = LetterLimits.Subject, ["greeting"] = LetterLimits.Greeting, ["paragraphs"] = LetterLimits.Paragraph, ["closing"] = LetterLimits.Closing },
        new Dictionary<string, string> { ["recipient"] = "Destinatario", ["subject"] = "Asunto", ["greeting"] = "Saludo", ["paragraphs"] = "Cuerpo de la carta", ["closing"] = "Despedida", ["date"] = "Fecha" });

    public static readonly TextPairSpec Email = new(
        "correos de postulación",
        ["subject", "greeting", "paragraphs", "closing"],
        ["to"],
        new Dictionary<string, int> { ["subject"] = EmailLimits.Subject, ["greeting"] = EmailLimits.Greeting, ["paragraphs"] = EmailLimits.Paragraph, ["closing"] = EmailLimits.Closing },
        new Dictionary<string, string> { ["subject"] = "Asunto", ["greeting"] = "Saludo", ["paragraphs"] = "Cuerpo del correo", ["closing"] = "Despedida", ["to"] = "Correo del destinatario" });

    public string Title(string section) => Titles.TryGetValue(section, out var title) ? title : section;

    public IEnumerable<string> All => Translated.Concat(Copied);

    /// <summary>Las secciones que son una lista de líneas (el resto es un solo texto).</summary>
    public static bool IsList(string section) => section is "paragraphs" or "recipient";
}

/// <summary>Lo que hay que hacer para poner al día una carta o un correo: copiar datos neutrales y/o pedirle a la IA las secciones afectadas.</summary>
internal sealed record TextPairPlan(TextPairSpec Spec, IReadOnlyDictionary<string, string> Source, IReadOnlyList<PairChange> Pending, IReadOnlyList<string> Copy, IReadOnlyList<PairAiSection> Ai, string? Prompt);

/// <summary>El resultado: los valores nuevos por sección (ya validados), qué se actualizó, qué se rechazó y qué sigue pendiente.</summary>
internal sealed record TextPairApplied(IReadOnlyDictionary<string, JsonNode> Values, IReadOnlyList<string> Applied, IReadOnlyList<string> Rejected, IReadOnlyList<PairChange> Remaining);

/// <summary>
/// Lo mismo que <see cref="CvPairSync"/> para las cartas y los correos que se redactaron juntos en español e inglés: al editar
/// uno se anotan en el otro las secciones que cambiaron (solo cómo estaban antes) y la IA deja esas secciones como traducción
/// fiel de las nuevas, sin tocar el resto. Se valida todo lo que devuelve (mismo número de párrafos y de líneas, topes de
/// largo, ninguna cifra que no esté ya en el origen o en el destino); lo que no pasa se rechaza y queda pendiente.
/// Puro: sin base de datos ni IA.
/// </summary>
internal static class TextPairSync
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // ───────────────────────────── Secciones ─────────────────────────────
    public static Dictionary<string, string> SectionsOf(LetterDoc d) => new()
    {
        ["recipient"] = Lines(d.Recipient),
        ["subject"] = Quote(d.Subject),
        ["greeting"] = Quote(d.Greeting),
        ["paragraphs"] = Lines(d.Paragraphs),
        ["closing"] = Quote(d.Closing),
        ["date"] = Quote(d.Date),
    };

    public static Dictionary<string, string> SectionsOf(EmailDoc d) => new()
    {
        ["subject"] = Quote(d.Subject),
        ["greeting"] = Quote(d.Greeting),
        ["paragraphs"] = Lines(d.Paragraphs),
        ["closing"] = Quote(d.Closing),
        ["to"] = Quote(d.To),
    };

    /// <summary>Pone en la carta los valores que devolvió <see cref="Apply"/>.</summary>
    public static void Write(LetterDoc d, IReadOnlyDictionary<string, JsonNode> values)
    {
        d.Recipient = values.TryGetValue("recipient", out var r) ? ListOf(r) : d.Recipient;
        d.Subject = values.TryGetValue("subject", out var s) ? TextOf(s) : d.Subject;
        d.Greeting = values.TryGetValue("greeting", out var g) ? TextOf(g) : d.Greeting;
        d.Paragraphs = values.TryGetValue("paragraphs", out var p) ? ListOf(p) : d.Paragraphs;
        d.Closing = values.TryGetValue("closing", out var c) ? TextOf(c) : d.Closing;
        d.Date = values.TryGetValue("date", out var date) ? TextOf(date) : d.Date;
    }

    /// <summary>Pone en el correo los valores que devolvió <see cref="Apply"/>.</summary>
    public static void Write(EmailDoc d, IReadOnlyDictionary<string, JsonNode> values)
    {
        d.Subject = values.TryGetValue("subject", out var s) ? TextOf(s) : d.Subject;
        d.Greeting = values.TryGetValue("greeting", out var g) ? TextOf(g) : d.Greeting;
        d.Paragraphs = values.TryGetValue("paragraphs", out var p) ? ListOf(p) : d.Paragraphs;
        d.Closing = values.TryGetValue("closing", out var c) ? TextOf(c) : d.Closing;
        d.To = values.TryGetValue("to", out var to) ? TextOf(to) : d.To;
    }

    // ───────────────────────────── Lo pendiente ─────────────────────────────
    public static List<PairChange> ReadPending(string? json) => CvPairSync.ReadPending(json);

    public static string? WritePending(IReadOnlyList<PairChange> pending) => CvPairSync.WritePending(pending);

    /// <summary>
    /// Anota en lo pendiente de la hermana las secciones que cambiaron entre <paramref name="before"/> y <paramref name="after"/>.
    /// Se conserva el estado más antiguo de cada sección; si una sección vuelve a como estaba al principio, deja de estar pendiente.
    /// </summary>
    public static List<PairChange> Record(TextPairSpec spec, IReadOnlyList<PairChange> pending, IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after)
    {
        var result = pending.ToList();
        foreach (var section in spec.All)
        {
            var index = result.FindIndex(c => c.Section == section);
            if (index < 0)
            {
                if (before[section] != after[section])
                {
                    result.Add(new PairChange(section, before[section]));
                }
            }
            else if (result[index].Before == after[section])
            {
                result.RemoveAt(index);
            }
        }

        return result;
    }

    // ───────────────────────────── Plan y pedido ─────────────────────────────
    public static TextPairPlan Plan(TextPairSpec spec, IReadOnlyDictionary<string, string> source, IReadOnlyDictionary<string, string> target, IReadOnlyList<PairChange> pending, string sourceLanguage, string targetLanguage)
    {
        var ai = new List<PairAiSection>();
        var copy = new List<string>();
        foreach (var change in pending)
        {
            if (!source.TryGetValue(change.Section, out var now) || now == change.Before)
            {
                continue;
            }

            if (spec.Copied.Contains(change.Section))
            {
                copy.Add(change.Section);
            }
            else if (spec.Translated.Contains(change.Section))
            {
                ai.Add(new PairAiSection(change.Section, change.Before, now, target[change.Section]));
            }
        }

        return new TextPairPlan(spec, source, pending, copy, ai, ai.Count == 0 ? null : Prompt(spec, ai, sourceLanguage, targetLanguage));
    }

    private static string Language(string code) => code == "en" ? "inglés" : "español";

    private static string Prompt(TextPairSpec spec, IReadOnlyList<PairAiSection> sections, string sourceLanguage, string targetLanguage)
    {
        var source = Language(sourceLanguage);
        var target = Language(targetLanguage);
        var items = new JsonArray();
        foreach (var s in sections)
        {
            items.Add(new JsonObject
            {
                ["seccion"] = s.Name,
                [$"origen_antes_{sourceLanguage}"] = JsonNode.Parse(s.Before),
                [$"origen_despues_{sourceLanguage}"] = JsonNode.Parse(s.After),
                [$"destino_actual_{targetLanguage}"] = JsonNode.Parse(s.Current),
            });
        }

        var schemas = string.Join('\n', sections.Select(s => $"- {s.Name}: {(TextPairSpec.IsList(s.Name) ? "[\"\"]" : "un texto de una sola línea")}"));
        var shape = "{\"sections\": {\"<seccion>\": <contenido>}}";
        return $$"""
            Eres un traductor técnico. La misma persona tiene dos {{spec.Noun}}: el ORIGEN, en {{source}}, y el DESTINO, en {{target}}. Editó el ORIGEN y debes poner al día el DESTINO para que diga lo mismo que el ORIGEN dice ahora, tocando solo lo afectado.

            Para cada sección de la lista:
            1. Parte del DESTINO actual.
            2. Aplica únicamente las diferencias entre «origen antes» y «origen después».
            3. Devuelve la sección completa en {{target}}.

            Reglas (se validan en el servidor; lo que no las cumpla se descarta):
            - Todo lo que no cambió en el origen déjalo EXACTAMENTE igual que en el destino actual: no lo reescribas ni lo mejores.
            - Sé fiel al origen: no agregues, quites ni inventes datos, logros, tecnologías ni cifras. No cambies números, fechas, nombres propios, empresas, productos ni tecnologías.
            - Mismo número de párrafos o de líneas que «origen después», en el mismo orden, y cada texto en una sola línea.
            - Conserva el tono y el registro del destino actual (formal o cercano) y un largo parecido al del origen.
            - Responde SOLO con un objeto JSON, sin texto antes ni después, con la forma {{shape}} y únicamente las secciones pedidas.

            Forma del contenido de cada sección pedida:
            {{schemas}}

            Secciones:
            {{items.ToJsonString(Options)}}
            """;
    }

    // ───────────────────────────── Aplicar la respuesta ─────────────────────────────
    public static TextPairApplied Apply(TextPairPlan plan, string? raw)
    {
        var values = new Dictionary<string, JsonNode>();
        var applied = new List<string>();
        var rejected = new List<string>();
        var failed = new HashSet<string>();

        foreach (var section in plan.Copy)
        {
            // Datos que no se traducen (la fecha, el correo del destinatario): se copian tal cual del origen.
            values[section] = JsonNode.Parse(plan.Source[section])!;
            applied.Add(plan.Spec.Title(section));
        }

        if (plan.Ai.Count > 0)
        {
            using var json = CvAiResult.TryParse(raw);
            if (json is null || !json.RootElement.TryGetProperty("sections", out var sections) || sections.ValueKind != JsonValueKind.Object)
            {
                rejected.Add("La IA respondió con algo que no es el JSON esperado. No se cambió nada.");
                failed.UnionWith(plan.Ai.Select(s => s.Name));
            }
            else
            {
                foreach (var section in plan.Ai)
                {
                    var title = plan.Spec.Title(section.Name);
                    if (!sections.TryGetProperty(section.Name, out var element))
                    {
                        rejected.Add($"La IA no devolvió «{title}».");
                        failed.Add(section.Name);
                        continue;
                    }

                    var reason = Fill(plan, section, element, out var value);
                    if (reason is null)
                    {
                        values[section.Name] = value!;
                        applied.Add(title);
                    }
                    else
                    {
                        rejected.Add($"«{title}»: {reason}");
                        failed.Add(section.Name);
                    }
                }
            }
        }

        var remaining = plan.Pending.Where(c => failed.Contains(c.Section)).ToList();
        return new TextPairApplied(values, applied, rejected, remaining);
    }

    /// <summary>Valida la sección que devolvió la IA. Devuelve el motivo del rechazo, o <c>null</c> si pasó (y entonces <paramref name="value"/> trae el valor limpio).</summary>
    private static string? Fill(TextPairPlan plan, PairAiSection section, JsonElement element, out JsonNode? value)
    {
        value = null;
        var max = plan.Spec.Max[section.Name];
        if (!TextPairSpec.IsList(section.Name))
        {
            if (element.ValueKind != JsonValueKind.String)
            {
                return "se esperaba un texto.";
            }

            var text = TextInput.CleanLine(element.GetString());
            if (Check(section, [text], max) is { } bad)
            {
                return bad;
            }

            value = JsonValue.Create(text);
            return null;
        }

        var expected = ((JsonArray)JsonNode.Parse(plan.Source[section.Name])!).Count;
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() != expected)
        {
            return $"no respetó el número de líneas del origen ({expected}).";
        }

        var lines = new List<string>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                return "se esperaba una lista de textos.";
            }

            lines.Add(TextInput.CleanLine(item.GetString()));
        }

        if (Check(section, lines, max) is { } reason)
        {
            return reason;
        }

        value = new JsonArray(lines.Select(l => (JsonNode)JsonValue.Create(l)!).ToArray());
        return null;
    }

    private static string? Check(PairAiSection section, IReadOnlyList<string> texts, int max)
    {
        if (texts.Any(t => t.Length == 0))
        {
            return "devolvió una línea vacía.";
        }

        if (texts.Any(t => t.Length > max))
        {
            return $"una línea pasa de {max} caracteres.";
        }

        return CvPairSync.NewNumbers(section, string.Join('\n', texts));
    }

    // ───────────────────────────── Apoyo ─────────────────────────────
    private static string Quote(string text) => JsonValue.Create(text ?? string.Empty)!.ToJsonString(Options);

    private static string Lines(IEnumerable<string> lines) => new JsonArray(lines.Select(l => (JsonNode)JsonValue.Create(l)!).ToArray()).ToJsonString(Options);

    private static string TextOf(JsonNode node) => node.GetValue<string>();

    private static List<string> ListOf(JsonNode node) => ((JsonArray)node).Select(n => n!.GetValue<string>()).ToList();
}
