/** Las acciones sobre el prompt, iguales en el importador de investigaciones y en el de noticias. */
const promptActions = {
  copy: "Copiar",
  copied: "Prompt copiado.",
  copyFailed: "No se pudo copiar. Descárguelo o selecciónelo a mano.",
  downloadMd: "Descargar .md",
  downloadTxt: "Descargar .txt",
  showPrompt: "Ver el prompt completo",
  promptLabel: "Texto del prompt",
} as const;

/** Textos de Ágora. Voz de la interfaz: trato de usted (AG-TXT-01); el voseo solo si el propietario lo pide. */
export const strings = {
  name: "Ágora",
  tagline: "Divulgación humanística y de actualidad",

  nav: {
    home: "Inicio",
    explore: "Explorar",
    news: "Actualidad",
    saved: "Guardados",
    standards: "Estándares editoriales",
    editorial: "Panel editorial",
  },

  common: {
    loading: "Cargando…",
    retry: "Intentar de nuevo",
    errorTitle: "No pudimos cargar esta sección",
    errorFallback: "Ocurrió un problema. Intente de nuevo en un momento.",
    back: "Volver",
    previous: "Anterior",
    next: "Siguiente",
    pageOf: (page: number, total: number) => `Página ${page} de ${total}`,
    pieces: (count: number) => (count === 1 ? "1 pieza" : `${count} piezas`),
    readingMinutes: (minutes: number) => `${minutes} min de lectura`,
    by: (name: string) => `Por ${name}`,
    published: (date: string) => `Publicada el ${date}`,
    updated: (date: string) => `Actualizada el ${date}`,
    signIn: "Iniciar sesión",
    noPermission:
      "Su cuenta todavía no tiene habilitada esta acción. Pida acceso al equipo de Ágora.",
  },

  home: {
    eyebrow: "Hoy en 5 minutos",
    title: "Lo esencial de hoy, sin prisa",
    totalTime: (minutes: number) => `Lectura total aproximada: ${minutes} min.`,
    emptyTitle: "Ágora todavía no tiene piezas publicadas",
    emptyDescription: "Cuando se publique la primera, aparecerá aquí.",
    endTitle: "Está al día",
    orderNote:
      "El inicio muestra primero lo publicado en los últimos 3 días y luego lo anterior, en otro orden cada vez que se carga; lo que ya leyó queda al final. Para verlo todo por fecha, use Explorar.",
    exploreCta: "Explorar por tema",
  },

  calm: {
    label: "Modo calma",
    hint: "Oculta la actualidad y deja solo lo esencial.",
    on: "Modo calma activado",
    off: "Modo calma desactivado",
  },

  seal: {
    verified: "Verificado",
    verifiedBy: (names: string, date: string) =>
      `Verificado por ${names} el ${date}`,
    pending: "Pendiente de verificación",
    modified: "Modificada tras la verificación",
    pendingShort: "Pendiente",
    modifiedShort: "Modificada",
    progress: (current: number, required: number) =>
      `${current} de ${required} verificaciones necesarias`,
    explainVerified:
      "Una persona revisora distinta de quien escribió la pieza comprobó lo que indica el alcance de la verificación.",
    explainPending:
      "Todavía no la revisó otra persona. Lea las fuentes y forme su propio criterio.",
    explainModified:
      "El contenido cambió después de la última verificación. La pieza volvió a la cola de revisión.",
  },

  contentType: {
    facts: "Hechos",
    analysis: "Análisis",
    opinion: "Opinión",
    factsHint: "Información comprobable, con sus fuentes.",
    analysisHint: "Interpretación de hechos, con sus supuestos a la vista.",
    opinionHint: "Punto de vista de quien escribe; no es un hecho.",
  },

  article: {
    tabTitle: "Publicación",
    notFoundTitle: "No encontramos esa pieza",
    notFoundDescription:
      "Puede que se haya despublicado o que el enlace esté incompleto.",
    summary: "En 20 segundos",
    known: "Lo que se sabe",
    unknown: "Lo que no se sabe",
    why: "Por qué importa",
    video: "Video",
    body: "Lectura completa",
    sources: "Fuentes",
    sourcesMissing: "Esta pieza no lista fuentes.",
    openSource: "Abrir fuente",
    sourceKinds: {
      official: "Fuente oficial",
      press: "Prensa",
      academic: "Académica",
      document: "Documento",
      other: "Otra",
    },
    previousVersion: "Versión anterior",
    tagsLabel: "Etiquetas",
    howWeKnow: "Cómo sabemos esto",
    scope: "Alcance de la verificación",
    note: "Nota de la persona revisora",
    verificationBy: (name: string, date: string) => `${name}, el ${date}`,
    corrections: "Correcciones",
    correctedOn: (date: string) => `Corregida el ${date}`,
    seriesPart: (name: string, order: number | null) =>
      order === null ? `Serie: ${name}` : `Serie: ${name} · parte ${order}`,
    standardsLink: "Cómo trabajamos y cómo corregimos",
    save: "Guardar",
    saved: "Guardada",
    unsave: "Quitar de guardados",
    helped: "Me ayudó",
    helpedOn: "Le ayudó",
    moreSources: "Faltan fuentes",
    moreSourcesOn: "Pidió más fuentes",
    reactionThanks: "Anotado. Puede quitarlo tocando de nuevo.",
    reportCounter: (n: number, min: number, max: number) =>
      `Escriba al menos ${min} caracteres · ${n} de ${max}`,
    reportTooShort: (min: number) =>
      `Cuéntelo con un poco más de detalle: al menos ${min} caracteres.`,
    share: "Compartir por WhatsApp",
    whatsapp: "WhatsApp",
    actions: "Acciones",
    copyLink: "Copiar enlace",
    linkCopied: "Enlace copiado",
    linkCopyFailed: "No se pudo copiar. Copie la dirección desde el navegador.",
    follow: (topic: string) => `Seguir ${topic}`,
    following: (topic: string) => `Siguiendo ${topic}`,
    reportError: "Señalar un error",
    reportTitle: "Señalar un error en esta pieza",
    reportHint:
      "Cuéntenos qué dato o enunciado parece incorrecto y por qué. Lo revisa el equipo editorial.",
    reportField: "¿Qué error encontró?",
    reportSend: "Enviar aviso",
    reportSending: "Enviando…",
    reportThanks: "Gracias. El equipo editorial revisará el aviso.",
    reportLength: (min: number, max: number) =>
      `Cuéntenos el error en ${min} a ${max} caracteres.`,
    loginToAct:
      "Inicie sesión para guardar piezas, reaccionar o señalar errores.",
    actionDone: "Listo.",
    actionFailed: "No se pudo completar la acción.",
  },

  card: {
    inTwenty: "En 20 segundos",
    keyFacts: "Datos clave",
    videoChip: "Video",
    sources: (n: number) => `Fuentes (${n})`,
    howWeKnow: "ver cómo lo sabemos",
    save: "Guardar",
    saved: "Guardado",
    saveNamed: (title: string) => `Guardar «${title}»`,
    unsave: (title: string) => `Quitar «${title}» de guardados`,
    share: "Compartir",
    shareNamed: (title: string) => `Copiar el enlace de «${title}»`,
    read: "Leer con fuentes",
    minutes: (n: number) => `${n} min`,
  },
  rail: {
    label: "Complementos",
    news: "Actualidad enlazada",
    allNews: "Ver toda la actualidad",
    topics: "Temas",
    standardsTitle: "Cómo confiamos",
    standardsText: "Cada pieza muestra sus fuentes y quién la verificó.",
    standardsLink: "Estándares editoriales",
    search: "Buscar en Ágora",
    series: "Series",
    endShort: "No hay más por hoy. Vuelva mañana.",
    shareTitle: "Compartir con contexto",
  },
  video: {
    providers: { youTube: "YouTube", vimeo: "Vimeo", tikTok: "TikTok" },
    playButton: {
      youTube: "Reproducir (YouTube sin cookies)",
      vimeo: "Reproducir (Vimeo)",
      tikTok: "Reproducir (TikTok)",
    },
    play: (title: string) => `Reproducir video: ${title}`,
    privacy: (name: string) => `Al reproducirlo se carga ${name}.`,
    openOn: (name: string) => `Ver en ${name}`,
    resume: (time: string) => `Continuar desde ${time}`,
  },

  feed: {
    loadMore: "Cargar más",
    loadingMore: "Cargando más publicaciones…",
    loadMoreError: "No se pudieron cargar más publicaciones.",
    exploreEnd: "No hay más resultados.",
  },

  explore: {
    filters: "Filtros",
    removeFilter: (name: string) => `Quitar el filtro ${name}`,
    title: "Explorar",
    description: "Encuentre piezas por tema, serie o etiqueta.",
    search: "Buscar por título o etiqueta",
    searchPlaceholder: "Por ejemplo: abolición del ejército",
    topics: "Temas",
    series: "Series",
    tags: "Etiquetas",
    all: "Todo",
    clear: "Quitar filtros",
    empty: "No encontramos piezas con esos filtros.",
    emptyHint: "Pruebe con otra palabra o quite algún filtro.",
    resultsFor: (count: number) =>
      count === 1 ? "1 pieza encontrada" : `${count} piezas encontradas`,
  },

  news: {
    title: "Actualidad",
    description:
      "Enlaces a noticias de otros medios, con el contexto de Ágora. No copiamos su texto: lea la nota en su fuente.",
    featured: "Destacada",
    readAt: (outlet: string) => `Leer en ${outlet}`,
    empty: "Todavía no hay enlaces de actualidad.",
    topicLabel: "Tema",
    allTopics: "Todos los temas",
    calmTitle: "La actualidad está oculta",
    calmDescription:
      "Tiene activado el modo calma. Puede desactivarlo cuando quiera.",
  },

  saved: {
    title: "Guardados",
    description: "Las piezas que usted guardó para leer con calma.",
    emptyTitle: "Todavía no guardó piezas",
    emptyDescription: "Use «Guardar» en cualquier pieza y la encontrará aquí.",
    loginTitle: "Inicie sesión para ver sus guardados",
    loginDescription:
      "Sus piezas guardadas se asocian a su cuenta. Lo público se puede leer sin iniciar sesión.",
  },

  standards: {
    title: "Estándares editoriales",
    description:
      "Cómo se muestra la confianza en Ágora: fuentes, estado de verificación y correcciones.",
    provisional:
      "Este texto describe cómo funciona la plataforma. La política editorial completa la redacta y aprueba el propietario de Ágora antes del lanzamiento.",
    sealTitle: "Qué significa el sello",
    sealIntro:
      "Cada pieza muestra, con texto y con ícono, uno de tres estados:",
    correctionsTitle: "Cómo se muestran las correcciones",
    correctionsBody:
      "Una corrección aparece en la propia pieza con su fecha. Si cambia el contenido de una pieza verificada, la pieza pasa a «Modificada tras la verificación» y vuelve a la cola de revisión; el sello no se conserva sin una nueva revisión.",
    reportTitle: "Cómo señalar un error",
    reportBody:
      "Cada pieza tiene un botón «Señalar un error». Necesita una cuenta con sesión iniciada. El aviso llega al equipo editorial, que lo atiende y, si corresponde, corrige la pieza.",
    typesTitle: "Tipos de contenido",
    typesIntro: "Toda pieza dice qué es, para no confundir hechos con opinión:",
    separationTitle: "Separación de funciones",
    separationBody:
      "Quien escribe o edita una pieza no puede verificarla. La verificación la hace otra persona revisora, que además escribe qué revisó.",
  },
  editorial: {
    title: "Panel editorial",
    description: "Escriba, publique y revise las piezas de Ágora.",
    navLabel: "Secciones del panel editorial",
    nav: {
      pieces: "Piezas",
      picks: "Hoy en 5 minutos",
      review: "Revisión",
      news: "Actualidad",
      reports: "Errores señalados",
      organization: "Temas y series",
      import: "Importar piezas",
      importNews: "Importar noticias",
    },
    guard: {
      loginTitle: "Inicie sesión para entrar al panel editorial",
      loginDescription:
        "El panel es para el equipo de Ágora. La lectura pública no pide sesión.",
      noAccessTitle: "No tiene acceso a esta sección",
      noAccessDescription:
        "Su cuenta no tiene el permiso necesario. Pida acceso al propietario de Ágora.",
    },
    status: {
      draft: "Borrador",
      published: "Publicada",
      archived: "Archivada",
    },
    common: {
      cancel: "Cancelar",
      save: "Guardar",
      saving: "Guardando…",
      edit: "Editar",
      remove: "Quitar",
      delete: "Eliminar",
      add: "Agregar",
      saved: "Cambios guardados.",
      viewPiece: "Ver pieza",
      none: "Sin elegir",
      optional: "(opcional)",
      requiredHint: (min: number, max: number) =>
        `Entre ${min} y ${max} caracteres.`,
    },
    leave: {
      title: "¿Salir sin guardar?",
      message: "Hay cambios sin guardar. Si sale ahora, se perderán.",
      confirm: "Salir y descartar cambios",
      stay: "Volver",
    },
    list: {
      newPiece: "Nueva pieza",
      statusFilter: "Estado",
      allStatuses: "Todos",
      search: "Buscar por titular",
      empty: "No hay piezas con esos filtros.",
      emptyAll: "Todavía no hay piezas. Cree la primera.",
      updated: (date: string) => `Editada el ${date}`,
      pickBadge: (position: number) => `Hoy en 5 minutos · puesto ${position}`,
      openReports: (count: number) =>
        count === 1
          ? "1 aviso de error pendiente"
          : `${count} avisos de error pendientes`,
    },
    editor: {
      newTitle: "Nueva pieza",
      editTitle: "Editar pieza",
      sectionContent: "Contenido",
      sectionSources: "Fuentes",
      sectionVideo: "Video",
      sectionStatus: "Estado y publicación",
      title: "Titular",
      titleHint: "Entre 5 y 90 caracteres.",
      summary: "En 20 segundos",
      summaryHint:
        "Qué debe saber una persona que solo lee esto. Hasta 280 caracteres.",
      contentType: "Tipo de contenido",
      contentTypePlaceholder: "Elija un tipo",
      category: "Tema (categoría)",
      categoryPlaceholder: "Elija un tema",
      noCategories: "Primero cree un tema en «Temas y series».",
      series: "Serie",
      seriesOrder: "Posición en la serie",
      period: "Periodo",
      periodHint: "Por ejemplo: 1948–1949.",
      known: "Lo que se sabe",
      unknown: "Lo que no se sabe",
      why: "Por qué importa",
      body: "Cuerpo",
      bodyHint:
        "Títulos, listas, citas, negrita, cursiva y enlaces. Lo pegado desde Word, Google Docs o Markdown se limpia solo. No se admiten imágenes.",
      facts: "Datos clave",
      factsHint:
        "Hasta 4 datos breves (una fecha, una cifra). Salen en la tarjeta de las piezas sin video.",
      factLabel: "Rótulo",
      factText: "Dato",
      addFact: "Agregar dato",
      removeFact: (n: number) => `Quitar el dato ${n}`,
      factLabelN: (n: number) => `Rótulo del dato ${n}`,
      factTextN: (n: number) => `Texto del dato ${n}`,
      factLabelPlaceholder: "Rótulo (Inicio)",
      factTextPlaceholder: "Dato (1 dic 1948)",
      unsaved: "Cambios sin guardar",
      upToDate: "Todo guardado",
      sectionClassify: "Clasificación",
      sectionOptional: "Más contexto",
      sectionOptionalHint: "Lo que se sabe, lo que no y por qué importa.",
      rich: {
        toolbar: "Formato del texto",
        paragraph: "Párrafo",
        title: "Título",
        subtitle: "Subtítulo",
        bold: "Negrita",
        italic: "Cursiva",
        link: "Enlace (Ctrl+K)",
        bullets: "Lista con viñetas",
        numbers: "Lista numerada",
        quote: "Cita",
        undo: "Deshacer",
        redo: "Rehacer",
        placeholder:
          "Escriba aquí. También puede pegar desde Word, Google Docs o Markdown.",
        counter: (used: number, max: number) =>
          `${used.toLocaleString("es")} de ${max.toLocaleString("es")} caracteres`,
        linkTitle: "Enlace",
        linkHint: "Dirección a la que lleva el texto seleccionado.",
        linkField: "Dirección",
        linkInvalid: "Escriba una dirección válida (http, https o correo).",
        linkApply: "Aplicar",
        linkRemove: "Quitar enlace",
      },
      tags: "Etiquetas",
      tagsHint: "Separadas por coma. Hasta 8.",
      addSource: "Agregar fuente",
      removeSource: (n: number) => `Quitar la fuente ${n}`,
      sourceN: (n: number) => `Fuente ${n}`,
      sourceTitle: "Título de la fuente",
      sourceUrl: "Dirección web (http o https)",
      sourceKind: "Tipo de fuente",
      sourceAuthor: "Autor o entidad",
      sourceDate: "Fecha de la fuente",
      sourceNote: "Nota de contexto",
      noSources:
        "Todavía no hay fuentes. Para publicar se necesitan al menos 2.",
      videoUrl: "Dirección del video (YouTube, Vimeo o TikTok)",
      videoTitle: "Título del video",
      videoNote: "Nota del video",
      saveDraft: "Guardar pieza",
      created: "Pieza creada.",
      substantiveChange:
        "Cambió el contenido sustantivo. Si la pieza estaba verificada, pasa a «Modificada tras la verificación» y vuelve a la cola de revisión.",
      checklist: "Antes de publicar",
      checkBasics: "Titular, resumen y tipo completos",
      checkSources: "Al menos 2 fuentes",
      checkBody: "Cuerpo escrito",
      checkOk: "Listo",
      checkMissing: "Falta",
      saveFirst: "Guarde los cambios antes de publicar o cambiar el estado.",
      publish: "Publicar",
      publishing: "Publicando…",
      published: "Pieza publicada.",
      unpublish: "Despublicar",
      unpublishTitle: "¿Despublicar esta pieza?",
      unpublishMessage:
        "Dejará de verse en Ágora y volverá a borrador. También sale de «Hoy en 5 minutos».",
      unpublished: "La pieza volvió a borrador.",
      archive: "Archivar",
      archiveTitle: "¿Archivar esta pieza?",
      archiveMessage:
        "Dejará de verse en Ágora. No se borra: queda archivada y puede volver a borrador.",
      archived: "Pieza archivada.",
      restore: "Pasar a borrador",
      archivedNote:
        "Esta pieza está archivada. Solo se le puede cambiar el tema y la serie; para editarla, pásela a borrador.",
      delete: {
        title: "Eliminar para siempre",
        hint: "Archivar retira la pieza de Ágora y se puede revertir. Eliminar la borra de forma definitiva.",
        publishedNote:
          "Una pieza publicada no se elimina directamente. Despublíquela o archívela primero.",
        action: "Eliminar pieza",
        dialogTitle: "¿Eliminar esta pieza para siempre?",
        dialogMessage: (title: string) =>
          `«${title}» se borrará de forma definitiva. No se puede deshacer ni recuperar.`,
        willDelete: "Se borrará junto con:",
        content: (sources: number) =>
          `Su texto y sus fuentes (${sources}), datos clave, etiquetas y video.`,
        reviews: (corrections: number, verifications: number) => {
          const parts = [
            corrections > 0 ? `correcciones (${corrections})` : "",
            verifications > 0 ? `verificaciones (${verifications})` : "",
          ].filter((part) => part !== "");
          return `Sus ${parts.join(" y ")}.`;
        },
        people:
          "Lo que las personas guardaron, leyeron, marcaron o señalaron de ella.",
        kept: "El tema, la serie y las etiquetas no se borran.",
        archiveInstead:
          "Si solo quiere quitarla de Ágora, archívela: queda guardada y puede volver a borrador.",
        confirm: "Eliminar para siempre",
        deleting: "Eliminando…",
        deleted: "Pieza eliminada.",
        alreadyGone: "La pieza ya no existe.",
      },
      relocateTitle: "Cambiar tema y serie",
      relocateHint:
        "Sirve para liberar un tema o una serie que ya no se usa: solo se eliminan los que no tienen piezas.",
      relocateSave: "Guardar tema y serie",
      relocated: "Tema y serie actualizados.",
      viewPublic: "Ver en Ágora",
      correctionTitle: "Agregar una corrección",
      correctionField: "Texto de la corrección",
      correctionHint:
        "Se muestra en la pieza con su fecha. Entre 10 y 600 caracteres.",
      correctionSend: "Agregar corrección",
      correctionAdded: "Corrección agregada.",
      conflictTitle: "Otra persona editó esta pieza",
      conflictHint:
        "Recargue la página para ver los cambios antes de volver a guardar.",
      reload: "Recargar",
      notFoundTitle: "No encontramos esa pieza",
      version: (n: number) => `Versión sustantiva ${n}`,
    },
    picks: {
      description:
        "Elija, en orden, hasta 5 piezas publicadas. Es una decisión editorial: no hay ranking automático.",
      current: "Piezas elegidas",
      empty: "Todavía no hay piezas elegidas.",
      add: "Agregar pieza",
      addPlaceholder: "Elija una pieza publicada",
      up: (title: string) => `Subir «${title}»`,
      down: (title: string) => `Bajar «${title}»`,
      remove: (title: string) => `Quitar «${title}»`,
      save: "Guardar selección",
      saved: "Selección guardada.",
      full: "Ya hay 5 piezas. Quite una para agregar otra.",
      noneToAdd: "No hay más piezas publicadas para agregar.",
    },
    review: {
      description:
        "Verifique piezas que usted no escribió ni editó. El sello avala solo lo que usted indique en el alcance.",
      queueTab: "Por revisar",
      verificationsTab: "Verificaciones vigentes",
      queueEmpty: "No hay piezas por revisar. Está al día.",
      verificationsEmpty: "No hay verificaciones vigentes.",
      verify: "Verificar",
      verifyTitle: "Verificar pieza",
      verifyDescription:
        "Escriba qué revisó. El sello avala solo ese alcance y la versión actual de la pieza.",
      scope: "¿Qué revisó?",
      scopeHint: "Por ejemplo: fuentes y cifras de los dos primeros apartados.",
      note: "Nota",
      verified: "Verificación registrada.",
      withdraw: "Retirar verificación",
      withdrawTitle: "Retirar verificación",
      withdrawDescription:
        "La pieza pierde el sello hasta que alguien la vuelva a verificar. Explique el motivo.",
      withdrawNote: "¿Por qué la retira?",
      withdrawn: "Verificación retirada.",
      progress: (current: number, required: number) =>
        `${current} de ${required} verificaciones`,
      verifiedBy: (name: string, date: string) => `${name}, el ${date}`,
      previous: "Versión anterior",
    },
    news: {
      description:
        "Enlaces a noticias de otros medios, con contexto propio de Ágora. Nunca copie el texto ajeno.",
      newLink: "Nuevo enlace",
      editLink: "Editar enlace",
      headline: "Titular de la noticia",
      outlet: "Medio",
      date: "Fecha de la noticia",
      url: "Dirección web (http o https)",
      context: "Contexto de Ágora",
      contextHint:
        "Con sus propias palabras: por qué importa. No copie el texto del medio.",
      topic: "Tema",
      featured: "Destacada",
      featuredHint: "Aparece primero en el inicio.",
      deleteTitle: "¿Eliminar este enlace?",
      deleteMessage: "Dejará de verse en Actualidad.",
      saved: "Enlace guardado.",
      deleted: "Enlace eliminado.",
    },
    reports: {
      description:
        "Avisos de personas lectoras. Se atiende el contenido, no a quien avisa.",
      statusFilter: "Estado",
      received: "Pendientes",
      resolved: "Resueltos",
      dismissed: "Descartados",
      empty: "No hay avisos en este estado.",
      resolve: "Marcar como resuelto",
      dismiss: "Descartar aviso",
      resolveTitle: "Marcar como resuelto",
      dismissTitle: "Descartar aviso",
      noteLabel: "Nota",
      noteHint: "Qué se hizo o por qué se descarta. Hasta 300 caracteres.",
      done: "Aviso atendido.",
      reportedOn: (date: string) => `Recibido el ${date}`,
      resolution: "Resolución",
    },
    organization: {
      description:
        "Los temas y las series ordenan las piezas. El enlace de cada uno no cambia al renombrarlo. Solo se pueden eliminar los que no tienen ninguna pieza (cuentan también borradores y archivadas); para liberar uno, cambie el tema o la serie de esas piezas desde su ficha. En Inicio y Explorar aparecen solo los que tienen al menos una pieza publicada.",
      categories: "Temas (categorías)",
      series: "Series",
      add: "Agregar",
      edit: "Editar",
      name: "Nombre",
      descriptionField: "Descripción",
      order: "Orden",
      orderHint: "Los números menores van primero.",
      empty: "Todavía no hay elementos.",
      saved: "Guardado.",
      pieces: (total: number, published: number) =>
        total === 0
          ? "Sin piezas"
          : `${total === 1 ? "1 pieza" : `${total} piezas`} · ${published === 1 ? "1 publicada" : `${published} publicadas`}`,
      hidden: "No visible: sin piezas publicadas",
      deleteCategoryTitle: "¿Eliminar este tema?",
      deleteSeriesTitle: "¿Eliminar esta serie?",
      deleteMessage:
        "No tiene piezas. Se eliminará y su enlace dejará de existir.",
      deleted: "Eliminado.",
      newCategory: "Nuevo tema",
      newSeries: "Nueva serie",
      editCategory: "Editar tema",
      editSeries: "Editar serie",
    },
    import: {
      title: "Importar investigaciones",
      description:
        "Solo administración. Cargue investigaciones completas preparadas por una IA de investigación. Por defecto entran como borrador, para revisarlas antes de publicarlas.",
      promptTitle: "Prompt para la IA de investigación",
      promptDescription:
        "Las reglas completas para que la IA prepare las piezas en el formato que se importa aquí. Elija o cree las instrucciones de la sesión y se agregan solas, junto con los temas y las series que ya existen. Copie o descargue el prompt ya completo.",
      ...promptActions,
      briefs: {
        choose: "Seleccionar instrucciones",
        create: "Nueva investigación",
        activeLabel: "Instrucciones en uso",
        noneActive:
          "Ninguna. El prompt trae los datos de la sesión para completarlos a mano.",
        clear: "Quitar",
        edit: "Editar",
        loadError: "No se pudieron cargar las instrucciones guardadas.",
        catalogLoading: "Consultando los temas y las series que ya existen…",
        catalogError:
          "No se pudo consultar la lista de temas y series que ya existen. El prompt saldrá sin ella; intente de nuevo para incluirla.",
        catalogReady: (topics: number, series: number) =>
          `El prompt incluye ${topics === 1 ? "1 tema" : `${topics} temas`} y ${series === 1 ? "1 serie" : `${series} series`} que ya existen, para que la IA los reutilice.`,
        picker: {
          title: "Instrucciones guardadas",
          description:
            "Elija las que va a usar: se agregan al prompt de inmediato. También puede editarlas o hacer una copia.",
          searchLabel: "Buscar instrucciones",
          searchPlaceholder: "Nombre o contenido",
          empty:
            "Todavía no hay instrucciones guardadas. Cree las primeras con «Nueva investigación».",
          noMatches: "Ninguna instrucción coincide con la búsqueda.",
          use: "Usar",
          inUse: "En uso",
          edit: "Editar",
          copy: "Hacer copia",
          delete: "Eliminar",
          deleteTitle: "¿Eliminar estas instrucciones?",
          deleteMessage: (name: string) =>
            `${name}. Se borran para todas las personas que usan esta pestaña.`,
          deleted: "Instrucciones eliminadas.",
          meta: (count: number, updated: string) =>
            `${count === 1 ? "1 investigación" : `${count} investigaciones`} · actualizadas el ${updated}`,
        },
        form: {
          createTitle: "Nueva investigación",
          editTitle: "Editar instrucciones",
          copyTitle: "Copia de instrucciones",
          description:
            "Complete lo que la IA necesita saber en esta sesión. Se guardan con un nombre para volver a usarlas.",
          name: "Nombre",
          nameHint:
            "Solo para reconocerlas después; la IA no lo ve. Por ejemplo: «Hitos de la democracia, primera tanda».",
          topics: "Tema(s) o serie(s) a investigar",
          topicsHint:
            "Qué debe investigar la IA en esta sesión. Si es una serie que ya existe, escriba su nombre exacto.",
          count: "Cantidad de investigaciones",
          countHint: "De 1 a 10. Se recomiendan 5 por sesión.",
          dateRange: "Rango de fechas de publicación",
          dateRangeHint:
            "Hora de Costa Rica, por ejemplo «entre 2026-01-05 y 2026-03-30». Si lo deja vacío, la IA no asigna fechas.",
          delivered: "Titulares ya entregados o publicados",
          deliveredHint: "Uno por línea, para que la IA no los repita.",
          copyName: (name: string) => `${name.slice(0, 71)} (copia)`,
          saved: "Instrucciones guardadas.",
        },
      },
      importTitle: "Importar",
      importDescription:
        "Suba el archivo JSON que entregó la IA o pegue su contenido (también sirve la respuesta completa, con su bloque de código). Hasta 30 investigaciones por vez. Si el tema o la serie no existen, se crean antes. Una pieza con el mismo titular que otra ya existente se omite.",
      fileLabel: "Archivo JSON",
      textLabel: "Contenido",
      textHint:
        "Si indica una fecha de publicación válida (AAAA-MM-DDThh:mm:ss-06:00), se guarda y la pieza la conserva al publicarla; si falta o no cumple el formato, se publicará con la hora en que usted la publique.",
      review: "Revisar sin importar",
      importAction: "Importar como borradores",
      importAndPublish: "Importar y publicar",
      publishLabel: "Publicar de una vez",
      publishHint:
        "Sin marcar, todo entra como borrador. Marcada, las piezas válidas con al menos 2 fuentes y cuerpo se publican al importar y quedan visibles para todo el mundo, con la fecha indicada o con la hora de la importación; las demás entran como borrador.",
      working: "Procesando…",
      parse: {
        empty: "Suba un archivo o pegue el contenido a importar.",
        invalid:
          "No se pudo leer como JSON. Revise que sea el arreglo que entregó la IA, sin cortes ni texto dentro de las cadenas.",
        none: "No se encontró ninguna investigación en el contenido.",
        tooMany: (max: number) =>
          `Importe hasta ${max} investigaciones por vez.`,
        fileFailed: "No se pudo leer el archivo.",
      },
      result: {
        reviewTitle: "Resultado de la revisión (no se guardó nada)",
        doneTitle: "Resultado de la importación",
        summary: (
          ok: number,
          invalid: number,
          duplicates: number,
          published: number,
        ) => {
          const parts = [
            ok === 1 ? "1 pieza lista" : `${ok} piezas listas`,
            ...(published > 0
              ? [published === 1 ? "1 publicada" : `${published} publicadas`]
              : []),
            invalid === 1 ? "1 con errores" : `${invalid} con errores`,
            duplicates === 1 ? "1 repetida" : `${duplicates} repetidas`,
          ];
          return parts.join(" · ");
        },
        newTopics: "Temas que se crean",
        newSeries: "Series que se crean",
        created: "Importada como borrador",
        createdPublished: "Importada y publicada",
        ready: "Lista para importar",
        readyPublish: "Lista: se publicará",
        duplicate: "Repetida: se omite",
        invalid: "Con errores: se omite",
        topic: "Tema",
        series: "Serie",
        newMark: "nuevo",
        seriesPosition: (order: number) => `n.º ${order}`,
        date: "Fecha de publicación",
        noDate: "Sin fecha: se publicará con la hora en que se publique.",
        openDraft: "Abrir el borrador",
        openPiece: "Abrir la pieza",
        warnings: "Para revisar",
        errors: "Errores",
        item: (position: number) => `Investigación ${position}`,
      },
    },
    importNews: {
      title: "Importar noticias de actualidad",
      description:
        "Solo administración. Cargue noticias que una IA de investigación buscó en fuentes oficiales y en prensa costarricense confiable, dando seguimiento a los temas de actualidad que ya existen. Las noticias no tienen borrador: al importarlas quedan visibles en Actualidad.",
      needsManage:
        "Su cuenta puede preparar el prompt, pero importar noticias las publica de inmediato y exige además el permiso para gestionar contenido.",
      promptTitle: "Prompt para la IA de noticias",
      promptDescription:
        "Las reglas para que la IA busque lo más reciente que se publicó (instituciones oficiales primero y prensa costarricense confiable) y que Ágora todavía no tiene. Se agregan solos la fecha de hoy, las fuentes que el sistema acepta y los temas en seguimiento, con su última fecha y sus últimos titulares. Copie o descargue el prompt ya completo.",
      ...promptActions,
      briefs: {
        choose: "Seleccionar instrucciones",
        create: "Nuevas instrucciones",
        activeLabel: "Instrucciones en uso",
        noneActive:
          "Ninguna. El prompt trae los datos de la sesión para completarlos a mano.",
        clear: "Quitar",
        edit: "Editar",
        loadError: "No se pudieron cargar las instrucciones guardadas.",
        catalogLoading: "Consultando los temas de actualidad en seguimiento…",
        catalogError:
          "No se pudo consultar la lista de temas en seguimiento. El prompt saldrá sin ella; intente de nuevo para incluirla.",
        catalogReady: (topics: number, total: number) =>
          `El prompt incluye ${topics === 1 ? "1 tema" : `${topics} temas`} en seguimiento (${total === 1 ? "1 noticia registrada" : `${total} noticias registradas`}), la fecha de hoy y las fuentes que acepta el sistema.`,
        picker: {
          title: "Instrucciones de noticias guardadas",
          description:
            "Elija las que va a usar: se agregan al prompt de inmediato. También puede editarlas o hacer una copia.",
          searchLabel: "Buscar instrucciones",
          searchPlaceholder: "Nombre o temas",
          empty:
            "Todavía no hay instrucciones de noticias guardadas. Cree las primeras con «Nuevas instrucciones».",
          noMatches: "Ninguna instrucción coincide con la búsqueda.",
          use: "Usar",
          inUse: "En uso",
          edit: "Editar",
          copy: "Hacer copia",
          delete: "Eliminar",
          deleteTitle: "¿Eliminar estas instrucciones?",
          deleteMessage: (name: string) =>
            `${name}. Se borran para todas las personas que usan esta pestaña.`,
          deleted: "Instrucciones eliminadas.",
          meta: (count: number, updated: string) =>
            `Hasta ${count === 1 ? "1 noticia" : `${count} noticias`} · actualizadas el ${updated}`,
        },
        form: {
          createTitle: "Nuevas instrucciones de noticias",
          editTitle: "Editar instrucciones",
          copyTitle: "Copia de instrucciones",
          description:
            "Indique qué temas seguir y cuántas noticias traer. Se guardan con un nombre para volver a usarlas en cada sesión.",
          name: "Nombre",
          nameHint:
            "Solo para reconocerlas después; la IA no lo ve. Por ejemplo: «Economía y salud, semana del 7 de diciembre».",
          topics: "Temas a seguir",
          topicsHint:
            "Con el nombre exacto de un tema en seguimiento, uno por línea. Si lo deja vacío, la IA sigue todos los temas, primero los de actividad más reciente.",
          count: "Cantidad máxima de noticias",
          countHint:
            "De 1 a 30. Se recomiendan 10 por sesión: cada una se revisa antes de importar.",
          dateRange: "Periodo a buscar",
          dateRangeHint:
            "Por ejemplo «los últimos 7 días». Si lo deja vacío, la IA busca desde la última fecha de cada tema hasta hoy.",
          copyName: (name: string) => `${name.slice(0, 71)} (copia)`,
          saved: "Instrucciones guardadas.",
        },
      },
      importTitle: "Importar",
      importDescription:
        "Suba el archivo JSON que entregó la IA o pegue su contenido (también sirve la respuesta completa, con su bloque de código). Hasta 30 noticias por vez. Use siempre «Revisar sin importar» primero: muestra qué pasaría sin guardar nada. Se rechaza todo enlace que no sea de una institución oficial de Costa Rica o de un medio de prensa autorizado, y se omite la noticia cuyo titular o enlace ya esté registrado.",
      fileLabel: "Archivo JSON",
      textLabel: "Contenido",
      textHint:
        "La fecha se escribe AAAA-MM-DD y no puede ser futura. El tema es obligatorio: es lo que permite darle seguimiento. Un tema que ya existe conserva su nombre aunque cambien tildes o mayúsculas.",
      review: "Revisar sin importar",
      importAction: "Importar y publicar",
      working: "Procesando…",
      parse: {
        empty: "Suba un archivo o pegue el contenido a importar.",
        invalid:
          "No se pudo leer como JSON. Revise que sea el arreglo que entregó la IA, sin cortes ni texto dentro de las cadenas.",
        none: "No se encontró ninguna noticia en el contenido.",
        tooMany: (max: number) => `Importe hasta ${max} noticias por vez.`,
        fileFailed: "No se pudo leer el archivo.",
      },
      result: {
        reviewTitle: "Resultado de la revisión (no se guardó nada)",
        doneTitle: "Resultado de la importación",
        summary: (ok: number, invalid: number, duplicates: number) =>
          [
            ok === 1 ? "1 noticia lista" : `${ok} noticias listas`,
            invalid === 1 ? "1 con errores" : `${invalid} con errores`,
            duplicates === 1 ? "1 repetida" : `${duplicates} repetidas`,
          ].join(" · "),
        newTopics: "Temas que se crean",
        created: "Importada y visible",
        ready: "Lista para importar",
        duplicate: "Repetida: se omite",
        invalid: "Con errores: se omite",
        topic: "Tema",
        newMark: "nuevo",
        date: "Publicada el",
        sourceOfficial: "Fuente oficial",
        sourcePress: "Prensa",
        openLink: "Abrir el enlace",
        warnings: "Para revisar",
        errors: "Errores",
        item: (position: number) => `Noticia ${position}`,
      },
    },
  },
} as const;
