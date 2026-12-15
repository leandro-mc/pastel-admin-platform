/** Textos de Respaldos y Almacenamiento (español de Costa Rica, trato de usted). */
export const operationsStrings = {
  tabs: {
    backups: "Respaldos",
    storage: "Almacenamiento",
  },
  common: {
    loading: "Cargando…",
    retry: "Reintentar",
    refresh: "Actualizar",
    loadError: "No se pudo cargar la información.",
    saveError:
      "No se pudieron guardar los cambios. Intente de nuevo; si continúa, comparta el código de soporte.",
    notAvailable: "No disponible",
    none: "—",
  },
  backups: {
    title: "Respaldos",
    subtitle:
      "Copias cifradas de la base de datos. Elija cada cuánto se hacen; el resto es automático.",
    readOnly:
      "Su cuenta puede ver los respaldos, pero no cambiar su configuración.",
    status: {
      title: "Estado",
      lastSuccess: "Último respaldo correcto",
      lastSuccessDetail: (age: string, size: string, duration: string) =>
        `${age} · ${size} · ${duration}`,
      noSuccess: "Todavía no hay ningún respaldo correcto registrado.",
      lastRun: "Último intento",
      next: "Próximo respaldo",
      nextEstimate: (when: string) => `${when} (hora de Costa Rica)`,
      nextNote:
        "Es una estimación: GitHub puede demorar unos minutos los ciclos programados.",
      nextNone:
        "Ninguno programado: los respaldos automáticos están desactivados.",
      nextRequested: "En el próximo ciclo del flujo (pedido en espera).",
      frequency: "Frecuencia vigente",
      retention: "Se conservan",
      retentionValue: (days: number) =>
        days === 365 ? "1 año" : `${days} días`,
    },
    health: {
      ok: "Al día",
      never: "Sin respaldos",
      stale: "Atrasado",
      failing: "Fallando",
      disabled: "Desactivado",
      okText: (age: string) => `El último respaldo correcto se hizo ${age}.`,
      neverText:
        "Todavía no hay ningún respaldo correcto registrado. Si acaba de activar esta pantalla, el primero se hará en el próximo ciclo; si ya debería haber uno, revise el flujo «Backup» en GitHub Actions.",
      staleText: (age: string, hours: number) =>
        `El último respaldo correcto se hizo ${age}, más del doble de la frecuencia elegida (${hours} h). Revise el flujo «Backup» en GitHub Actions: puede estar fallando o suspendido (GitHub pausa los flujos programados de un repositorio sin actividad durante 60 días).`,
      failingText: (age: string) =>
        `El último intento falló y todavía no hay uno correcto posterior (último correcto: ${age}). Se reintenta automáticamente pasadas 3 horas.`,
      disabledText:
        "Los respaldos automáticos están desactivados. Solo se hacen los que se piden aquí o desde GitHub Actions, y los previos a cada despliegue.",
    },
    form: {
      title: "Frecuencia y retención",
      frequency: "Frecuencia",
      frequencyHint: "Cada cuánto se hace un respaldo automático.",
      hour: "Hora de referencia",
      hourHint:
        "Los ciclos se alinean a esta hora (en UTC; entre paréntesis, la hora de Costa Rica).",
      retention: "Cuánto se conservan",
      retentionHint:
        "Se conservan todos los respaldos de este periodo y, de los meses anteriores, el último de cada mes.",
      preview: (when: string) =>
        `Con esta configuración, el próximo ciclo programado correría el ${when} (hora de Costa Rica).`,
      previewNone:
        "Con esta configuración no se harán respaldos automáticos (los pedidos desde aquí se siguen atendiendo).",
      effect:
        "Los cambios se aplican en el próximo ciclo del flujo, que corre cada 5 horas (00:17, 05:17, 10:17, 15:17 y 20:17 UTC), y no mueven los respaldos ya hechos. Una retención menor borra respaldos antiguos al terminar el siguiente respaldo.",
      save: "Guardar cambios",
      saving: "Guardando…",
      saved: "Configuración guardada.",
      unchanged: "No hay cambios por guardar.",
      frequencies: {
        every_6h: "Cada 6 horas",
        every_12h: "Cada 12 horas",
        daily: "Todos los días",
        weekly: "Una vez por semana (domingo)",
        disabled: "Desactivado",
      } as Record<string, string>,
      retentions: (days: number) => (days === 365 ? "1 año" : `${days} días`),
    },
    request: {
      title: "Pedir un respaldo ahora",
      body: "No se hace al instante: se marca la solicitud y el flujo la atiende en su próximo ciclo (cada 5 horas: 00:17, 05:17, 10:17, 15:17 y 20:17 UTC), así que puede tardar hasta unas 5 horas. GitHub puede demorar unos minutos más; después, el respaldo tarda lo que tarde la copia.",
      button: "Pedir respaldo ahora",
      requesting: "Pidiendo…",
      pending: (when: string) =>
        `Respaldo pedido el ${when} (hora de Costa Rica). Está en espera del próximo ciclo; no hace falta pedirlo de nuevo.`,
      done: "Respaldo pedido. Se hará en el próximo ciclo del flujo.",
    },
    history: {
      title: "Historial",
      empty:
        "Todavía no hay respaldos en el historial. Los respaldos hechos antes de activar esta pantalla no aparecen aquí.",
      success: "Correcto",
      failed: "Fallido",
      labels: {
        programado: "Programado",
        solicitado: "Pedido desde aquí",
        manual: "Manual",
        "pre-deploy": "Antes de un despliegue",
        otro: "Otro",
      } as Record<string, string>,
      stages: {
        connect_failed: "No se pudo conectar con la base de datos",
        dump_failed: "Falló la copia de la base de datos",
        too_small: "La copia salió vacía o demasiado pequeña y se descartó",
        upload_failed: "No se pudo guardar la copia cifrada",
        unknown: "Falló por una causa no identificada",
      } as Record<string, string>,
      size: "Tamaño",
      duration: "Duración",
      listLabel: "Historial de respaldos",
    },
  },
  storage: {
    title: "Almacenamiento",
    subtitle:
      "Cuánto ocupa la base de datos y qué aplicación usa cada parte. Solo lectura: nada de lo que ve aquí se puede modificar.",
    usage: {
      title: "Uso de la base de datos",
      of: (used: string, limit: string) => `${used} de ${limit}`,
      meterLabel: "Uso de la base de datos frente al límite",
      markers: (warning: number, critical: number) =>
        `Aviso desde ${warning} % · Crítico desde ${critical} %`,
      limitDefault: "Límite del plan gratuito de Neon.",
      limitCustom: "Límite configurado en el servidor.",
      limitHow:
        "Se cambia con la variable de entorno Identity__Storage__LimitBytes (en bytes) y reiniciando.",
      unknown: "No se pudo leer el tamaño de la base de datos.",
      levels: {
        normal: "Normal",
        warning: "Atención",
        critical: "Crítico",
        unknown: "Sin datos",
      } as Record<string, string>,
      levelText: {
        normal: (percent: string) =>
          `La base usa ${percent} del límite. No requiere acción.`,
        warning: (percent: string) =>
          `La base usa ${percent} del límite. Conviene revisar qué crece y limpiar lo que ya no se use antes de llegar al tope.`,
        critical: (percent: string) =>
          `La base usa ${percent} del límite. Al llegar al tope el servicio de base de datos puede dejar de aceptar escrituras: actúe pronto.`,
      } as Record<string, (percent: string) => string>,
    },
    issues: {
      permissionDatabase:
        "El usuario de la base de datos no tiene permiso para leer el tamaño total. Se muestra lo que sí se pudo leer.",
      permissionSchemas:
        "El usuario de la base de datos no tiene permiso para leer el detalle por aplicación. Se muestra lo que sí se pudo leer.",
      unavailableDatabase:
        "No se pudo leer el tamaño total de la base de datos en este momento. Intente actualizar en un minuto.",
      unavailableSchemas:
        "No se pudo leer el detalle por aplicación en este momento. Intente actualizar en un minuto.",
    },
    schemas: {
      title: "Por aplicación",
      subtitle:
        "Cada aplicación tiene su propio esquema dentro de la misma base de datos.",
      listLabel: "Tamaño por aplicación",
      empty: "No hay detalle por aplicación disponible.",
      share: (percent: string) => `${percent} de la base`,
      breakdown: (table: string, index: string, toast: string) =>
        `Tablas ${table} · Índices ${index} · TOAST ${toast}`,
      rows: (rows: string, tables: number) =>
        `≈ ${rows} filas en ${tables} ${tables === 1 ? "tabla" : "tablas"}`,
      growth: (change: string, days: number) =>
        `${change} en los últimos ${days} días`,
      topTables: "Tablas más grandes",
      topTablesRows: (rows: string) => `≈ ${rows} filas`,
      kinds: {
        app: "Aplicación",
        public: "Esquema público",
        other: "Otro esquema",
      } as Record<string, string>,
      other: (size: string) =>
        `Fuera de estos esquemas (catálogo del sistema, registro de transacciones y otros): ${size}.`,
    },
    parts: {
      title: "De qué está hecho",
      listLabel: "Composición del almacenamiento",
      table: "Tablas",
      index: "Índices",
      toast: "TOAST (valores largos)",
      hint: "Tablas: los datos. Índices: aceleran las búsquedas. TOAST: columnas con textos o JSON largos, guardadas aparte.",
    },
    growth: {
      title: "Crecimiento",
      insufficient:
        "Todavía no hay suficientes días de datos para estimar la tendencia (se guarda una medida al día; hacen falta al menos 3 días).",
      stable: "El tamaño se mantiene estable.",
      shrinking: (perDay: string) =>
        `El tamaño está bajando: unos ${perDay} menos por día.`,
      growing: (perDay: string) => `El tamaño crece unos ${perDay} por día.`,
      projection: (day: string, days: number) =>
        days === 0
          ? "La base ya está en el límite."
          : `Al ritmo actual llegaría al límite el ${day} (en ${days} ${days === 1 ? "día" : "días"}).`,
      noRisk:
        "Al ritmo actual no se prevé llegar al límite en los próximos 10 años.",
      basis: (days: number) =>
        `Estimación lineal con las medidas de los últimos ${days} días.`,
      chartLabel: (from: string, to: string, first: string, last: string) =>
        `Tamaño de la base de datos: ${first} el ${from} y ${last} el ${to}.`,
      data: "Ver los datos del gráfico",
      dataDate: "Día",
      dataSize: "Tamaño",
      min: "mínimo",
      max: "máximo",
    },
    footer: {
      estimates:
        "Los tamaños salen del catálogo de PostgreSQL y las filas son estimaciones del planificador; coinciden con lo que factura el proveedor con pequeñas diferencias. La lectura se guarda un minuto.",
      generated: (when: string) => `Leído el ${when} (hora de Costa Rica).`,
    },
  },
} as const;
