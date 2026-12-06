import { useState } from "react";
import { useAppAccess, useSetAppAccess, type AppAccess } from "@/core/apps";
import { useNotify } from "@/core/notifications";
import {
  Alert,
  Badge,
  Button,
  CheckboxField,
  PageHeader,
  StateView,
  TextField,
} from "@/core/ui";
import { shellStrings } from "../strings";

const t = shellStrings.appAccess;

/** «Accesos» de una aplicación: quién tiene cada uno de sus roles. Cada casilla se guarda al marcarla. */
export default function AppAccessPage({ code }: { code: string }) {
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const access = useAppAccess(code, search.trim(), page);

  if (access.isPending) return <StateView status="loading" title={t.loading} />;
  if (access.isError) {
    return (
      <StateView
        status="error"
        title={t.loadFailed}
        description={access.error.message}
        action={
          <Button onClick={() => void access.refetch()}>{t.retry}</Button>
        }
      />
    );
  }
  const data = access.data;
  const pages = Math.max(1, Math.ceil(data.totalCount / data.pageSize));

  return (
    <section className="mx-auto flex w-full max-w-5xl flex-col gap-4 p-4 sm:p-6">
      <PageHeader title={t.title(data.app.name)} description={t.description} />
      {data.roles.some((role) => !role.grantable) ? (
        <Alert variant="info" message={t.limited} />
      ) : null}
      <ul className="flex flex-col gap-1 rounded-xl border border-line bg-surface p-4 text-sm">
        {data.roles.map((role) => (
          <li key={role.id}>
            <strong className="text-fg">{role.name}</strong>{" "}
            <span className="text-muted">{role.description}</span>
          </li>
        ))}
      </ul>
      <TextField
        label={t.search}
        type="search"
        value={search}
        onChange={(event) => {
          setSearch(event.target.value);
          setPage(1);
        }}
      />
      {data.users.length === 0 ? (
        <StateView status="empty" title={t.empty} />
      ) : (
        <ul className="divide-y divide-line rounded-xl border border-line bg-surface px-4">
          {data.users.map((user) => (
            <UserRow key={user.id} code={code} user={user} roles={data.roles} />
          ))}
        </ul>
      )}
      <div className="flex items-center justify-between gap-3">
        <Button
          variant="secondary"
          disabled={page <= 1}
          onClick={() => setPage(page - 1)}
        >
          {t.previous}
        </Button>
        <span className="text-sm text-muted">{t.page(data.page, pages)}</span>
        <Button
          variant="secondary"
          disabled={page >= pages}
          onClick={() => setPage(page + 1)}
        >
          {t.next}
        </Button>
      </div>
    </section>
  );
}

function UserRow({
  code,
  user,
  roles,
}: {
  code: string;
  user: AppAccess["users"][number];
  roles: AppAccess["roles"];
}) {
  const save = useSetAppAccess(code);
  const notify = useNotify();

  return (
    <li className="flex flex-wrap items-center justify-between gap-3 py-3">
      <div className="min-w-0">
        <p className="font-bold break-words text-fg">
          {user.displayName}{" "}
          {user.isActive ? null : <Badge variant="neutral">{t.blocked}</Badge>}
        </p>
        <p className="text-sm break-all text-muted">{user.email}</p>
      </div>
      <fieldset className="flex flex-wrap gap-x-5" disabled={save.isPending}>
        <legend className="sr-only">{t.rolesOf(user.displayName)}</legend>
        {roles.map((role) => (
          <CheckboxField
            key={role.id}
            label={role.name}
            checked={user.roleIds.includes(role.id)}
            disabled={!role.grantable}
            onChange={(event) =>
              save.mutate(
                {
                  userId: user.id,
                  roleIds: event.target.checked
                    ? [...user.roleIds, role.id]
                    : user.roleIds.filter((id) => id !== role.id),
                },
                {
                  onSuccess: () => notify(t.saved(user.displayName)),
                  onError: (error) => notify(error.message, "error"),
                },
              )
            }
          />
        ))}
      </fieldset>
    </li>
  );
}
