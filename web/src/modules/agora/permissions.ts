/** Códigos de permiso de Ágora (coinciden con `AgoraPermissions` del servidor, que es quien autoriza). */
export const agoraPermissions = {
  access: "agora.access",
  manage: "agora.content.manage",
  review: "agora.content.review",
  /** Importar investigaciones completas como borradores: administración. */
  contentImport: "agora.content.import",
  saved: "agora.saved.manage",
} as const;
