import { PanelLeftClose, PanelLeftOpen } from "lucide-react";
import { Button, Link, Tooltip, TooltipTrigger } from "react-aria-components";
import { usePastelMark } from "@/core/brand";
import type { ModuleManifest, ModuleNavItem } from "@/core/modules/types";
import { routes } from "../routes";
import { shellStrings } from "../strings";
import AppSwitcher from "./AppSwitcher";
import NavList from "./NavList";
import { useShell } from "./ShellContext";
import { barButton } from "./styles";
import { SECTION_SWITCH } from "./journey";

type Props = {
  module: ModuleManifest | null;
  /** Menú ya completo (con lo que agrega la plataforma). Sin él, el que declara la app. */
  items?: readonly ModuleNavItem[];
  collapsed: boolean;
  onToggleCollapsed: () => void;
};

/**
 * Barra lateral (escritorio): marca y botón de plegar arriba, control de app y navegación de la app activa. Nada más:
 * sin tarjetas, estados ni avisos. Plegada queda un riel de iconos: la marca, el botón para expandir justo debajo y los
 * destinos, todos con nombre accesible y descripción emergente.
 */
export default function Sidebar({
  module,
  items,
  collapsed,
  onToggleCollapsed,
}: Props) {
  const { moduleCode } = useShell();
  const pastelMark = usePastelMark();
  const label = collapsed ? shellStrings.expandNav : shellStrings.collapseNav;
  const toggle = (
    <TooltipTrigger delay={400}>
      <Button
        className={`${barButton} shell-collapse-btn`}
        onPress={onToggleCollapsed}
        aria-expanded={!collapsed}
        aria-label={label}
      >
        {collapsed ? (
          <PanelLeftOpen aria-hidden="true" />
        ) : (
          <PanelLeftClose aria-hidden="true" />
        )}
      </Button>
      <Tooltip
        placement={collapsed ? "right" : "bottom"}
        offset={8}
        className="shell-tooltip"
        data-module={moduleCode}
      >
        {label}
      </Tooltip>
    </TooltipTrigger>
  );

  return (
    <div className="shell-sidebar">
      <div className="shell-sidebar-head">
        <Link
          href={module?.basePath ?? routes.home}
          routerOptions={{ state: SECTION_SWITCH }}
          className="shell-brand"
          aria-label={shellStrings.brandHome}
        >
          <img
            src={pastelMark}
            alt=""
            width={28}
            height={28}
            className="shell-brand-logo"
          />
          {collapsed ? null : <span>{shellStrings.brand.toLowerCase()}</span>}
        </Link>
        {collapsed ? null : toggle}
      </div>
      {collapsed ? <div className="shell-rail-toggle">{toggle}</div> : null}
      <div className="shell-sidebar-app">
        <AppSwitcher variant="sidebar" current={module} collapsed={collapsed} />
      </div>
      {module ? (
        <NavList module={module} items={items} collapsed={collapsed} />
      ) : (
        <div className="flex-1" />
      )}
    </div>
  );
}
