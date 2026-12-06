import { Link } from "react-aria-components";
import { useAuth } from "@/core/auth";
import type { ModuleManifest } from "@/core/modules/types";
import { routes } from "../routes";
import { shellStrings } from "../strings";
import AccountMenu from "./AccountMenu";
import AppSwitcher from "./AppSwitcher";
import BackButton from "./BackButton";
import DevRoleSelector from "./DevRoleSelector";
import HelpButton from "./HelpButton";
import PreferencesMenu from "./PreferencesMenu";
import type { BackNavigation } from "./useBackNavigation";

/**
 * Barra superior: solo acciones globales entre aplicaciones (ayuda, preferencias, cuenta y, si corresponde, el selector
 * del modo desarrollador). Nada propio de una app. A la izquierda, el control de app en pantallas sin barra lateral.
 * En el teléfono lleva la flecha de «volver» (no hay franja de ubicación); en el resto la dibuja `LocationBar`.
 */
export default function TopBar({
  module,
  back,
}: {
  module: ModuleManifest | null;
  back: BackNavigation;
}) {
  const { status } = useAuth();
  return (
    <header className="shell-topbar">
      <div className="shell-topbar-start">
        <BackButton back={back} className="shell-back shell-back-top" />
        <div className="min-w-0 lg:hidden">
          <AppSwitcher variant="topbar" current={module} />
        </div>
      </div>
      <div className="shell-topbar-end">
        <DevRoleSelector />
        <HelpButton />
        {status === "authenticated" ? <AccountMenu /> : null}
        {status === "anonymous" ? (
          <>
            <PreferencesMenu />
            <Link href={routes.login} className="shell-btn shell-btn-solid">
              {shellStrings.account.signIn}
            </Link>
          </>
        ) : null}
      </div>
    </header>
  );
}
