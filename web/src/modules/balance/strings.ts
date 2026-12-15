/** Todos los textos de Balance, en español de Costa Rica (trato de usted). Ningún componente escribe texto propio. */
export const strings = {
  name: "Balance",
  tagline: "Gastos compartidos, cuentas claras",

  nav: { groups: "Mis grupos", join: "Unirse a un grupo", help: "Ayuda" },

  common: {
    loading: "Cargando…",
    loadFailed: "No pudimos cargar esta información.",
    retry: "Reintentar",
    cancel: "Cancelar",
    save: "Guardar",
    saving: "Guardando…",
    delete: "Eliminar",
    deleting: "Eliminando…",
    previous: "Anterior",
    next: "Siguiente",
    copied: "Copiado",
  },

  errors: {
    generic: "Algo salió mal. Intente de nuevo en unos minutos.",
    network:
      "No hay conexión con el servidor. Revise su conexión e intente de nuevo.",
    notFound:
      "No encontramos lo que busca. Si esperaba verlo, pida a quien administra el grupo el enlace y el código.",
  },

  balance: {
    even: "Está al día",
    credit: "Le deben",
    debit: "Debe",
    youOwe: "Usted debe",
  },

  /** Errores de monto al escribir; cada función recibe los decimales de la moneda. */
  amount: {
    required: () => "Escriba el monto.",
    invalid: () => "Use solo números, con coma o punto para los decimales.",
    not_positive: () => "El monto debe ser mayor que cero.",
    too_large: () => "El monto es demasiado grande.",
    too_many_decimals: (decimals: number) =>
      decimals === 0
        ? "Esta moneda no admite decimales."
        : `Esta moneda admite hasta ${decimals} decimales.`,
  },

  groups: {
    title: "Sus grupos",
    subtitle: "Cuentas claras con quienes comparte gastos.",
    help: "Cómo funciona",
    join: "Tengo un enlace",
    create: "Nuevo grupo",
    search: "Buscar grupo",
    filter: "Filtrar grupos",
    statusAll: "Todos",
    statusOpen: "Abiertos",
    statusClosed: "Cerrados",
    summary: (all: number, open: number) =>
      `${all === 1 ? "1 grupo" : `${all} grupos`} · ${open === 1 ? "1 abierto" : `${open} abiertos`} · ${all - open === 1 ? "1 cerrado" : `${all - open} cerrados`}`,
    filtered: (n: number) =>
      `${n === 1 ? "1 grupo" : `${n} grupos`} con estos filtros`,
    loadFailed: "No pudimos cargar sus grupos.",
    emptyTitle: "Todavía no está en ningún grupo",
    emptyHint:
      "Cree uno para registrar gastos con su gente, o abra el enlace que le enviaron.",
    noMatches: "No encontramos grupos con esa búsqueda.",
    showAll: "Mostrar todos los grupos",
    people: (n: number) => (n === 1 ? "1 persona" : `${n} personas`),
    total: "Total de gastos",
    expenses: (n: number, code: string) =>
      `${n === 1 ? "1 gasto" : `${n} gastos`} · ${code}`,
    members: (names: string) => `Personas: ${names}`,
  },

  group: {
    eyebrow: "Grupo",
    loadFailed: "No pudimos abrir este grupo",
    backToGroups: "Volver a mis grupos",
    openBadge: "Abierto",
    closedBadge: "Cerrado",
    closedNotice: "El grupo está cerrado: solo se puede leer.",
    reopenInSettings: "Reabrir en Ajustes",
    askAdmin: "Pida a quien lo administra que lo reabra.",
    starts: (date: string) => `Inicio ${date}`,
    ends: (date: string) => `Cierre ${date}`,
    roleAdmin: "Administra",
    roleMember: "Miembro",
    invite: "Invitar",
    situation: "Cifras del grupo y su situación",
    kpiTotal: "Total gastado",
    kpiTotalSub: (n: number) =>
      n === 0
        ? "Sin gastos todavía"
        : n === 1
          ? "En 1 gasto registrado"
          : `En ${n} gastos registrados`,
    kpiQuota: "Cuota por persona",
    kpiQuotaShort: "Cuota",
    kpiQuotaSub: (n: number) => `División equitativa entre ${n}`,
    kpiBalance: "Su balance",
    kpiPaid: "Usted pagó",
    navLabel: "Secciones del grupo",
  },

  tabs: {
    summary: "Resumen",
    expenses: "Gastos",
    people: "Personas",
    sheet: "Gestión de gastos",
    settings: "Ajustes",
  },

  newGroup: {
    title: "Crear un grupo",
    description:
      "Usted quedará como administrador y podrá invitar a las demás personas con un enlace y un código.",
    name: "Nombre del grupo",
    nameRequired: "Escriba el nombre del grupo.",
    descriptionLabel: "Descripción (opcional)",
    currency: "Moneda",
    currencyHint: "Todos los gastos del grupo se anotan en esta moneda.",
    timeZone: "Zona horaria",
    timeZoneHint:
      "Define qué día es «hoy» para todo el grupo. Empieza con la zona de tu cuenta y puedes cambiarla ahora o después en los ajustes del grupo.",
    startDate: "Fecha de inicio",
    submit: "Crear grupo",
  },

  join: {
    title: "Unirse a un grupo",
    description:
      "Necesita el enlace y el código de 4 dígitos que le dio quien administra el grupo.",
    link: "Enlace de invitación",
    linkHint: "Pegue aquí el enlace completo que le compartieron.",
    linkDetected:
      "Detectamos el enlace de invitación. Escriba el código para entrar.",
    linkRequired: "Pegue el enlace de invitación.",
    code: "Código de 4 dígitos",
    codeHint: "Solo números.",
    codeRule: "El código tiene exactamente 4 dígitos.",
    submit: "Unirme al grupo",
    joining: "Entrando…",
  },

  summary: {
    breakdown: "Desglose por integrante",
    breakdownHint: "Comparativa frente a la cuota de",
    breakdownList: "Integrantes del grupo",
    adminRole: "Administra",
    paid: "Pagó",
    receives: "Recibe",
    owes: "Debe",
    even: "Al día",
    paidBy: (name: string) => `Gastos pagados por ${name}`,
    nothingPaid: (name: string) => `${name} todavía no pagó ningún gasto.`,
    openExpenses: "Ver en Gastos",
    quotaMark: "La marca vertical de la barra es la cuota.",
    checkTitle: "Comprobación de cuentas",
    checkHint:
      "Totales y verificación de que la liquidación deja a todas las personas en cero.",
    noExpenses:
      "Todavía no hay gastos registrados. Cuando se registren, aquí aparecerá quién le paga a quién.",
    settled:
      "Las cuentas están claras: nadie le debe nada a nadie en este momento.",
  },

  /** Quién paga a quién, con «usted» cuando es la propia persona. */
  transfer: {
    youPay: "Usted paga a",
    paysYou: (from: string) => `${from} le paga a`,
    pays: (from: string) => `${from} paga a`,
    you: "usted",
    direct: "Transferencia directa sugerida",
  },

  expense: {
    newTitle: "Registrar gasto",
    editTitle: "Editar gasto",
    currencyNote: (code: string) =>
      `El monto se anota en ${code}, la moneda del grupo.`,
    payer: "Quién pagó",
    payerMemberHint:
      "Usted solo puede registrar gastos que pagó. Quien administra puede registrar a nombre de otra persona.",
    description: "Descripción",
    category: "Categoría",
    descriptionRule: "La descripción debe tener entre 4 y 500 caracteres.",
    amount: (symbol: string) => `Monto (${symbol})`,
    amountHint: (decimals: number) =>
      decimals === 0
        ? "Solo números enteros."
        : `Con coma o punto, hasta ${decimals} decimales.`,
    date: "Fecha del gasto",
    dateRule: "Escriba una fecha válida.",
  },

  expenses: {
    title: "Gastos del grupo",
    add: "Registrar gasto",
    sheetLink: "Cargar o corregir varios",
    columnDate: "Fecha",
    columnExpense: "Gasto",
    columnAmount: "Monto",
    columnActions: "Acciones",
    showing: (shown: number, total: number) =>
      `Mostrando ${shown} de ${total === 1 ? "1 gasto" : `${total} gastos`}`,
    search: "Buscar",
    filters: "Filtros de gastos",
    category: "Categoría",
    anyCategory: "Todas",
    payer: "Pagó",
    anyone: "Cualquiera",
    from: "Desde",
    to: "Hasta",
    order: "Ordenar por",
    orderNewest: "Más recientes",
    orderOldest: "Más antiguos",
    orderHighest: "Monto, mayor primero",
    orderLowest: "Monto, menor primero",
    clearFilters: "Quitar filtros",
    moreFilters: "Filtros",
    noMatches: "Ningún gasto coincide con los filtros.",
    empty: "Todavía no hay gastos",
    emptyHint: "Cuando alguien registre un gasto aparecerá aquí.",
    count: (n: number) => (n === 1 ? "1 gasto" : `${n} gastos`),
    sum: "suma",
    paidBy: (name: string) => `Pagó ${name}`,
    editAria: (description: string) => `Editar el gasto «${description}»`,
    deleteAria: (description: string) => `Eliminar el gasto «${description}»`,
    page: (page: number, pages: number) => `Página ${page} de ${pages}`,
    deleteTitle: "Eliminar gasto",
    deleteMessage: (description: string) =>
      `Se eliminará «${description}» y se recalcularán los saldos de todo el grupo. Esta acción no se puede deshacer.`,
  },

  balances: {
    total: "Total de gastos",
    totals: "Totales",
    paid: "Total pagado",
    share: "Parte asignada",
    net: "Saldo neto",
    squared: "Cuadra",
    check: "Revisar diferencia",
    explain:
      "El saldo es lo que cada quien pagó menos su parte; lo que unos deben es lo que otros reciben, por eso la suma es siempre cero.",
    extraNote: (n: number) =>
      `El total no se divide exacto: ${n === 1 ? "quedó 1 unidad mínima" : `quedaron ${n} unidades mínimas`} por repartir. Se asignan de una en una a las primeras personas, según el orden en que entraron al grupo.`,
  },

  settle: {
    title: "Liquidación sugerida",
    closedTitle: "Liquidación (grupo cerrado)",
    count: (n: number) => (n === 1 ? "1 pago" : `${n} pagos`),
    moved: "Total que se mueve",
    settledTitle: "Las cuentas están claras",
    notice:
      "Balance no registra pagos: esta lista se recalcula con cada cambio y es la misma para todas las personas del grupo. Haga la transferencia por su banco o SINPE Móvil y avise al grupo.",
    verifyTitle: "Verifique el pago antes de darlo por recibido.",
    verify:
      "Confirme en su propia cuenta que el dinero llegó: un comprobante enviado por chat puede ser falso.",
    copy: "Copiar monto",
    copyAria: (to: string) => `Copiar el monto que usted le paga a ${to}`,
    whyTitle: "Por qué queda saldado",
    whyHint: "Comprobación persona por persona.",
    toReceive: "Por recibir",
    toGive: "Por aportar",
    even: "Al día",
    covered: "Cubierto",
    pending: "Revisar",
  },

  people: {
    title: "Personas del grupo",
    count: (people: number, admins: number, withoutAccount: number) =>
      `${people === 1 ? "1 persona" : `${people} personas`}${withoutAccount > 0 ? ` (${withoutAccount} sin cuenta)` : ""}, ${admins === 1 ? "1 administradora" : `${admins} administradoras`}.`,
    noAccount: "Sin cuenta",
    noAccountSuffix: "(sin cuenta)",
    noAccountRole: "Sin cuenta · la administración registra sus gastos",
    addTitle: "Agregar a alguien sin cuenta",
    addHint:
      "Para quien no usará Pastel, no sabe usarlo o solo espera que le cobren. Cuenta en el reparto y usted puede registrar gastos a su nombre.",
    addLabel: "Nombre de la persona",
    addButton: "Agregar",
    addRequired: "Escriba el nombre de la persona.",
    link: "Asociar con una cuenta",
    linkAria: (name: string) =>
      `Asociar a ${name} con una persona que ya ingresó`,
    linkTitle: (name: string) => `Asociar a ${name}`,
    linkMessage: (name: string) =>
      `Elija a la persona que ingresó con su cuenta. Heredará los gastos de ${name} y ${name} saldrá del grupo.`,
    linkWarning:
      "El reparto se recalcula con una persona menos, porque hoy ambas cuentan por separado. Esta acción no se puede deshacer.",
    linkSelect: "Persona con cuenta",
    linkEmpty:
      "Todavía no hay nadie con cuenta a quien asociar. Invite a la persona con el enlace y el código; cuando ingrese, podrá asociarla aquí.",
    linkConfirm: "Asociar",
    cannotRemoveNoAccount:
      "Tiene gastos a su nombre, así que no se puede quitar. Asóciela con una cuenta o elimine o reasigne primero esos gastos.",
    removeMessageNoAccount: (name: string) =>
      `${name} dejará de figurar en el grupo y el reparto se recalculará sin esa persona.`,
    orderNote:
      "El orden de ingreso decide a quién se asigna cada unidad mínima sobrante.",
    you: "(usted)",
    admin: "Administra el grupo",
    member: "Miembro",
    seeExpenses: "Ver gastos",
    makeAdmin: "Nombrar administrador",
    removeAdmin: "Quitar administración",
    stopAdmin: "Dejar la administración",
    remove: "Quitar",
    removeAria: (name: string) => `Quitar a ${name} del grupo`,
    cannotRemove:
      "Pagó gastos, así que no se puede quitar. Elimine o reasigne primero sus gastos.",
    removeTitle: "Quitar del grupo",
    removeMessage: (name: string) =>
      `${name} dejará de ver el grupo y el reparto se recalculará sin esa persona.`,
    leave: "Salir del grupo",
    leaveTitle: "Salir del grupo",
    leaveMessage:
      "Dejará de ver el grupo. Si vuelve a entrar con el enlace y el código, quedará al final del orden de ingreso.",
    inviteTitle: "Enlace y código de ingreso",
    inviteHint:
      "Quien tenga una cuenta de Pastel con Balance puede entrar con el enlace y el código. No vencen: regenérelos si se filtran. Los miembros no ven esta sección.",
    askTitle: "¿Necesita invitar a alguien?",
    askHint: (admins: string) =>
      `Pida el enlace y el código a quien administra el grupo (${admins}).`,
    code: (digits: string) => `Código de ingreso ${digits}`,
    copyBoth: "Copiar enlace y código",
    bothText: (link: string, code: string) =>
      `Entre al grupo en Balance: ${link}\nCódigo: ${code}`,
    copyLink: "Solo el enlace",
    copyCode: "Solo el código",
    regenerate: "Regenerar",
    regenerateTitle: "Regenerar enlace y código",
    regenerateMessage:
      "El enlace y el código actuales dejarán de servir de inmediato. Las personas que ya están en el grupo no se ven afectadas.",
  },

  sheet: {
    title: "Gestión de gastos",
    noticeAdmin:
      "Edite varios gastos a la vez. Nada se guarda hasta que presione «Guardar cambios»; si una fila tiene un problema, no se guarda ninguna.",
    noticeMember:
      "Aquí ve y edita solo los gastos que usted pagó. Nada se guarda hasta que presione «Guardar cambios».",
    readOnly: "No tiene permiso para modificar gastos.",
    readOnlyClosed: "El grupo está cerrado: la hoja es de solo lectura.",
    fixErrors:
      "Hay filas con problemas. Corríjalas y vuelva a guardar; no se guardó nada.",
    saved: (created: number, updated: number, deleted: number) =>
      `Cambios guardados: ${created} nuevos, ${updated} modificados y ${deleted} eliminados.`,
    addRow: "Agregar fila",
    discard: "Descartar cambios",
    saveAll: "Guardar cambios",
    clean: "Sin cambios pendientes",
    dirty: "Hay cambios sin guardar",
    tableTotal: "Total de la tabla",
    counts: (fresh: number, stored: number) =>
      `${fresh === 1 ? "1 nueva" : `${fresh} nuevas`} · ${stored === 1 ? "1 guardada" : `${stored} guardadas`}`,
    leaveTitle: "Tiene cambios sin guardar",
    leaveMessage:
      "Si sale de la hoja ahora, se pierden los cambios que no ha guardado.",
    leaveConfirm: "Salir sin guardar",
    keepEditing: "Seguir editando",
    empty: "Todavía no hay gastos. Agregue una fila o pegue datos desde Excel.",
    caption: "Hoja de gastos del grupo",
    actions: "Acciones",
    rowLabel: (n: number, field: string) => `Fila ${n}: ${field}`,
    removeRow: (n: number) => `Quitar la fila ${n}`,
    undoRemove: (n: number) => `Deshacer la eliminación de la fila ${n}`,
    pasteTitle: "Pegar desde Excel",
    pasteHint:
      "Una fila por gasto y columnas separadas por tabulador: descripción, monto, fecha (aaaa-mm-dd o dd/mm/aaaa) y, si administra, el nombre de quien pagó y la categoría (opcional; sin ella queda en «Otros»). Los montos no llevan separador de miles.",
    pasteAdd: "Agregar filas pegadas",
  },

  settings: {
    adminOnlyTitle: "Solo para quienes administran",
    adminOnlyHint:
      "Pida a alguien que administre el grupo que cambie estos ajustes.",
    dataTitle: "Datos del grupo",
    saved: "Los cambios se guardaron.",
    timeZoneHint:
      "Es la zona del grupo, igual para todas las personas. Cambiarla no modifica las fechas de los gastos.",
    startDate: (date: string) =>
      `Fecha de inicio: ${date} (no se puede cambiar).`,
    currencyTitle: "Moneda",
    currencyHint:
      "Cambiar la moneda no convierte montos: los mismos números pasan a expresarse en la nueva moneda.",
    changeCurrency: "Cambiar moneda",
    currencyConfirmTitle: "Cambiar la moneda",
    currencyConfirm: (from: string, to: string) =>
      `Todos los montos del grupo pasarán de ${from} a ${to} sin conversión: 100 ${from} serán 100 ${to}. Esto queda en el historial.`,
    stateTitle: "Estado del grupo",
    openText: "El grupo está abierto. Al cerrarlo solo se podrá consultar.",
    closedText:
      "El grupo está cerrado: nadie puede registrar ni cambiar nada hasta que se reabra.",
    close: "Cerrar grupo",
    reopen: "Reabrir grupo",
    closeConfirmTitle: "Cerrar el grupo",
    closeConfirm:
      "Nadie podrá registrar ni cambiar gastos, personas ni ajustes mientras esté cerrado. Podrá reabrirlo cuando quiera.",
    reopenConfirmTitle: "Reabrir el grupo",
    reopenConfirm:
      "El grupo volverá a admitir cambios y se borrará la fecha de cierre. El historial conserva ambos hechos.",
    deleteTitle: "Borrar el grupo",
    deleteHint:
      "Solo se puede borrar un grupo sin gastos. Se eliminan también las personas, el enlace y el código.",
    deleteBlocked: "El grupo tiene gastos. Elimínelos todos antes de borrarlo.",
    delete: "Borrar grupo",
    deleteConfirmTitle: "Borrar el grupo",
    deleteConfirm: (name: string) =>
      `Se borrará «${name}» de forma definitiva. Esta acción no se puede deshacer.`,
    historyTitle: "Historial de cambios",
    historyHint: "Quién hizo qué y cuándo.",
    historyEmpty: "Todavía no hay cambios registrados.",
  },

  history: {
    kinds: {
      "group.created": "creó el grupo",
      "group.updated": "cambió los datos del grupo",
      "group.currency_changed": "cambió la moneda",
      "group.closed": "cerró el grupo",
      "group.reopened": "reabrió el grupo",
      "invitation.regenerated": "regeneró el enlace y el código de ingreso",
      "participant.joined": "ingresó al grupo",
      "participant.added": "agregó a una persona sin cuenta",
      "participant.linked": "asoció a una persona sin cuenta con una cuenta",
      "participant.left": "salió del grupo",
      "participant.removed": "quitó a una persona del grupo",
      "participant.role_changed": "cambió un rol",
      "expense.created": "registró un gasto",
      "expense.updated": "modificó un gasto",
      "expense.deleted": "eliminó un gasto",
    },
  },

  help: {
    title: "Cómo funciona Balance",
    description: "Gastos compartidos sin hojas de cálculo ni cuentas a mano.",
    sections: [
      {
        title: "Partes iguales",
        text: "Cada gasto se reparte en partes iguales entre todas las personas que están en el grupo. Si alguien entra después, el reparto se recalcula para todos los gastos del grupo.",
      },
      {
        title: "Centavos exactos",
        text: "Balance trabaja con la unidad mínima de cada moneda y nunca redondea en silencio. Si el total no se divide exacto, las unidades sobrantes se asignan de una en una a las primeras personas, según el orden en que entraron al grupo.",
      },
      {
        title: "Liquidación sugerida",
        text: "Balance calcula pocos pagos que dejan todas las cuentas saldadas. Es una sugerencia: el dinero se mueve por fuera y Balance no registra pagos.",
      },
      {
        title: "Quién puede qué",
        text: "Quien administra el grupo gestiona todo: personas, ajustes, moneda y todos los gastos. Un miembro registra, edita y elimina solo los gastos que pagó. Un grupo cerrado solo se puede consultar.",
      },
      {
        title: "Personas sin cuenta",
        text: "Quien administra puede agregar a alguien que no usará Pastel y registrar gastos a su nombre. Si después esa persona ingresa con su cuenta, se asocian: la cuenta hereda los gastos y la persona creada sin cuenta sale del grupo.",
      },
      {
        title: "Invitar con enlace y código",
        text: "Para entrar hacen falta el enlace y un código de 4 dígitos, además de una cuenta con acceso a Balance. Quien administra puede regenerarlos cuando quiera; los anteriores dejan de servir de inmediato.",
      },
    ],
  },
} as const;
