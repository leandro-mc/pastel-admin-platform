/** Códigos de permiso de Ágora (coinciden con `AgoraPermissions` del servidor, que es quien autoriza). */
export const agoraPermissions = {
  access: "agora.access",
  manage: "agora.content.manage",
  review: "agora.content.review",
  /** Importar investigaciones completas como borradores: administración. */
  contentImport: "agora.content.import",
  /** Eliminar piezas para siempre (borrador o archivada): administración; gestionar contenido no lo incluye. */
  contentDelete: "agora.content.delete",
  saved: "agora.saved.manage",
} as const;
