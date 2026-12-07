import type { ReactNode } from "react";
import { Link, NavLink, useLocation } from "react-router";
import { useAuth } from "@/core/auth";
import { loginPath } from "@/core/routes";
import { Alert, StateView } from "@/core/ui";
import { primaryButton } from "@/core/ui/styles";
import { agoraPaths } from "../paths";
import { agoraPermissions } from "../permissions";
import { strings } from "../strings";
import { AgoraPage, LoadingState } from "./Feedback";
import { focusRing } from "./styles";

const navItems = [
  {
    to: agoraPaths.editorial,
    label: strings.editorial.nav.pieces,
    permission: agoraPermissions.manage,
    end: true,
  },
  {
    to: agoraPaths.dailyPicks,
    label: strings.editorial.nav.picks,
    permission: agoraPermissions.manage,
    end: false,
  },
  {
    to: agoraPaths.review,
    label: strings.editorial.nav.review,
    permission: agoraPermissions.review,
    end: false,
  },
  {
    to: agoraPaths.editorialNews,
    label: strings.editorial.nav.news,
    permission: agoraPermissions.manage,
    end: false,
  },
  {
    to: agoraPaths.reports,
    label: strings.editorial.nav.reports,
    permission: agoraPermissions.manage,
    end: false,
  },
  {
    to: agoraPaths.organization,
    label: strings.editorial.nav.organization,
    permission: agoraPermissions.manage,
    end: false,
  },
  {
    to: agoraPaths.importPieces,
    label: strings.editorial.nav.import,
    permission: agoraPermissions.contentImport,
    end: false,
  },
  {
    to: agoraPaths.importNews,
    label: strings.editorial.nav.importNews,
    permission: agoraPermissions.contentImport,
    end: false,
  },
] as const;

/**
 * Marco de las pantallas del panel editorial: exige sesión y el permiso de la sección, y ofrece la navegación entre
 * secciones. Es solo comodidad: el servidor autoriza cada acción por su cuenta.
 */
export function EditorialShell({
  permission,
  title,
  description,
  actions,
  children,
}: {
  permission: string;
  title: string;
  description?: ReactNode;
  actions?: ReactNode;
  /** Pantallas de detalle: a dónde volver si se entró directo. */
  children: ReactNode;
}) {
  const auth = useAuth();
  const location = useLocation();

  if (auth.status === "loading") {
    return (
      <AgoraPage>
        <LoadingState />
      </AgoraPage>
    );
  }

  if (auth.status !== "authenticated") {
    return (
      <AgoraPage>
        <StateView
          status="empty"
          title={strings.editorial.guard.loginTitle}
          description={strings.editorial.guard.loginDescription}
          action={
            <Link to={loginPath(location.pathname)} className={primaryButton}>
              {strings.common.signIn}
            </Link>
          }
        />
      </AgoraPage>
    );
  }

  if (!auth.hasPermission(permission)) {
    return (
      <AgoraPage>
        <Alert
          variant="warning"
          message={`${strings.editorial.guard.noAccessTitle}. ${strings.editorial.guard.noAccessDescription}`}
        />
      </AgoraPage>
    );
  }

  return (
    <AgoraPage>
      <h1 className="sr-only">{title}</h1>
      {description || actions ? (
        <div className="flex flex-wrap items-center justify-between gap-3">
          <p className="text-sm text-muted">{description}</p>
          {actions}
        </div>
      ) : null}
      <nav aria-label={strings.editorial.navLabel}>
        <ul className="flex flex-wrap gap-1.5">
          {navItems
            .filter((item) => auth.hasPermission(item.permission))
            .map((item) => (
              <li key={item.to}>
                <NavLink
                  to={item.to}
                  replace
                  end={item.end}
                  className={({ isActive }) =>
                    `inline-flex min-h-9 items-center rounded-full border px-3.5 text-sm font-semibold pointer-coarse:min-h-11 ${focusRing} ${
                      isActive
                        ? "border-accent-strong bg-accent-soft text-accent-strong"
                        : "border-line bg-surface text-fg-secondary hover:bg-accent-soft hover:text-fg"
                    }`
                  }
                >
                  {item.label}
                </NavLink>
              </li>
            ))}
        </ul>
      </nav>
      {children}
    </AgoraPage>
  );
}
