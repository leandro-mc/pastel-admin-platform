using System.Text.Json;
using Pastel.Modules.Asistente.Chat;
using Pastel.Modules.Asistente.Domain;
using Pastel.Modules.Asistente.Features.Common;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Features.Undo;

/// <summary>Resultado de «Deshacer»: <c>outcome</c> es <c>ok</c>, <c>error</c> o <c>denied</c> y <c>text</c> lo que se le muestra a la persona.</summary>
internal sealed record UndoResultDto(string Outcome, string Text);

/// <summary>
/// «Deshacer» el cambio de una llamada a herramienta. El <c>undoId</c> sale de lo que la propia herramienta devolvió (guardado por el servidor,
/// nunca del cliente) y solo sirve una vez: el uso se marca de forma atómica antes de ejecutar y se libera si el deshacer no se pudo hacer.
/// La herramienta de deshacer corre con <c>confirmed: true</c> porque el clic de la persona es la confirmación, y con sus permisos vigentes.
/// </summary>
internal sealed class UndoHandler(ICurrentUser currentUser, IChatStore store, ICatalogSource catalogs, ToolRunner tools, IClock clock)
{
    private const int MaxCallIdChars = 100;

    public async Task<Result<UndoResultDto>> UndoAsync(Guid conversationId, string toolCallId, CancellationToken cancellationToken)
    {
        var owner = AsistenteHttp.OwnerOf(currentUser);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        if (await store.GetConversationAsync(owner.Value, conversationId, cancellationToken) is null)
        {
            return AsistenteErrors.ConversationNotFound;
        }

        if (toolCallId.Length is 0 or > MaxCallIdChars
            || await store.FindToolRowAsync(owner.Value, conversationId, toolCallId, cancellationToken) is not { } row)
        {
            return AsistenteErrors.ToolCallNotFound;
        }

        if (row.UndoUsedAt is not null)
        {
            return AsistenteErrors.UndoUsed;
        }

        var meta = ToolMeta.Parse(row.MetaJson);
        if (meta is not { Status: ToolStatus.Ok, UndoId: { } undoId, Tool: { } toolName })
        {
            return AsistenteErrors.UndoUnavailable;
        }

        ToolDescriptor undo;
        string argument;
        await using (var lease = catalogs.Begin())
        {
            // Qué herramienta deshace esta y cómo se llama su argumento sale del catálogo vigente, no de lo guardado.
            if (lease.Catalog.Find(toolName)?.UndoTool is not { } undoName || lease.Catalog.Find(undoName) is not { } undoInfo)
            {
                return AsistenteErrors.UndoUnavailable;
            }

            argument = ToolDescriptors.UndoArgumentName(undoInfo.InputSchema);
            undo = ToolDescriptors.Describe(undoName, "{}", lease.Catalog.Find);
        }

        // Un solo uso, también con dos clics a la vez.
        if (!await store.TryUseUndoAsync(owner.Value, conversationId, row.Id, clock.UtcNow, CancellationToken.None))
        {
            return AsistenteErrors.UndoUsed;
        }

        var arguments = JsonSerializer.Serialize(new Dictionary<string, string> { [argument] = undoId });
        var run = await tools.RunAsync(owner.Value, catalogs, undo, undo.Name, arguments, confirmed: true);
        if (run.Status != ToolStatus.Ok)
        {
            await store.ReleaseUndoAsync(owner.Value, conversationId, row.Id, CancellationToken.None);
        }

        return new UndoResultDto(run.Status, run.Summary);
    }
}
