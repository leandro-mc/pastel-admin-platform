/** Textos de Identity (español de Costa Rica, trato de usted por defecto). */
export const identityStrings = {
  textSize: {
    label: "Tamaño del texto",
    small: "Pequeño",
    normal: "Normal",
    large: "Grande",
    xlarge: "Muy grande",
  },
  module: {
    name: "Pastel Workspace",
    tagline: "Administración global de la plataforma",
    noSections:
      "Su cuenta no tiene permisos para ver ninguna sección de Pastel Workspace. Si lo necesita, solicítelo a administración.",
  },
  validation: {
    emailRequired: "Escriba su correo electrónico.",
    emailInvalid: "Escriba un correo válido, por ejemplo nombre@correo.com.",
    passwordRequired: "Escriba su contraseña.",
    nameRequired: "Escriba su nombre.",
    nameLength: "El nombre debe tener entre 2 y 100 caracteres.",
    passwordLength: (min: number, max: number) =>
      `La contraseña debe tener entre ${min} y ${max} caracteres.`,
    passwordMismatch: "Las contraseñas no coinciden.",
    termsRequired:
      "Debe aceptar los términos y condiciones para crear la cuenta.",
  },
  login: {
    title: "Iniciar sesión",
    subtitle: "Ingrese sus datos para continuar.",
    google: "Continuar con Google",
    or: "o",
    email: "Correo electrónico",
    emailPlaceholder: "nombre@correo.com",
    password: "Contraseña",
    submit: "Ingresar",
    submitting: "Ingresando…",
    showPassword: "Mostrar contraseña",
    hidePassword: "Ocultar contraseña",
    withPassword: "Ingresar con correo y contraseña",
    expired: "Su sesión venció. Ingrese de nuevo para continuar.",
    loadingOptions: "Cargando las opciones de ingreso…",
    retry: "Reintentar",
    noMethods:
      "Por ahora no hay un método de ingreso disponible. Comuníquese con administración.",
    forgot: "¿Olvidó su contraseña?",
    toRegisterPrompt: "¿Es su primera vez aquí?",
    toRegister: "Crear una cuenta",
    optionsError: "No se pudieron cargar las opciones de ingreso.",
    unexpected:
      "No se pudo iniciar sesión. Intente de nuevo; si continúa, comparta el código de soporte.",
  },
  register: {
    title: "Crear una cuenta",
    subtitle: "Complete sus datos para comenzar.",
    name: "Nombre completo",
    namePlaceholder: "Su nombre",
    submit: "Crear cuenta",
    confirm: "Confirmar contraseña",
    apps: {
      title: "Aplicaciones que quiere usar",
      hint: "Podrá cambiarlas luego en «Mi cuenta».",
      /** Las incluidas en toda cuenta salen marcadas y bloqueadas; este texto lo explica sin alargar la fila. */
      includedHint: (names: string, count: number) =>
        `${names} ${count === 1 ? "viene incluida" : "vienen incluidas"} en toda cuenta.`,
    },
    submitting: "Creando cuenta…",
    toLoginPrompt: "¿Ya tiene cuenta?",
    toLogin: "Iniciar sesión",
    terms: {
      before: "Acepto los ",
      link: "términos y condiciones",
      newTab: " (se abre en una pestaña nueva)",
    },
    unexpected:
      "No se pudo crear la cuenta. Intente de nuevo; si continúa, comparta el código de soporte.",
  },
  account: {
    apps: {
      title: "Mis aplicaciones",
      hint: "Active las aplicaciones que quiera usar. Al quitar una, sus datos se conservan.",
      active: "Activada",
      inactive: "Sin activar",
      add: "Activar",
      remove: "Quitar",
      addAria: (app: string) => `Activar ${app}`,
      removeAria: (app: string) => `Quitar ${app}`,
    },
    title: "Mi cuenta",
    subtitle: "Revise su perfil y mantenga su acceso bajo control.",
    active: "Cuenta activa",
    name: "Nombre",
    email: "Correo electrónico",
    createdAt: "Fecha de alta",
    roles: "Roles asignados",
    noRoles: "Sin roles",
    editTitle: "¿Necesita actualizar sus datos?",
    editHint:
      "Por ahora la edición del perfil está deshabilitada para mantener la información consistente.",
    editRequest: "Solicitar cambio",
    editNotice: "Solicite a administración que actualice su nombre de perfil.",
    securityTitle: "Seguridad",
    securityHint: "Su acceso se revisa en cada solicitud.",
    password: "Contraseña",
    passwordHint: "Actualícela periódicamente y no la comparta.",
    changePassword: "Cambiar contraseña",
    permissions: (count: number) =>
      count === 1
        ? "Tiene 1 permiso efectivo."
        : `Tiene ${count} permisos efectivos.`,
    authorization: "Autorización",
    session: "Sesión",
    sessionHint: "Tokens de corta duración y renovación rotativa.",
  },
  changePassword: {
    title: "Cambiar contraseña",
    forcedTitle: "Cree su contraseña nueva",
    subtitle:
      "Al guardar, su sesión actual se cerrará y deberá ingresar de nuevo.",
    forcedSubtitle:
      "Su contraseña es temporal. Debe cambiarla para continuar usando Pastel.",
    current: "Contraseña actual",
    next: "Contraseña nueva",
    confirmation: "Confirmar contraseña nueva",
    mismatch: "Las contraseñas no coinciden.",
    currentRequired: "Escriba su contraseña actual.",
    submit: "Guardar y cerrar sesión",
    submitting: "Guardando…",
    cancel: "Cancelar",
    done: "Contraseña actualizada. Ingrese con la nueva.",
    unexpected:
      "No se pudo cambiar la contraseña. Intente de nuevo; si continúa, comparta el código de soporte.",
  },
  /** Recuperación de contraseña: pedir el enlace (`forgot`) y fijar la contraseña nueva (`reset`). */
  forgot: {
    eyebrow: "Recuperar el acceso",
    title: "¿Olvidó su contraseña?",
    subtitle:
      "Escriba el correo de su cuenta y le enviaremos un enlace para crear una contraseña nueva.",
    steps: [
      "Escriba el correo con el que se registró.",
      "Abra el mensaje que le enviaremos y toque el enlace.",
      "Cree su contraseña nueva e ingrese con ella.",
    ],
    submit: "Enviar enlace",
    submitting: "Enviando…",
    sentTitle: "Revise su correo",
    sent: "Si existe una cuenta con ese correo, le enviamos un enlace para crear una contraseña nueva. Puede tardar unos minutos.",
    sentHint: (minutes: number) =>
      `El enlace sirve una sola vez y vence en ${minutes} minutos. Si no lo ve, revise la carpeta de correo no deseado.`,
    sentAgain: "Usar otro correo",
    back: "Volver a iniciar sesión",
    unavailable:
      "La recuperación de contraseña no está disponible por ahora. Comuníquese con administración.",
    loading: "Cargando…",
    unexpected:
      "No se pudo enviar la solicitud. Intente de nuevo; si continúa, comparta el código de soporte.",
  },
  reset: {
    eyebrow: "Recuperar el acceso",
    title: "Cree su contraseña nueva",
    subtitle:
      "Elija una contraseña que no use en otros sitios. Al guardarla se cerrarán las sesiones abiertas de su cuenta.",
    next: "Contraseña nueva",
    confirmation: "Confirmar contraseña nueva",
    submit: "Guardar contraseña",
    submitting: "Guardando…",
    done: "Contraseña actualizada. Ingrese con la nueva.",
    invalidTitle: "Este enlace ya no sirve",
    invalid:
      "El enlace no es válido o ya venció. Cada enlace sirve una sola vez y dura 30 minutos.",
    requestNew: "Pedir un enlace nuevo",
    back: "Volver a iniciar sesión",
    unexpected:
      "No se pudo guardar la contraseña. Intente de nuevo; si continúa, comparta el código de soporte.",
  },
  /** Códigos de `?error=` que devuelve el flujo de Google. */
  googleErrors: {
    google_denied:
      "No se autorizó el ingreso con Google. Si fue un error, intente de nuevo.",
    email_unverified:
      "Google no ha verificado ese correo, así que no se puede usar para ingresar.",
    account_disabled:
      "Su cuenta está desactivada. Comuníquese con administración.",
    signup_closed:
      "No hay una cuenta con ese correo y el registro no está abierto. Solicite acceso a administración.",
    failed: "No se pudo completar el ingreso con Google. Intente de nuevo.",
  },
  supportCode: "Código de soporte",
} as const;

export type GoogleErrorCode = keyof typeof identityStrings.googleErrors;

export function googleErrorMessage(code: string | null): string | null {
  if (!code) return null;
  return code in identityStrings.googleErrors
    ? identityStrings.googleErrors[code as GoogleErrorCode]
    : identityStrings.googleErrors.failed;
}
