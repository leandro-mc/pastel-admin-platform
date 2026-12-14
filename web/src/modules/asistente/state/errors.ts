import { isApiError } from "@/core/api";
import { MAX_MESSAGE_CHARS } from "../paths";
import { strings } from "../strings";
import type { ChatError } from "./chatTypes";

type Described = { message: string; settings?: true };

const providerAdvice = "Revisa tu proveedor en Ajustes.";

/**
 * Qué decirle a la persona por cada código estable del contrato (`asistente.*`). Los textos son nuestros y no repiten lo que
 * diga el proveedor: el servidor nunca reenvía el cuerpo de su error. `settings` ofrece ir a Ajustes.
 */
const byCode: Record<string, Described> = {
  "asistente.settings.not_configured": {
    message: "Aún no conectaste tu proveedor de IA. Hazlo en Ajustes y vuelve.",
    settings: true,
  },
  "asistente.settings.key_unreadable": {
    message: "No pudimos leer tu clave guardada. Pégala de nuevo en Ajustes.",
    settings: true,
  },
  "asistente.settings.key_required": {
    message: "Falta la clave de este proveedor.",
    settings: true,
  },
  "asistente.settings.provider_invalid": {
    message: "Ese proveedor no es válido. Elige otro en Ajustes.",
    settings: true,
  },
  "asistente.settings.model_invalid": {
    message: "Ese modelo no es válido. Elige otro en Ajustes.",
    settings: true,
  },
  "asistente.scope.invalid": {
    message: "El asistente no está disponible para esta app con tu cuenta.",
  },
  "asistente.message.empty": { message: "Escribe un mensaje antes de enviar." },
  "asistente.message.too_long": {
    message: `El mensaje es demasiado largo. El máximo es ${MAX_MESSAGE_CHARS.toLocaleString("es-CR")} caracteres.`,
  },
  "asistente.rate_limited": {
    message:
      "Estás escribiendo muy rápido. Espera un momento y vuelve a intentarlo.",
  },
  "asistente.conversation.not_found": {
    message: "Esta conversación ya no existe.",
  },
  "asistente.conversation.too_many": {
    message:
      "Llegaste al máximo de conversaciones. Elimina alguna para empezar otra.",
  },
  "asistente.action.not_found": {
    message: "Esta acción ya no está disponible.",
  },
  "asistente.action.expired": {
    message:
      "La confirmación venció. Pídele de nuevo al asistente que lo haga.",
  },
  "asistente.action.already_decided": {
    message: "Esta acción ya se resolvió.",
  },
  "asistente.undo.unavailable": {
    message: "Esto ya no se puede deshacer.",
  },
  "asistente.undo.used": { message: "Esto ya se deshizo." },
  "asistente.provider.unauthorized": {
    message: `Tu proveedor no aceptó la clave. ${providerAdvice}`,
    settings: true,
  },
  "asistente.provider.model_not_found": {
    message: `Tu proveedor no encontró ese modelo. ${providerAdvice}`,
    settings: true,
  },
  "asistente.provider.rate_limited": {
    message:
      "Tu proveedor está limitando las solicitudes. Espera un momento y vuelve a intentarlo.",
  },
  "asistente.provider.unreachable": {
    message:
      "No pudimos comunicarnos con tu proveedor. Inténtalo de nuevo en unos minutos.",
  },
  "asistente.provider.timeout": {
    message: "Tu proveedor tardó demasiado en responder. Inténtalo de nuevo.",
  },
  "asistente.provider.bad_response": {
    message:
      "Tu proveedor respondió algo que no entendimos. Inténtalo de nuevo.",
  },
  "asistente.provider.context_too_long": {
    message:
      "Esta conversación ya es demasiado larga para el modelo. Empieza una nueva.",
  },
};

/** Texto y salida para un error del chat. Un código desconocido usa el mensaje del servidor o, sin él, uno genérico. */
export function describeError(error: ChatError): Described {
  return (
    byCode[error.code] ?? {
      message:
        error.code.startsWith("asistente.") && error.message
          ? error.message
          : strings.errors.generic,
    }
  );
}

/** Convierte lo que lance `fetch` o la API en un error de pantalla con su código estable. */
export function toChatError(error: unknown): ChatError {
  if (isApiError(error)) {
    if (error.isNetwork)
      return { code: error.code, message: strings.errors.network };
    return { code: error.code, message: error.detail };
  }
  return { code: "client.unknown", message: strings.errors.generic };
}
