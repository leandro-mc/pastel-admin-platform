import { Activity, KeyRound, ShieldCheck } from "lucide-react";
import type { ReactNode } from "react";
import { Link } from "react-router";
import { useMyApps, useSetMyApp } from "@/core/apps";
import { useAuth } from "@/core/auth";
import { useNotify } from "@/core/notifications";
import { routes } from "@/core/routes";
import { EmailChangeForm } from "../components/EmailChangeForm";
import { ProfileForm } from "../components/ProfileForm";
import { identityStrings } from "../strings";
import { card, secondaryButton } from "../styles";

const t = identityStrings.account;

function initials(name: string): string {
  return (
    name
      .split(" ")
      .filter(Boolean)
      .map((part) => part[0])
      .slice(0, 2)
      .join("")
      .toUpperCase() || "?"
  );
}

function Detail({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-0.5">
      <dt className="text-sm text-muted">{label}</dt>
      <dd className="font-medium text-fg">{children}</dd>
    </div>
  );
}

function SecurityRow({
  icon: Icon,
  title,
  text,
  action,
}: {
  icon: typeof KeyRound;
  title: string;
  text: string;
  action?: ReactNode;
}) {
  return (
    <li className="flex flex-wrap items-center gap-3 border-t border-line py-3 first:border-t-0">
      <span className="flex size-9 shrink-0 items-center justify-center rounded-xl bg-accent-soft text-accent-strong">
        <Icon aria-hidden="true" size={17} />
      </span>
      <div className="min-w-0 flex-1 basis-40">
        <p className="font-medium text-fg">{title}</p>
        <p className="text-sm text-muted">{text}</p>
      </div>
      {action}
    </li>
  );
}

/** Aplicaciones que la persona activa o quita por su cuenta. */
function MyApps({ cardClass }: { cardClass: string }) {
  const apps = useMyApps();
  const setApp = useSetMyApp();
  const notify = useNotify();
  if (!apps.data || apps.data.length === 0) return null;
  const texts = identityStrings.account.apps;

  return (
    <section aria-labelledby="apps-title" className={cardClass}>
      <h2 id="apps-title" className="text-lg font-bold tracking-tight text-fg">
        {texts.title}
      </h2>
      <p className="mt-1 text-sm leading-relaxed text-muted">{texts.hint}</p>
      <ul className="mt-2">
        {apps.data.map((app) => (
          <li
            key={app.code}
            className="flex flex-wrap items-center justify-between gap-3 border-t border-line py-3 first:border-t-0"
          >
            <span className="font-medium text-fg">
              {app.name}{" "}
              <span className="text-sm font-normal text-muted">
                · {app.active ? texts.active : texts.inactive}
              </span>
            </span>
            <button
              type="button"
              className={secondaryButton}
              disabled={setApp.isPending}
              aria-label={
                app.active
                  ? texts.removeAria(app.name)
                  : texts.addAria(app.name)
              }
              onClick={() =>
                setApp.mutate(
                  { code: app.code, active: !app.active },
                  { onError: (error) => notify(error.message, "error") },
                )
              }
            >
              {app.active ? texts.remove : texts.add}
            </button>
          </li>
        ))}
      </ul>
    </section>
  );
}

/** Tarjeta de la pantalla con su título; cada sección de edición es una región con nombre. */
function Section({
  id,
  eyebrow,
  title,
  hint,
  className,
  children,
}: {
  id: string;
  eyebrow: string;
  title: string;
  hint?: string;
  className: string;
  children: ReactNode;
}) {
  return (
    <section aria-labelledby={id} className={className}>
      <div className="mb-5 border-b border-line pb-4">
        <p className="text-xs font-bold tracking-[0.14em] text-accent-strong uppercase">
          {eyebrow}
        </p>
        <h2 id={id} className="mt-1 text-lg font-bold tracking-tight text-fg">
          {title}
        </h2>
        {hint ? (
          <p className="mt-1 text-sm leading-relaxed text-muted">{hint}</p>
        ) : null}
      </div>
      {children}
    </section>
  );
}

/**
 * `/cuenta`: resumen de la persona con sesión, edición de sus datos personales y preferencias, cambio de correo (aparte,
 * con contraseña) y acceso al cambio de contraseña. Lo administrativo (roles, estado) solo se muestra.
 */
