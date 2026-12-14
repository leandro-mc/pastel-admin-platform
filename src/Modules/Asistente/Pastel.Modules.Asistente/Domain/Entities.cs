namespace Pastel.Modules.Asistente.Domain;

/// <summary>Proveedor, modelo y clave cifrada de una persona. Una fila por persona; la clave es de solo escritura.</summary>
internal sealed class AssistantSettings
{
    public Guid OwnerId { get; set; }

    public string Provider { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    /// <summary>Clave cifrada con <c>AiKeyProtector</c> (atada a la persona y al proveedor); nula si se borró.</summary>
    public string? ProtectedKey { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Una conversación pertenece a una sola persona. <see cref="Scope"/> es <c>all</c> o el código de una app.</summary>
internal sealed class Conversation
{
    public Guid OwnerId { get; set; }

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Scope { get; set; } = ConversationScopes.All;

    /// <summary>Vacío hasta el primer mensaje (el título lo toma de ahí).</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Apps que el modelo activó con <c>assistant_load_app</c> (arreglo JSON de códigos); solo importa con alcance <c>all</c>.</summary>
    public string ActiveModulesJson { get; set; } = "[]";

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// Una fila del historial en contenido canónico de <c>Microsoft.Extensions.AI</c>. <see cref="Role"/> es <c>user</c>, <c>assistant</c> o
/// <c>tool</c>; una fila <c>tool</c> guarda el resultado de UNA llamada (<see cref="ToolCallId"/>) y los metadatos que no van al modelo.
/// </summary>
internal sealed class StoredMessage
{
    public Guid OwnerId { get; set; }

    public Guid ConversationId { get; set; }

    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Orden dentro de la conversación (desde 1).</summary>
    public int Seq { get; set; }

    public string Role { get; set; } = MessageRoles.User;

    /// <summary>Lista de <c>AIContent</c> serializada (texto, llamadas, resultados y campos opacos del proveedor, que se reenvían tal cual).</summary>
    public string ContentJson { get; set; } = "[]";

    /// <summary>Solo filas <c>tool</c>: estado, resumen y deshacer (<c>ToolMeta</c>). Nunca se envía al modelo.</summary>
    public string? MetaJson { get; set; }

    public string? ToolCallId { get; set; }

    /// <summary>Instante en que se usó «Deshacer» de esta llamada (un solo uso).</summary>
    public DateTimeOffset? UndoUsedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Acción que espera el clic de la persona. Guarda los argumentos TAL COMO los dio el modelo y su hash: al aprobar se ejecuta
/// exactamente eso (nunca lo que mande el cliente), una sola vez, antes de <see cref="ExpiresAt"/>.
/// </summary>
internal sealed class PendingAction
{
    public Guid OwnerId { get; set; }

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ConversationId { get; set; }

    /// <summary>Fila <c>assistant</c> que contiene la llamada.</summary>
    public Guid MessageId { get; set; }

    public string ToolCallId { get; set; } = string.Empty;

    public string ToolName { get; set; } = string.Empty;

    public string ArgumentsJson { get; set; } = "{}";

    /// <summary>SHA-256 hexadecimal de <see cref="ArgumentsJson"/> (UTF-8): detecta una fila alterada antes de ejecutarla.</summary>
    public string ArgumentsHash { get; set; } = string.Empty;

    public string Status { get; set; } = ActionStatuses.Pending;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }
}

/// <summary>Consumo del día (UTC) de una persona. Informativo en la v1.</summary>
internal sealed class UsageDay
{
    public Guid OwnerId { get; set; }

    public DateOnly Day { get; set; }

    public long InputTokens { get; set; }

    public long OutputTokens { get; set; }

    public int Requests { get; set; }

    public int ToolCalls { get; set; }
}

internal static class ConversationScopes
{
    public const string All = "all";
}

internal static class MessageRoles
{
    public const string User = "user";
    public const string Assistant = "assistant";
    public const string Tool = "tool";
}

internal static class ActionStatuses
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
    public const string Expired = "expired";
    public const string Executed = "executed";
}
