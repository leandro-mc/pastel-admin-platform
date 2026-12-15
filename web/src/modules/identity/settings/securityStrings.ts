/** Textos del Panel y de Seguridad de Workspace (español de Costa Rica, trato de usted). */
export const securityStrings = {
  nav: {
    overview: "Panel",
    security: "Seguridad",
    sessions: "Sesiones",
    agents: "Agentes de IA",
    accounts: "Cuentas",
    posture: "Postura",
  },
  common: {
    refresh: "Actualizar",
    updatedAt: (when: string) => `Actualizado ${when}`,
    none: "—",
    never: "Nunca",
    yes: "Sí",
    no: "No",
    count: (value: number) => new Intl.NumberFormat("es-CR").format(value),
    results: (count: number) =>
      count === 1 ? "1 resultado" : `${count} resultados`,
    cancel: "Cancelar",
    working: "Procesando…",
    loadError: "No se pudo cargar la información.",
    actionError:
      "No se pudo completar la acción. Intente de nuevo; si continúa, comparta el código de soporte.",
  },
  severity: {
    critical: "Crítica",
    high: "Alta",
    medium: "Media",
    low: "Baja",
  },
  overview: {
    title: "Panel de Workspace",
    description:
      "Estado de las personas, la seguridad y el sistema con datos de este momento. Cada tarjeta lleva a la pantalla donde puede actuar.",
    limited:
      "Su cuenta solo ve el estado del sistema. Las demás tarjetas aparecen cuando tiene permiso para consultar personas, seguridad o auditoría.",
    people: {
      title: "Personas",
      total: (n: number) => (n === 1 ? "1 cuenta" : `${n} cuentas`),
      detail: (active: number, blocked: number) =>
        `${active} activas · ${blocked} bloqueadas`,
      lockedNow: "Con bloqueo temporal ahora",
      withoutRoles: "Sin ningún rol",
      mustChange: "Deben cambiar contraseña",
      withGoogle: "Con cuenta de Google",
      created: (week: number, month: number) =>
        `Altas: ${week} en 7 días · ${month} en 30 días`,
      link: "Ver usuarios",
    },
    privileged: {
      title: "Cuentas con privilegios",
      hint: "Activas con rol de propietario, administración o permisos de Workspace.",
      owners: "Propietarias",
      administrators: "Administradoras",
      others: "Con permisos de Workspace",
      link: "Ver cuentas con privilegios",
    },
    sessions: {
      title: "Sesiones activas",
      people: (n: number) =>
        n === 1 ? "de 1 persona" : `de ${n} personas con sesión`,
      hint: "Sesiones abiertas que todavía no vencen ni se han cerrado.",
      link: "Ver sesiones",
    },
    failed: {
      title: "Intentos de ingreso fallidos",
      last24h: "Últimas 24 horas",
      last7d: "Últimos 7 días",
      locked: "Cuentas con bloqueo temporal",
      reuse: "Sesiones reutilizadas (7 días)",
      denied: "Permisos denegados (7 días)",
      chart: "Intentos por día, de más antiguo a más reciente",
      chartText: (parts: string) => `Intentos fallidos por día: ${parts}.`,
      link: "Ver intentos en la auditoría",
    },
    agents: {
      title: "Agentes de IA conectados",
      clients: (n: number) => (n === 1 ? "1 cliente" : `${n} clientes`),
      grants: (n: number) =>
        n === 1 ? "1 conexión activa" : `${n} conexiones activas`,
      lastUse: "Último uso",
      calls: (calls: number, failed: number) =>
        `Llamadas en 7 días: ${calls} (${failed} con error)`,
      link: "Ver agentes",
    },
    posture: {
      title: "Postura de seguridad",
      clean: "Ninguna verificación pide atención.",
      attention: (n: number) =>
        n === 1
          ? "1 verificación pide atención"
          : `${n} verificaciones piden atención`,
      passed: (n: number) =>
        n === 1 ? "1 verificación cumple" : `${n} verificaciones cumplen`,
      link: "Ver postura",
    },
    events: {
      title: "Eventos recientes",
      hint: "Gravedad media o mayor, sin las renovaciones de sesión.",
      empty: "No hay eventos de gravedad media o mayor registrados.",
      system: "Sistema",
      link: "Ver auditoría",
    },
    health: {
      title: "Salud del sistema",
      ok: "Operativo",
      degraded: "Requiere atención",
      version: "Versión",
      revision: "Revisión",
      revisionUnknown: "No informada por el despliegue",
      environment: "Entorno",
      startedAt: "En línea desde",
      runtime: "Entorno de ejecución",
      modules: "Migraciones por aplicación",
      applied: (n: number) => (n === 1 ? "1 aplicada" : `${n} aplicadas`),
      pending: (n: number) => (n === 1 ? "1 pendiente" : `${n} pendientes`),
      disabled: "Desactivada",
      status: {
        ok: "Al día",
        pending: "Pendiente",
        unavailable: "Sin respuesta",
        unknown: "Sin datos",
      },
    },
  },
  security: {
    title: "Seguridad",
    description:
      "Postura calculada con los datos reales de esta instalación, y las herramientas para actuar sobre sesiones, cuentas y agentes.",
    tabsLabel: "Secciones de Seguridad",
    posture: {
      attention: "Piden atención",
      info: "Para su información",
      passed: "Cumplen",
      passedCount: (n: number) =>
        n === 1 ? "Cumple 1 verificación" : `Cumplen ${n} verificaciones`,
      none: "Ninguna verificación pide atención ahora.",
      action: "Acción recomendada",
      summary: (critical: number, high: number, medium: number, low: number) =>
        `Críticas ${critical} · Altas ${high} · Medias ${medium} · Bajas ${low}`,
      links: {
        "account.password": "Cambiar la contraseña",
        users: "Ir a Usuarios",
        "security.accounts": "Ver cuentas",
        "security.agents": "Ver agentes",
        "audit.session": "Ver renovaciones en la auditoría",
        "audit.failed-logins": "Ver intentos fallidos",
        "audit.privilege": "Ver permisos denegados",
      } as Record<string, string>,
    },
    sessions: {
      title: "Sesiones activas",
      description:
        "Cada sesión es un navegador o dispositivo con acceso abierto. Al cerrarla, esa persona vuelve a ingresar la próxima vez que haga una acción.",
      search: "Buscar por nombre o correo",
      empty: "No hay sesiones activas que coincidan con la búsqueda.",
      current: "Esta sesión",
      currentHint:
        "Es la sesión desde la que está viendo esta pantalla. Para cerrarla use «Cerrar sesión» del menú de su cuenta.",
      lastSeen: (when: string) => `Última actividad ${when}`,
      expires: (when: string) => `Vence ${when}`,
      ip: (ip: string) => `Dirección ${ip}`,
      closeOne: "Cerrar sesión",
      closeOneFor: (name: string) => `Cerrar esta sesión de ${name}`,
      closeAll: (count: number) => `Cerrar todas (${count})`,
      closeAllFor: (name: string) => `Cerrar todas las sesiones de ${name}`,
      confirmOneTitle: "Cerrar esta sesión",
      confirmOne: (name: string) =>
        `${name} tendrá que volver a ingresar en ese dispositivo. Quedará registrado en la auditoría.`,
      confirmAllTitle: "Cerrar todas las sesiones",
      confirmAll: (name: string, count: number) =>
        `Se cerrarán ${count} ${count === 1 ? "sesión" : "sesiones"} de ${name} y se revocarán sus conexiones de agentes de IA. Quedará registrado en la auditoría.`,
      confirmAllSelf:
        "Es su propia cuenta: esta sesión se conserva y se cierran las demás.",
      closedOne: "Sesión cerrada.",
      closedAll: (sessions: number, agents: number) =>
        agents > 0
          ? `Se cerraron ${sessions} sesiones y se revocaron ${agents} conexiones de agentes.`
          : `Se cerraron ${sessions} sesiones.`,
      confirmOneButton: "Cerrar sesión",
      confirmAllButton: "Cerrar sesiones",
      rolesNone: "Sin roles",
    },
    agents: {
      title: "Agentes de IA",
      description:
        "Clientes de IA (MCP) que una persona autorizó para actuar con su cuenta. Revocar una conexión corta el acceso de inmediato.",
      search: "Buscar por cliente, persona o correo",
      status: "Estado",
      statusActive: "Activas",
      statusAll: "Todas",
      empty: "No hay conexiones de agentes que coincidan.",
      by: (name: string, email: string) => `${name} · ${email}`,
      scopes: "Alcances",
      createdAt: (when: string) => `Autorizada ${when}`,
      lastUsed: (when: string) => `Último uso ${when}`,
      neverUsed: "Sin uso registrado",
      expires: (when: string) => `Vence ${when}`,
      calls: (calls: number, failed: number) =>
        `Últimos 7 días: ${calls} llamadas, ${failed} con error`,
      statusLabel: {
        active: "Activa",
        revoked: "Revocada",
        expired: "Vencida",
      },
      scopeLabels: {
        read: "Lectura",
        write: "Escritura",
        delete: "Eliminación",
      } as Record<string, string>,
      revoke: "Revocar",
      revokeFor: (client: string, name: string) =>
        `Revocar la conexión de ${client} de ${name}`,
      confirmTitle: "Revocar conexión de agente",
      confirm: (client: string, name: string) =>
        `${client} dejará de poder actuar con la cuenta de ${name}. Quedará registrado en la auditoría.`,
      confirmButton: "Revocar",
      revoked: "Conexión revocada.",
    },
    accounts: {
      title: "Cuentas",
      description:
        "Cuentas que conviene vigilar: quienes tienen privilegios, las que están bloqueadas y las que siguen con contraseña temporal.",
      kinds: {
        privileged: "Con privilegios",
        locked: "Bloqueadas",
        temporary: "Contraseña temporal",
      },
      kindsLabel: "Tipo de cuenta",
      empty: {
        privileged: "No hay cuentas con privilegios.",
        locked: "No hay cuentas bloqueadas ni con bloqueo temporal.",
        temporary: "Ninguna cuenta tiene contraseña temporal pendiente.",
      },
      owner: "Propietaria",
      administrator: "Administración",
      blocked: "Bloqueada",
      lockedUntil: (when: string) => `Bloqueo temporal hasta ${when}`,
      mustChange: "Debe cambiar contraseña",
      inactive: "Sin actividad reciente",
      noPassword: "Solo Google",
      sessions: (n: number) =>
        n === 1 ? "1 sesión activa" : `${n} sesiones activas`,
      directGrants: (n: number) =>
        n === 1 ? "1 permiso directo" : `${n} permisos directos`,
      lastActivity: (when: string) => `Última actividad ${when}`,
      noActivity: "Sin actividad registrada",
      edit: "Editar accesos",
      editFor: (name: string) => `Editar los accesos de ${name}`,
      closeSessions: "Cerrar sesiones",
      closeSessionsFor: (name: string) => `Cerrar las sesiones de ${name}`,
      requireChange: "Exigir cambio de contraseña",
      requireChangeFor: (name: string) =>
        `Exigir cambio de contraseña a ${name}`,
      requireChangeTitle: "Exigir cambio de contraseña",
      requireChangeMessage: (name: string) =>
        `${name} deberá definir una contraseña nueva en su próximo ingreso. Quedará registrado en la auditoría.`,
      requireChangeButton: "Exigir cambio",
      requireChangeDone: "Se exigirá el cambio de contraseña.",
      block: "Bloquear",
      blockFor: (name: string) => `Bloquear a ${name}`,
      unblock: "Desbloquear",
      unblockFor: (name: string) => `Desbloquear a ${name}`,
      blockTitle: "Bloquear cuenta",
      blockMessage: (name: string) =>
        `${name} no podrá ingresar y sus sesiones se cerrarán. Quedará registrado en la auditoría.`,
      blockButton: "Bloquear",
      blockDone: "Cuenta bloqueada.",
      unblockTitle: "Desbloquear cuenta",
      unblockMessage: (name: string) =>
        `${name} podrá volver a ingresar. Quedará registrado en la auditoría.`,
      unblockButton: "Desbloquear",
      unblockDone: "Cuenta desbloqueada.",
    },
  },
  audit: {
    category: "Categoría",
    allCategories: "Todas",
    categories: {
      access: "Ingreso y acceso",
      session: "Renovación de sesión",
      admin: "Administración",
      privilege: "Privilegios y denegaciones",
      agents: "Agentes de IA",
    },
    severity: "Gravedad",
    anySeverity: "Todas",
    severityAtLeast: {
      medium: "Media o mayor",
      high: "Alta o mayor",
      critical: "Solo críticas",
    },
    showRoutine: "Incluir renovaciones de sesión",
    showRoutineHint:
      "Por defecto se ocultan las renovaciones automáticas de sesión, que no son acciones de una persona.",
    severityColumn: "Gravedad",
    export: "Exportar CSV",
    exporting: "Exportando…",
    exportHint: (limit: number) =>
      `La exportación aplica los filtros actuales y se limita a ${new Intl.NumberFormat("es-CR").format(limit)} eventos, sin direcciones IP ni detalles.`,
    exportDone: "Exportación lista.",
    exportError: "No se pudo exportar la auditoría.",
    retention: (days: number) => `Los eventos se conservan ${days} días.`,
  },
} as const;
