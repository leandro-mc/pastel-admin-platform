/**
 * Texto de la página pública `/terminos`. Es un solo documento: términos de uso y tratamiento de datos. Al cambiar el
 * contenido, actualice `termsUpdated`. Describe lo que Pastel hace hoy; si cambia el comportamiento (proveedores,
 * datos que se guardan, retención de respaldos), cambie también este texto.
 */
export const termsUpdated = "6 de diciembre de 2026";

export const termsContact = "lmc.edu.cr@gmail.com";

export type TermsSection = {
  title: string;
  paragraphs?: readonly string[];
  items?: readonly string[];
  /** Párrafo final de la sección, tras la lista. */
  closing?: string;
};

export const termsContent = {
  title: "Términos y condiciones",
  intro:
    "Estos términos regulan el uso de Pastel y explican qué datos guarda y para qué. Léalos con calma: al crear una cuenta o usar el servicio, usted los acepta.",
  sections: [
    {
      title: "Qué es Pastel",
      paragraphs: [
        "Pastel es una plataforma web con varias aplicaciones: Ágora (divulgación humanística y de actualidad), Brisa (pendientes del día a día), Balance (gastos compartidos), Cosecha (de la finca al comprador) y Huella (su perfil profesional en un enlace). La opera Leandro Mora, a quien en este texto se llama «la administración».",
      ],
    },
    {
      title: "Su cuenta",
      items: [
        "Debe ser mayor de edad o contar con la autorización de su madre, padre o representante.",
        "Los datos que da al registrarse deben ser verdaderos y mantenerse al día.",
        "Usted cuida su contraseña y responde por lo que se haga con su cuenta. Avise de inmediato si sospecha que alguien más entró.",
        "La administración puede bloquear o suspender una cuenta que incumpla estos términos o que ponga en riesgo la seguridad del servicio.",
        "Puede dejar de usar Pastel cuando quiera y pedir la eliminación de su cuenta (vea «Conservación y eliminación»).",
      ],
    },
    {
      title: "Uso aceptable",
      paragraphs: ["Use Pastel de forma responsable. No está permitido:"],
      items: [
        "Acceder a cuentas o datos de otras personas, ni intentar saltarse los controles de acceso y de seguridad.",
        "Sobrecargar el servicio, automatizar el acceso de forma masiva o introducir código malicioso.",
        "Subir contenido ilegal, que infrinja derechos de terceros o que dañe, acose o suplante a otras personas.",
        "Usar el servicio para actividades ilícitas o engañosas.",
      ],
      closing:
        "Lo que usted decida hacer público con un enlace (por ejemplo, un perfil público de Huella o una oferta de Cosecha) puede verlo cualquier persona que tenga ese enlace.",
    },
    {
      title: "Su contenido",
      paragraphs: [
        "El contenido que usted crea en Pastel sigue siendo suyo. Usted autoriza a Pastel únicamente a almacenarlo, mostrarlo a quienes usted decida y respaldarlo para que el servicio funcione. Usted es responsable de tener derecho a usar lo que sube.",
      ],
    },
    {
      title: "Qué datos guarda Pastel",
      items: [
        "Cuenta: nombre, correo electrónico y contraseña. La contraseña se guarda solo como un resumen cifrado (hash), nunca en texto legible.",
        "Contenido: lo que usted escribe y carga en las aplicaciones que usa.",
        "Seguridad: fechas de ingreso, acciones relevantes de la cuenta, dirección IP y tipo de navegador, en las sesiones y en el registro de auditoría.",
        "Cookies y almacenamiento del navegador: cookies de sesión, necesarias para mantener su ingreso y proteger sus solicitudes, y preferencias locales como el tema o el tamaño del texto. Pastel no usa cookies de publicidad ni de seguimiento.",
      ],
      closing:
        "Estos datos se usan solo para operar el servicio, mantener su seguridad y atender sus solicitudes. No se venden ni se usan para publicidad.",
    },
    {
      title: "Dónde y con quién se almacenan",
      paragraphs: [
        "Para funcionar, Pastel usa proveedores de infraestructura: Cloudflare (entrega del sitio), Render (servidor), Neon (base de datos) y GitHub (respaldos cifrados). Ellos procesan los datos por cuenta de Pastel y pueden estar en otros países.",
        "Huella puede enviar contenido (por ejemplo, su currículum y una oferta de trabajo) a un proveedor de inteligencia artificial —Google, OpenAI o Anthropic— solo si usted configura uno con su propia clave y ejecuta una tarea. Ese envío se rige por los términos del proveedor que elija, y su clave se guarda cifrada. También puede copiar el texto y usarlo usted mismo en otra herramienta.",
      ],
    },
    {
      title: "Conservación y eliminación",
      paragraphs: [
        "Pastel conserva sus datos mientras su cuenta exista. Si quita una aplicación de su cuenta, sus datos de esa aplicación se conservan.",
        "Puede pedir en cualquier momento acceso a sus datos, su corrección o la eliminación de su cuenta, escribiendo al contacto indicado al final.",
        "Pastel hace copias de seguridad cifradas: se guardan durante 30 días y, además, una por mes de períodos anteriores. Un dato eliminado puede permanecer, cifrado, en esas copias hasta que se retiren.",
      ],
    },
    {
      title: "Disponibilidad del servicio",
      paragraphs: [
        "Pastel se ofrece gratis y «tal como está», sobre planes gratuitos de infraestructura. Puede haber interrupciones, reinicios, límites de uso o cambios, y no se garantiza que esté disponible de forma continua ni libre de errores. Guarde copia de lo que sea importante para usted.",
      ],
    },
    {
      title: "Responsabilidad",
      items: [
        "Las aplicaciones son herramientas de apoyo. Los cálculos de Balance y los textos que genere la inteligencia artificial de Huella son informativos: revíselos antes de usarlos. No constituyen asesoría financiera, contable, legal ni laboral.",
        "En Cosecha, las ofertas y cotizaciones son responsabilidad de quien las publica; Pastel no es parte de las ventas.",
        "En la medida en que la ley lo permita, la administración no responde por pérdidas indirectas, ni por la pérdida de datos o de ganancias derivada del uso del servicio.",
      ],
    },
    {
      title: "Software",
      paragraphs: [
        "El código de Pastel se publica con la licencia PolyForm Noncommercial 1.0.0 (archivo LICENSE del repositorio). Estos términos regulan el uso del servicio, no esa licencia.",
      ],
    },
    {
      title: "Cambios",
      paragraphs: [
        "Estos términos pueden actualizarse. La fecha de la última versión aparece arriba y, si el cambio es importante, se avisará dentro de Pastel. Seguir usando el servicio después de un cambio significa que lo acepta.",
      ],
    },
  ],
  contact: {
    title: "Contacto",
    before:
      "Para consultas sobre sus datos, su cuenta o estos términos, escriba a ",
  },
} as const satisfies {
  title: string;
  intro: string;
  sections: readonly TermsSection[];
  contact: { title: string; before: string };
};
