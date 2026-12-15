/**
 * Todos los textos del Asistente. Es una app personal: **tuteo**, tono breve y claro (como Brisa y Balance). Los mensajes de
 * error por código viajan en `errors.ts` (carpeta `state`) y reutilizan estos textos.
 */
export const strings = {
  name: "Asistente",
  tagline: "Consulta y gestiona tus apps conversando",
  nav: { chat: "Chat", settings: "Ajustes" },
  title: {
    all: "Todas tus apps",
    app: (app: string) => `Solo ${app}`,
  },
  scope: {
    all: "Todas las apps",
    only: (app: string) => `Solo ${app}`,
  },
  loading: "Cargando…",
  retry: "Reintentar",
  settingsLink: "Ajustes",
  model: (provider: string, model: string) => `${provider} · ${model}`,

  list: {
    title: "Conversaciones",
    new: "Nueva conversación",
    untitled: "Conversación nueva",
    empty: "Aún no tienes conversaciones. Escribe tu primera pregunta.",
    loadFailed: "No pudimos cargar tus conversaciones.",
    more: "Ver más",
    pending: "Espera tu confirmación",
    delete: (title: string) => `Eliminar «${title}»`,
    open: "Volver a las conversaciones",
    yesterday: "Ayer",
  },
  conversation: {
    crumb: "Conversación",
    loadFailed: "No pudimos abrir esta conversación.",
    notFound: "Esta conversación ya no existe.",
    rename: "Renombrar",
    renameTitle: "Renombrar conversación",
    renameLabel: "Título",
    renameHint: (max: number) => `Hasta ${max} caracteres.`,
    renameSave: "Guardar",
    renameSaving: "Guardando…",
    cancel: "Cancelar",
    delete: "Eliminar conversación",
    deleteTitle: "¿Eliminar esta conversación?",
    deleteMessage:
      "Se borran sus mensajes y las acciones que estén esperando tu confirmación. Lo que ya se hizo en tus apps no se deshace.",
    deleteConfirm: "Eliminar",
    deleting: "Eliminando…",
    deleted: "Conversación eliminada.",
    renamed: "Título actualizado.",
  },

  composer: {
    label: "Mensaje para el asistente",
    placeholder: "Escribe tu mensaje…",
    send: "Enviar",
    stop: "Detener",
    counter: (used: number, max: number) =>
      `${used.toLocaleString("es-CR")} de ${max.toLocaleString("es-CR")} caracteres`,
    privacy: (provider: string | null) =>
      provider
        ? `Lo que el chat lea o escriba viaja a tu proveedor (${provider}).`
        : "Lo que el chat lea o escriba viaja a tu proveedor de IA.",
    hint: "Enter envía · Mayús + Enter agrega un salto de línea",
  },
  thread: {
    label: "Conversación",
    you: "Tú",
    assistant: "Asistente",
    typing: "El asistente está escribiendo",
    working: "El asistente está trabajando…",
    toEnd: "Ir al final",
    done: "El asistente terminó.",
    reply: (text: string) => `Respuesta del asistente: ${text}`,
    needsConfirmation: (label: string) =>
      `El asistente pide tu confirmación: ${label}.`,
    stopped: "Detuviste la respuesta.",
    stepLimit:
      "El asistente llegó al máximo de pasos de este turno. Puedes pedirle que continúe.",
  },

  empty: {
    title: "¿En qué te ayudo?",
    description:
      "Consulta, registra o modifica lo que ya puedes hacer en tus apps. Para eliminar algo, siempre te pido confirmación.",
    pick: "Prueba con una de estas ideas (puedes editarla antes de enviar):",
    examples: {
      all: [
        "¿Qué debo hacer hoy?",
        "Hazme un resumen de mi semana",
        "¿Cuánto debo en mis grupos de gastos?",
        "¿Cómo van mis postulaciones?",
      ],
      brisa: [
        "¿Qué tengo pendiente esta semana?",
        "Crea una tarea para mañana: llamar al banco",
        "¿Qué tareas tengo vencidas?",
        "Pasa mis tareas vencidas para hoy",
      ],
      balance: [
        "Anota que pagué la cena",
        "¿Cuánto debo en el grupo del viaje?",
        "Muéstrame los últimos gastos",
        "¿Quién me debe plata?",
      ],
      agora: [
        "¿Qué hay de nuevo hoy?",
        "Muéstrame mis artículos guardados",
        "¿Qué temas sigo?",
        "Resume las noticias del día",
      ],
      cosecha: [
        "¿Qué pedidos tengo pendientes?",
        "Muéstrame los envíos de esta semana",
        "¿Cuánto le debo a cada productor?",
        "¿Qué se vendió esta temporada?",
      ],
      huella: [
        "¿Cómo van mis postulaciones?",
        "Muéstrame las ofertas que tengo guardadas",
        "¿Qué documentos tengo preparados?",
        "Revisa mi perfil público",
      ],
    } as Record<string, string[]>,
  },

  notConfigured: {
    title: "Conecta tu proveedor de IA",
    description:
      "El asistente usa tu propia cuenta con Gemini, OpenAI o Anthropic. Elige el proveedor, el modelo y pega tu clave una sola vez.",
    action: "Ir a Ajustes",
  },
  noTools: (app: string) =>
    `El asistente no tiene herramientas disponibles para ${app} con tu cuenta. Puedes usar el chat de todas las apps.`,

  tool: {
    app: (app: string) => `App: ${app}`,
    status: {
      running: "Ejecutando",
      ok: "Listo",
      error: "Con error",
      denied: "Denegada",
      pending_confirmation: "Esperando tu confirmación",
      rejected: "Cancelada",
      expired: "Venció",
      interrupted: "Interrumpida",
    },
    showDetails: "Ver datos",
    hideDetails: "Ocultar datos",
    noArguments: "Sin datos.",
    requested: "Lo que se pidió",
    obtained: "Lo que se obtuvo",
    loadingData: "Cargando los datos…",
    dataUnavailable: "No hay datos guardados de este paso.",
    truncated: "El resultado era muy largo y se muestra recortado.",
    showMore: (count: number) => `Mostrar más (${count})`,
    emptyList: "Sin elementos.",
    item: (position: number) => `Elemento ${position}`,
    fields: {
      id: "Id",
      title: "Título",
      name: "Nombre",
      description: "Descripción",
      notes: "Notas",
      status: "Estado",
      priority: "Prioridad",
      dueDate: "Vence",
      date: "Fecha",
      createdAt: "Creado",
      updatedAt: "Actualizado",
      completedAt: "Completado",
      amount: "Monto",
      total: "Total",
      totalCount: "Total",
      count: "Cantidad",
      page: "Página",
      pageSize: "Por página",
      items: "Elementos",
      currency: "Moneda",
      category: "Categoría",
      tags: "Etiquetas",
      type: "Tipo",
      email: "Correo",
      message: "Mensaje",
      error: "Error",
      code: "Código",
      done: "Hecho",
      from: "Desde",
      to: "Hasta",
      month: "Mes",
      year: "Año",
      app: "App",
      query: "Búsqueda",
      search: "Búsqueda",
      limit: "Límite",
      content: "Contenido",
      body: "Contenido",
      color: "Color",
      balance: "Saldo",
      paid: "Pagado",
      price: "Precio",
      quantity: "Cantidad",
      unit: "Unidad",
      location: "Lugar",
      url: "Enlace",
      phone: "Teléfono",
    } as Record<string, string>,
    undo: "Deshacer",
    undoing: "Deshaciendo…",
    undone: "Se deshizo.",
    undoFailed: "No se pudo deshacer.",
    yes: "Sí",
    no: "No",
  },

  confirm: {
    title: "Confirma esta acción",
    intro: (label: string, app: string) =>
      `El asistente quiere: ${label} (${app}).`,
    affects: "Esto es lo que se va a usar:",
    deleteWarning: "Eliminar no siempre se puede deshacer.",
    confirm: "Confirmar",
    cancel: "Cancelar",
    working: "Procesando…",
    expiresAt: (time: string) => `Vence a las ${time}`,
    expired:
      "Esta confirmación venció. Pídele de nuevo al asistente que lo haga.",
    approved: "Confirmaste esta acción.",
    rejected: "Cancelaste esta acción. No se hizo ningún cambio.",
    announceApproved: "Acción confirmada.",
    announceRejected: "Acción cancelada.",
  },

  privacy: {
    title: "Privacidad y costo",
    body: "Lo que el chat lea o escriba en tus apps viaja a tu proveedor de IA para generar la respuesta. El uso se cobra en tu cuenta con ese proveedor, no en Pastel.",
    key: "Tu clave se guarda cifrada y no se vuelve a mostrar: solo puedes reemplazarla o borrarla.",
  },

  settings: {
    title: "Ajustes del asistente",
    description: "Conecta tu proveedor de IA con tu propio modelo y tu clave.",
    provider: "Proveedor",
    providerPlaceholder: "Elige un proveedor",
    model: "Modelo",
    modelHint:
      "Elige uno de la lista o escribe el nombre exacto de otro modelo válido.",
    modelsLoaded: (n: number) =>
      n === 1 ? "1 modelo disponible." : `${n} modelos disponibles.`,
    key: "Clave del proveedor",
    keyHint:
      "Pega tu clave. Solo se envía al guardarla o probarla y nunca vuelve a mostrarse.",
    keyHintSaved:
      "Déjalo vacío para conservar la clave guardada, o pega otra para reemplazarla.",
    keyHintProviderChanged:
      "Cambiaste de proveedor: pega la clave de este proveedor.",
    keySaved: "Clave guardada",
    keyMissing: "Sin clave",
    keyDelete: "Borrar clave",
    keyDeleteTitle: "¿Borrar tu clave?",
    keyDeleteMessage:
      "El asistente dejará de funcionar hasta que guardes una clave nueva.",
    keyDeleteConfirm: "Borrar clave",
    keyDeleted: "Clave borrada.",
    test: "Probar clave y cargar modelos",
    testing: "Probando…",
    save: "Guardar",
    saving: "Guardando…",
    saved: "Ajustes guardados.",
    needProvider: "Elige un proveedor.",
    needModel: "Indica un modelo.",
    needKey: "Pega la clave de este proveedor.",
    needKeyToTest: "Pega una clave para probarla.",
    current: "Configuración actual",
    notConfigured: "Todavía no está configurado.",
    toChat: "Ir al chat",
  },

  errors: {
    network:
      "No hay conexión con el servidor. Revisa tu red e inténtalo de nuevo.",
    generic:
      "Algo salió mal. Inténtalo de nuevo; si sigue igual, avisa a administración.",
    interrupted:
      "Se cortó la conexión antes de terminar la respuesta. Lo que alcanzó a completarse quedó guardado.",
    settingsAction: "Ir a Ajustes",
  },
} as const;
