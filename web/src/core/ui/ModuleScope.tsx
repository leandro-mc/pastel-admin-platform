import { createContext, useContext } from "react";

/**
 * Código del módulo que se está viendo. Los diálogos se pintan en un portal, fuera del contenedor `data-module` del
 * módulo; con esto lo recuperan y toman la paleta del módulo y no la general.
 */
export const ModuleScopeContext = createContext<string | undefined>(undefined);

export const useModuleScope = (): string | undefined =>
  useContext(ModuleScopeContext);
