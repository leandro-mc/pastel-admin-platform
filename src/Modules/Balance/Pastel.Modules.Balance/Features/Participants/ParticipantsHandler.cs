using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Balance.Common;
using Pastel.Modules.Balance.Domain;
using Pastel.Modules.Balance.Persistence;
using Pastel.Platform.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Balance.Features.Participants;

internal sealed class ParticipantsHandler(BalanceDbContext db, GroupAccess access, GroupJournal journal, IClock clock)
{
    public async Task<Result<IReadOnlyList<ParticipantDto>>> ListAsync(Guid groupId, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadAuthorizedAsync(groupId, GroupAction.View, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var c = loaded.Value;
        IReadOnlyList<ParticipantDto> items =
        [
            .. c.Members.Select(m => ToDto(m, c, c.State.Members.First(s => s.Id == m.Id).ExpenseCount)),
        ];
        return Result<IReadOnlyList<ParticipantDto>>.Success(items);
    }

    public Task<Result<ParticipantDto>> AddAsync(Guid groupId, AddParticipantRequest request, CancellationToken cancellationToken) =>
        TransactionRunner.RunSerializableAsync(db, token => ApplyAddAsync(groupId, request, token), cancellationToken);

    /// <summary>
    /// La administración suma a una persona sin cuenta (no usará la app, no sabe usarla o solo espera que le cobren). Entra al final del
    /// orden de alta, como miembro, y puede figurar como pagadora de gastos que registra la administración.
    /// </summary>
    private async Task<Result<ParticipantDto>> ApplyAddAsync(Guid groupId, AddParticipantRequest request, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadAuthorizedAsync(groupId, GroupAction.AddParticipant, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var c = loaded.Value;
        var name = request.DisplayName?.Trim() ?? string.Empty;
        var errors = new FieldErrors();
        if (name.Length == 0)
        {
            errors.Add("displayName", "Escriba el nombre de la persona.");
        }
        else if (name.Length > Parsing.ParticipantNameMax)
        {
            errors.Add("displayName", $"El nombre admite hasta {Parsing.ParticipantNameMax} caracteres.");
        }
        else if (c.Members.Any(m => string.Equals(m.DisplayName, name, StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add("displayName", "Ya hay una persona con ese nombre en el grupo. Agregue un apellido o una inicial para distinguirlas.");
        }

        if (errors.Any)
        {
            return errors.ToError();
        }

        var now = clock.UtcNow;
        c.Group.ParticipantSeq++;
        c.Group.UpdatedAt = now;
        var person = new Participant
        {
            GroupId = groupId,
            AccountId = null,
            DisplayName = name,
            Role = ParticipantRoles.Member,
            JoinOrder = c.Group.ParticipantSeq,
            JoinedAt = now,
        };
        db.Participants.Add(person);
        journal.Record(groupId, GroupEventKinds.ParticipantAdded, new { participantId = person.Id, name });
        await db.SaveChangesAsync(cancellationToken);
        await journal.AuditAsync("participant.added", groupId, new { participantId = person.Id, name }, cancellationToken);
        return ToDto(person, c, 0);
    }

    public Task<Result<ParticipantDto>> LinkAsync(Guid groupId, Guid participantId, LinkParticipantRequest request, CancellationToken cancellationToken) =>
        TransactionRunner.RunSerializableAsync(db, token => ApplyLinkAsync(groupId, participantId, request, token), cancellationToken);

    /// <summary>
    /// Asocia a una persona creada sin cuenta con otra que ya ingresó con la suya: la persona con cuenta hereda los gastos y la
    /// asociada desaparece del grupo. Todo ocurre en una sola transacción; el reparto se recalcula con una persona menos.
    /// </summary>
    private async Task<Result<ParticipantDto>> ApplyLinkAsync(Guid groupId, Guid participantId, LinkParticipantRequest request, CancellationToken cancellationToken)
    {
        if (request.IntoParticipantId is not { } intoId)
        {
            return new FieldErrors().Add("intoParticipantId", "Elija a la persona con cuenta.").ToError();
        }

        var target = new ActionTarget(ParticipantId: participantId, IntoParticipantId: intoId);
        var loaded = await access.LoadAuthorizedAsync(groupId, GroupAction.LinkParticipant, cancellationToken, target);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var c = loaded.Value;
        var source = c.Members.First(m => m.Id == participantId);
        var into = c.Members.First(m => m.Id == intoId);
        var moved = await db.Expenses.Where(e => e.GroupId == groupId && e.PayerParticipantId == source.Id).ToListAsync(cancellationToken);
        var now = clock.UtcNow;
        foreach (var expense in moved)
        {
            expense.PayerParticipantId = into.Id;
            expense.UpdatedAt = now;
            expense.UpdatedBy = access.AccountId;
        }

        if (moved.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken); // primero los gastos: la clave foránea impide borrar a quien aún figura como pagador
        }

        var details = new { fromParticipantId = source.Id, from = source.DisplayName, toParticipantId = into.Id, to = into.DisplayName, expenses = moved.Count };
        db.Participants.Remove(source);
        c.Group.UpdatedAt = now;
        journal.Record(groupId, GroupEventKinds.ParticipantLinked, details);
        await db.SaveChangesAsync(cancellationToken);
        await journal.AuditAsync("participant.linked", groupId, details, cancellationToken);
        return ToDto(into, c, c.State.Members.First(s => s.Id == into.Id).ExpenseCount + moved.Count);
    }

    public Task<Result<ParticipantDto>> SetRoleAsync(Guid groupId, Guid participantId, SetRoleRequest request, CancellationToken cancellationToken) =>
        TransactionRunner.RunSerializableAsync(db, token => ApplyRoleAsync(groupId, participantId, request, token), cancellationToken);

    private async Task<Result<ParticipantDto>> ApplyRoleAsync(Guid groupId, Guid participantId, SetRoleRequest request, CancellationToken cancellationToken)
    {
        var role = request.Role?.Trim().ToLowerInvariant();
        if (role is not (ParticipantRoles.Admin or ParticipantRoles.Member))
        {
            return new FieldErrors().Add("role", "El rol debe ser «admin» o «member».").ToError();
        }

        var target = new ActionTarget(ParticipantId: participantId, Demoting: role == ParticipantRoles.Member);
        var loaded = await access.LoadAuthorizedAsync(groupId, GroupAction.ManageAdmins, cancellationToken, target);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var c = loaded.Value;
        var subject = c.Members.First(m => m.Id == participantId);
        if (subject.Role != role)
        {
            var from = subject.Role;
            subject.Role = role;
            c.Group.UpdatedAt = clock.UtcNow;
            journal.Record(groupId, GroupEventKinds.RoleChanged, new { participantId, name = subject.DisplayName, from, to = role });
            await db.SaveChangesAsync(cancellationToken);
            await journal.AuditAsync("participant.role_changed", groupId, new { participantId, from, to = role }, cancellationToken);
        }

        return ToDto(subject, c, c.State.Members.First(s => s.Id == participantId).ExpenseCount);
    }

    public Task<Result> RemoveAsync(Guid groupId, Guid participantId, CancellationToken cancellationToken) =>
        TransactionRunner.RunSerializableAsync(db, token => ApplyRemoveAsync(groupId, participantId, false, token), cancellationToken);

    public Task<Result> LeaveAsync(Guid groupId, CancellationToken cancellationToken) =>
        TransactionRunner.RunSerializableAsync(db, token => ApplyRemoveAsync(groupId, null, true, token), cancellationToken);

    /// <summary>Quitar a otra persona (administración) o salir uno mismo. Quien pagó gastos no se quita ni sale; la última administración tampoco.</summary>
    private async Task<Result> ApplyRemoveAsync(Guid groupId, Guid? participantId, bool leaving, CancellationToken cancellationToken)
    {
        var loaded = leaving
            ? await access.LoadAuthorizedAsync(groupId, GroupAction.LeaveGroup, cancellationToken)
            : await access.LoadAuthorizedAsync(groupId, GroupAction.RemoveParticipant, cancellationToken, new ActionTarget(ParticipantId: participantId));
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var c = loaded.Value;
        var subject = leaving ? c.Me : c.Members.First(m => m.Id == participantId);
        journal.Record(
            groupId,
            leaving ? GroupEventKinds.ParticipantLeft : GroupEventKinds.ParticipantRemoved,
            new { participantId = subject.Id, name = subject.DisplayName });
        db.Participants.Remove(subject);
        c.Group.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await journal.AuditAsync(
            leaving ? "participant.left" : "participant.removed", groupId, new { participantId = subject.Id, name = subject.DisplayName }, cancellationToken);
        return Result.Success();
    }

    public async Task<Result<InvitationDto>> GetInvitationAsync(Guid groupId, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadAuthorizedAsync(groupId, GroupAction.ViewInvitation, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var credential = await db.JoinCredentials.AsNoTracking().SingleOrDefaultAsync(x => x.GroupId == groupId, cancellationToken);
        return credential is null ? BalanceErrors.NotFound : new InvitationDto(credential.Token, credential.Code, credential.RotatedAt);
    }

    public Task<Result<InvitationDto>> RegenerateInvitationAsync(Guid groupId, CancellationToken cancellationToken) =>
        TransactionRunner.RunSerializableAsync(db, token => ApplyRegenerateAsync(groupId, token), cancellationToken);

    private async Task<Result<InvitationDto>> ApplyRegenerateAsync(Guid groupId, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadAuthorizedAsync(groupId, GroupAction.RegenerateInvitation, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var credential = await db.JoinCredentials.SingleOrDefaultAsync(x => x.GroupId == groupId, cancellationToken);
        if (credential is null)
        {
            return BalanceErrors.NotFound;
        }

        // Los anteriores dejan de servir de inmediato. Nunca se escribe el token ni el código en el historial ni en la auditoría.
        credential.Token = Invitation.NewToken();
        credential.Code = Invitation.NewCode();
        credential.RotatedAt = clock.UtcNow;
        credential.RotatedBy = access.AccountId;
        journal.Record(groupId, GroupEventKinds.InvitationRegenerated);
        await db.SaveChangesAsync(cancellationToken);
        await journal.AuditAsync("invitation.regenerated", groupId, null, cancellationToken);
        return new InvitationDto(credential.Token, credential.Code, credential.RotatedAt);
    }

    private static ParticipantDto ToDto(Participant p, GroupContext c, int expenseCount) =>
        new(p.Id, p.DisplayName, p.Role, p.JoinOrder, p.JoinedAt, p.Id == c.Me.Id, expenseCount, p.HasAccount);
}
