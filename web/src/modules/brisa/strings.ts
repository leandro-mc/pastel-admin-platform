import { plural, type Priority } from "./domain/dates";

/**
 * Todos los textos de Brisa. Es una app personal: **tuteo**, tono cálido y sin culpa (excepción del
 * propietario a la regla general de usted, `docs/modules/BRISA.md` §6). Los textos originales de Android se conservan; los
 * nuevos de la web (búsqueda, validaciones, errores, confirmación al cerrar) usan el mismo tono.
 */
export const priorityNames: Record<Priority, string> = {
  LOW: "Baja",
  MEDIUM: "Media",
  HIGH: "Alta",
};

export const strings = {
  name: "Brisa",
  tagline: "Pendientes del día a día",
  pending: (n: number) => plural(n, "pendiente", "pendientes"),

  nav: {
    week: "Semana",
    month: "Mes",
    overdue: "Vencidas",
    deadlines: "Fechas límite",
    import: "Importar tareas",
    settings: "Configuración",
  },
  newTask: "Nueva tarea",

  week: {
    title: "Tu semana",
    description:
      "Un día a la vez. Aquí tienes tus pendientes para avanzar a tu ritmo.",
    toDo: "por hacer",
    doneCount: (n: number) => (n === 1 ? "hecha" : "hechas"),
    total: "en total",
    goToday: "Ir a hoy",
    dayBack: "Un día atrás",
    dayForward: "Un día adelante",
    carousel: "Carrusel de días",
    summary: (open: number, done: number) =>
      `${open} por hacer · ${plural(done, "hecha", "hechas")}`,
    swipe: "Desliza para explorar cada día",
    hint: "Arrastra, usa el trackpad o Shift + rueda para recorrer los días. También puedes usar las flechas o tocar «+» para crear una tarea en esa fecha.",
    today: "HOY",
    tasks: (n: number) => plural(n, "tarea", "tareas"),
    none: "Sin tareas",
    done: "HECHAS",
    createFor: (date: string) => `Crear tarea para el ${date}`,
  },

  month: {
    title: "Tu calendario",
    hint: "Elige un día para ver sus pendientes.",
    previous: "Mes anterior",
    next: "Mes siguiente",
    tasks: (n: number) => plural(n, "tarea", "tareas"),
    total: (n: number) => `${plural(n, "tarea", "tareas")} este mes`,
    footer: "Elige un día para abrir su semana.",
    today: "HOY",
    openDay: (date: string, count: string) =>
      `${date}: ${count}. Ver en Semana`,
  },

  overdue: {
    title: "Pendientes atrasados",
    description:
      "Puedes mover cualquier tarea a otro día sin perder sus detalles.",
    count: (n: number) =>
      n === 0 ? "Todo al día" : plural(n, "tarea", "tareas"),
    order: "Ordenadas por vencimiento y prioridad.",
    tag: "VENCIDAS",
    emptyTitle: "Vas al día",
    emptyDescription: "No tienes tareas pendientes de días anteriores.",
    scheduledFor: "PROGRAMADA PARA",
  },

  deadlines: {
    title: "Fechas límite",
    description: "Las fechas más próximas aparecen primero.",
    count: (n: number) => plural(n, "fecha límite", "fechas límite"),
    order: "Pendientes primero; las hechas quedan al final.",
    tag: "POR FECHA",
    emptyTitle: "Sin fechas límite",
    emptyDescription:
      "Cuando una tarea tenga fecha límite, aparecerá aquí en orden de vencimiento.",
    label: "FECHA LÍMITE",
    overdueLabel: "VENCIDA",
  },

  task: {
    done: "Hecha",
    open: "Por hacer",
    overdue: "Vencida",
    deadline: (date: string) => `Límite ${date}`,
    priorityPrefix: "Prioridad",
    priority: (p: Priority) => `Prioridad ${priorityNames[p].toLowerCase()}`,
    markDone: (title: string) => `Marcar «${title}» como hecha`,
    markOpen: (title: string) => `Marcar «${title}» como pendiente`,
    edit: (title: string) => `Abrir «${title}»`,
    editNamed: (title: string) => `Editar «${title}»`,
    editShort: "Editar",
    complete: "Marcar hecha",
    reopen: "Reabrir",
  },

  editor: {
    titleNew: "Una nueva tarea",
    titleEdit: "Tu tarea",
    subtitleNew: "Dale un lugar en tu día.",
    subtitleEdit: "Ajusta los detalles a tu ritmo.",
    titleLabel: "¿Qué necesitas hacer?",
    titlePlaceholder: "Ej. Preparar la presentación",
    titleHint:
      "Solo el título es obligatorio. Guarda una cosa pequeña para empezar.",
    notesLabel: "Notas (opcional)",
    notesPlaceholder: "Añade un poco más de contexto…",
    counter: (used: number, max: number) => `${used}/${max}`,
    dayLabel: "Día de la tarea",
    dayHint: (date: string) =>
      `${date}. No puede quedar después de la fecha límite.`,
    priorityLabel: "Prioridad",
    colorLabel: "Color de la tarjeta",
    colorHint: "Tonos suaves que puedes cambiar cuando quieras.",
    dueLabel: "Fecha límite",
    dueAdd: "Añadir fecha límite",
    dueHint: "Opcional, para no perderla de vista.",
    markDone: "Marcar como hecha",
    markOpen: "Marcar como pendiente",
    cancel: "Cancelar",
    save: "Guardar",
    saving: "Guardando…",
    delete: "Eliminar tarea",
    discardTitle: "¿Descartar lo que escribiste?",
    discardDescription: "Si cierras ahora, no se guardará lo que escribiste.",
    discardConfirm: "Descartar",
    discardKeep: "Seguir editando",
    deleteTitle: "¿Eliminar esta tarea?",
    deleteDescription: "Podrás deshacerlo durante unos segundos.",
    deleteConfirm: "Eliminar",
    deleteKeep: "Conservar",
  },

  search: {
    open: "Buscar tareas",
    label: "Buscar tareas",
    description: "Busca en tus títulos y notas, aunque escribas sin tildes.",
    placeholder: "¿Qué necesitas encontrar?",
    hint: "Escribe para ver tus tareas abiertas y hechas.",
    none: "No encontramos esa tarea. Prueba con otra palabra del título o de las notas.",
    results: (n: number) => plural(n, "resultado", "resultados"),
  },

  undo: {
    action: "Deshacer",
    completed: "Marcaste la tarea como hecha.",
    reopened: "Volviste a abrir la tarea.",
    deleted: "Eliminaste la tarea.",
    undone: "Listo, lo deshicimos.",
    dismiss: "Cerrar aviso",
  },

  states: {
    loading: "Cargando tus tareas…",
    errorTitle: "No pudimos cargar tus tareas",
    errorDescription: "Revisa tu conexión e inténtalo de nuevo.",
    retry: "Reintentar",
    firstTitle: "Empieza con una sola tarea",
    firstDescription:
      "Escribe qué necesitas hacer y listo: Brisa le pone prioridad media y un color suave, y la deja en hoy. Lo demás lo puedes ajustar cuando quieras.",
    firstAction: "Crear mi primera tarea",
  },

  import: {
    title: "Importar tareas",
    description: "Trae tus tareas de Brisa sin duplicarlas ni perder datos.",
    sourceTitle: "Importa un archivo JSON",
    sourceHint:
      "Acepta la lista de tareas de la app o un archivo «brisa-export». Primero se revisa todo: nada se guarda hasta que lo confirmes.",
    drop: "Selecciona o arrastra el archivo de tus tareas",
    choose: "Elegir archivo",
    paste: "O pega aquí el contenido JSON",
    check: "Revisar y ver resumen",
    rulesTitle: "Importación segura",
    rules: [
      [
        "Todo o nada",
        "con una sola fecha o registro inválido no se importa ninguno.",
      ],
      [
        "Sin duplicados",
        "se conserva el identificador original; volver a importar no crea copias.",
      ],
      [
        "Sin sobrescribir",
        "una tarea que ya existe con otro contenido se omite y se informa.",
      ],
      [
        "Reversible",
        "puedes revertir una importación; las tareas que editaste se conservan.",
      ],
    ],
    reading: "Revisando tu archivo…",
    readError: "No pudimos leer ese archivo. Elige otro e inténtalo de nuevo.",
    tooBig: "Ese archivo es demasiado grande. Elige uno de hasta 10 MB.",
    rejectedTitle: "No se importó nada",
    rejectedDescription:
      "Encontramos problemas en el archivo. Corrígelos y vuelve a intentarlo: o se importa todo, o nada.",
    previewTitle: "Vista previa",
    statRecords: "Registros",
    statOpen: "Abiertas",
    statDone: "Hechas",
    statDeadline: "Con fecha límite",
    range: (from: string, to: string) =>
      `Días asignados: del ${from} al ${to}.`,
    toCreate: (n: number) =>
      `${plural(n, "tarea nueva", "tareas nuevas")} para importar.`,
    existing: (n: number) =>
      `${plural(n, "tarea ya existía", "tareas ya existían")} con el mismo contenido y no cambiará.`,
    differences: (n: number) =>
      `${plural(n, "tarea ya existía", "tareas ya existían")} con diferencias: se omitirá para no pisar tus cambios.`,
    nothingNew: "No hay tareas nuevas que importar.",
    confirm: (n: number) => `Importar ${plural(n, "tarea", "tareas")}`,
    importing: "Importando…",
    warningsTitle: "Avisos",
    skippedTitle: "Omitidas",
    errorsTitle: "Qué corregir",
    row: (n: number) => `Fila ${n}`,
    doneTitle: (n: number) =>
      `Listo, importamos ${plural(n, "tarea", "tareas")}.`,
    doneDescription:
      "Ya las ves en tu semana. Si algo no era lo que esperabas, puedes revertir la importación.",
    revert: "Revertir esta importación",
    revertShort: "Revertir",
    reverting: "Revirtiendo…",
    revertTitle: "¿Revertir esta importación?",
    revertDescription:
      "Quitaremos las tareas que importaste y no editaste después. Las que ya editaste se quedan.",
    revertConfirm: "Revertir",
    revertKeep: "Conservar",
    reverted: (reverted: number, kept: number) =>
      kept === 0
        ? `Listo, quitamos ${plural(reverted, "tarea", "tareas")}.`
        : `Listo, quitamos ${plural(reverted, "tarea", "tareas")}. ${plural(kept, "se conservó", "se conservaron")} porque las editaste.`,
    recentTitle: "Importaciones recientes",
    recentEmpty: "Todavía no has importado nada.",
    recentItem: (date: string, count: number) =>
      `${date} · ${plural(count, "tarea", "tareas")}`,
    recentReverted: "Revertida",
  },

  settings: {
    title: "Configuración",
    description:
      "Ajusta Brisa para que acompañe tu ritmo y tu forma de organizarte.",
    timeZoneTitle: "Fecha y zona horaria",
    timeZoneDescription:
      "Brisa trabaja con días completos. Tu zona horaria define cuándo empieza «hoy» y cuándo avanzan las tareas con fecha límite.",
    timeZoneLabel: "Tu zona horaria",
    timeZoneNow: (date: string) =>
      `Para ti hoy es ${date}. Cambiar la zona no modifica las fechas guardadas.`,
    save: "Guardar zona horaria",
    saving: "Guardando…",
    saved: "Listo, guardamos tu zona horaria.",
    appearanceTitle: "Lectura y apariencia",
    appearanceDescription:
      "Elige un tamaño de texto cómodo y cómo quieres ver Brisa. Se aplica al momento.",
    themeTitle: "Tema",
    themeLight: "Claro",
    themeDark: "Oscuro",
    textSizeTitle: "Tamaño del texto",
    textSizes: {
      small: "Pequeño",
      normal: "Normal",
      large: "Grande",
      xlarge: "Muy grande",
    },
    aboutTitle: "Sobre Brisa",
    about:
      "Un pendiente a la vez, con calma. Brisa no maneja horas del día, tareas repetidas, recordatorios ni notificaciones.",
  },

  errors: {
    generic: "Algo no salió como esperábamos. Inténtalo de nuevo.",
    network:
      "No hay conexión con el servidor. Revisa tu red e inténtalo de nuevo.",
  },
} as const;

/** Nombres de los 10 colores de tarjeta, en el orden de la paleta (`Domain/TaskPalette.cs`). */
export const taskPalette = [
  { name: "Salvia", hex: "#DDE8D5" },
  { name: "Cielo", hex: "#DCEAF4" },
  { name: "Mantequilla", hex: "#F5E9B9" },
  { name: "Durazno", hex: "#F6DDCE" },
  { name: "Menta", hex: "#D4E9E1" },
  { name: "Arena", hex: "#E9E2D2" },
  { name: "Agua", hex: "#D1E7E5" },
  { name: "Coral suave", hex: "#F3D5C8" },
  { name: "Pistacho", hex: "#E5EDC8" },
  { name: "Azul bruma", hex: "#D7E4F0" },
] as const;

/** Color del punto de cada prioridad (ficha §6). Nunca va solo: siempre con el texto. */
export const priorityDot: Record<Priority, string> = {
  HIGH: "#C8755A",
  MEDIUM: "#B79A40",
  LOW: "#7D9A6D",
};