export function Component() {
  const { user, permissions } = useAuth();
  if (!user) return null;

  const date = new Intl.DateTimeFormat("es-CR", { dateStyle: "long" }).format(
    new Date(user.createdAt),
  );
  const maxCard = `${card.replace("max-w-md", "max-w-none")} shadow-sm`;

  return (
    <section className="mx-auto flex w-full max-w-7xl flex-col gap-6 px-4 py-8 sm:px-6">
      <header className="flex flex-wrap items-end justify-between gap-4">
        <div className="min-w-0">
          <p className="mb-2 text-xs font-bold tracking-[0.16em] text-accent-strong uppercase">
            Mi espacio / Perfil y seguridad
          </p>
          <h1 className="text-2xl font-bold tracking-tight text-fg sm:text-3xl">
            {t.title}
          </h1>
          <p className="mt-1 max-w-2xl text-sm leading-relaxed text-muted">
            {t.subtitle}
          </p>
        </div>
        <span
          className={
            user.isActive
              ? "inline-flex items-center gap-2 rounded-full bg-accent-soft px-3 py-1.5 text-xs font-semibold text-accent-strong"
              : "inline-flex items-center gap-2 rounded-full bg-danger-soft px-3 py-1.5 text-xs font-semibold text-danger"
          }
        >
          <ShieldCheck aria-hidden="true" size={15} />
          {user.isActive ? "Cuenta activa" : "Cuenta bloqueada"}
        </span>
      </header>

      <div className="grid gap-6 lg:grid-cols-[3fr_2fr] lg:items-start">
        <div className="flex min-w-0 flex-col gap-6">
          <section aria-labelledby="profile-title" className={maxCard}>
            <div className="mb-5 flex items-start justify-between gap-3 border-b border-line pb-4">
              <div>
                <p className="text-xs font-bold tracking-[0.14em] text-accent-strong uppercase">
                  Información personal
                </p>
                <h2
                  id="profile-title"
                  className="mt-1 text-lg font-bold tracking-tight text-fg"
                >
                  {user.displayName}
                </h2>
                <p className="text-sm break-all text-muted">{user.email}</p>
              </div>
              <span className="flex size-14 shrink-0 items-center justify-center rounded-2xl bg-accent-soft text-lg font-bold text-accent-strong">
                {initials(user.displayName)}
              </span>
            </div>
            <dl className="mt-6 grid gap-4 sm:grid-cols-2">
              <Detail label={t.createdAt}>{date}</Detail>
              <Detail label={t.roles}>
                {user.roles.length > 0 ? (
                  <span className="flex flex-wrap gap-1.5 pt-1">
                    {user.roles.map((role) => (
                      <span
                        key={role}
                        className="rounded-full bg-accent-soft px-2.5 py-1 text-xs font-semibold text-accent-strong"
                      >
                        {role}
                      </span>
                    ))}
                  </span>
                ) : (
                  t.noRoles
                )}
              </Detail>
            </dl>
          </section>

          <Section
            id="account-edit-title"
            eyebrow={t.profile.editEyebrow}
            title={t.profile.editTitle}
            className={maxCard}
          >
            <ProfileForm />
          </Section>

          <Section
            id="account-email-title"
            eyebrow={t.emailChange.eyebrow}
            title={t.emailChange.title}
            hint={t.emailChange.hint}
            className={maxCard}
          >
            <EmailChangeForm />
          </Section>
        </div>

        <div className="flex min-w-0 flex-col gap-6">
          <section aria-labelledby="security-title" className={maxCard}>
            <div className="mb-3 flex items-start justify-between gap-3 border-b border-line pb-4">
              <div>
                <p className="text-xs font-bold tracking-[0.14em] text-accent-strong uppercase">
                  Protección de la cuenta
                </p>
                <h2
                  id="security-title"
                  className="mt-1 text-lg font-bold tracking-tight text-fg"
                >
                  {t.securityTitle}
                </h2>
                <p className="mt-1 text-sm leading-relaxed text-muted">
                  {t.securityHint}
                </p>
              </div>
              <span className="flex size-11 shrink-0 items-center justify-center rounded-xl bg-accent-soft text-accent-strong">
                <ShieldCheck aria-hidden="true" size={21} />
              </span>
            </div>
            <ul>
              <SecurityRow
                icon={KeyRound}
                title={t.password}
                text={t.passwordHint}
                action={
                  <Link to={routes.password} className={secondaryButton}>
                    {t.changePassword}
                  </Link>
                }
              />
              <SecurityRow
                icon={ShieldCheck}
                title={t.authorization}
                text={t.permissions(permissions.size)}
              />
              <SecurityRow
                icon={Activity}
                title={t.session}
                text={t.sessionHint}
              />
            </ul>
          </section>
          <MyApps cardClass={maxCard} />
        </div>
      </div>
    </section>
  );
}
