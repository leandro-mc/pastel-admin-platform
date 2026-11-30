using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Cosecha.Common;
using Pastel.Modules.Cosecha.Domain;
using Pastel.Modules.Cosecha.Domain.Rules;
using Pastel.Modules.Cosecha.Persistence;

namespace Pastel.Modules.Cosecha.Features.Market;

internal sealed record LocalText(string? Es = null, string? En = null);

internal sealed record SenderSettings(
    string? Name = null,
    string? Email = null,
    string? Organization = null,
    string? PhysicalAddress = null,
    string? DkimSelector = null,
    bool Spf = false,
    bool Dkim = false,
    bool Dmarc = false,
    DateTimeOffset? CheckedAt = null,
    DateOnly? WarmupStartedOn = null,
    DateTimeOffset? QualityResetAt = null);

internal sealed record Certification(string Name, string Status, DateOnly? ValidUntil);

internal sealed record FaqItem(LocalText Question, LocalText Answer);

/// <summary>Contenido del kit comercial público (ES/EN). La disponibilidad se calcula; nunca nombra a los productores.</summary>
internal sealed record KitSettings(
    bool Published = false,
    LocalText? Title = null,
    LocalText? Subtitle = null,
    LocalText? Description = null,
    string? Variety = null,
    LocalText? Sizes = null,
    LocalText? Packaging = null,
    LocalText? MinimumOrder = null,
    LocalText? ShelfLife = null,
    LocalText? ColdHandling = null,
    IReadOnlyList<string>? Incoterms = null,
    IReadOnlyList<Certification>? Certifications = null,
    IReadOnlyList<FaqItem>? Faq = null,
    decimal ReliabilityFactor = 0.8m,
    int Weeks = 8);

internal sealed record RoadmapTask(string Id, string Phase, string Title, string Why, string How, string? Gives, bool Done);

internal sealed record SourceRecipe(string Id, string Title, string Steps, string? Example, string DataToKeep, string LegalBasis);

internal sealed record CallScript(string Id, string Title, string Language, string Body);

/// <summary>Requisitos que un comprador puede pedir; una tarea de la ruta los «da» al completarse.</summary>
internal static class RequirementCatalog
{
    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ficha"] = "Ficha de producto",
        ["constancia"] = "Documentos legales de la asociación",
        ["factura"] = "Factura electrónica",
        ["fito"] = "Certificado fitosanitario",
        ["admisibilidad"] = "Admisibilidad del destino",
        ["certificacion"] = "Certificación de buenas prácticas",
    };
}

/// <summary>Valores por defecto: el conocimiento de mercado del prototipo, editable por la asociación.</summary>
internal static class MarketDefaults
{
    public static readonly IReadOnlyList<RoadmapTask> Roadmap =
    [
        new("a1", "A", "Definir producto y formatos de empaque", "Sin una ficha clara cada comprador recibe una historia distinta.", "Variedad, calibres, empaques (caja, malla), pedido mínimo y vida útil.", null, false),
        new("a2", "A", "Registrar productores y su capacidad", "Solo se puede prometer lo que se sabe que existe.", "Capacidad semanal por productor en cada temporada.", null, false),
        new("a3", "A", "Calcular el costo por kg y el precio mínimo", "Vender bien y perder plata es la forma más común de quebrar.", "Pago al productor, empaque, flete, frío, merma y margen objetivo (Mercado › Costos).", null, false),
        new("a4", "A", "Reunir documentos base de la asociación", "Todo comprador formal los pide. (Verificar con el SFE qué registros exige cada mercado.)", "Personería, inscripción tributaria y registros de finca o acopio.", "constancia", false),
        new("a5", "A", "Fotos y video estándar de la fruta", "Un comprador lejano decide por lo que ve.", "Fruta entera y abierta, con regla de tamaño, luz natural y fondo neutro.", null, false),
        new("a6", "A", "Publicar el kit comercial", "Es el vendedor que trabaja de noche y atrae solicitudes entrantes.", "Mercado › Kit: ficha, disponibilidad y formulario.", "ficha", false),
        new("b1", "B", "Lista de 30 prospectos cercanos", "Los primeros clientes casi siempre están a menos de 3 horas.", "Fuentes guiadas: ferias, fruterías, hoteles, restaurantes y heladerías.", null, false),
        new("b2", "B", "Llamadas con guion", "Una llamada de 3 minutos vale más que 20 correos fríos.", "Guion: quiénes somos, qué ofrecemos, cuándo hay fruta, ¿le enviamos una muestra?", null, false),
        new("b3", "B", "Enviar muestras", "Quien prueba compra; quien lee, no.", "Registre kilos, guía y fecha; pida opinión a los 3 días.", null, false),
        new("b4", "B", "Cerrar un primer pedido pequeño", "El primer pedido prueba toda la cadena con poco riesgo.", "Pago contra entrega o prepago.", null, false),
        new("b5", "B", "Pedir retroalimentación", "Es la información de mercado más barata.", "Tres preguntas: calidad, precio y puntualidad.", null, false),
        new("c1", "C", "Planificar con pedidos confirmados", "No se pide fruta sin demanda confirmada: sin frío se oscurece en 3–4 días.", "Pedido confirmado → reparto → convocatoria.", null, false),
        new("c2", "C", "Recibir con calidad registrada", "Permite explicar y prevenir pérdidas.", "Peso, rechazos con motivo y calidad en cada recepción.", null, false),
        new("c3", "C", "Pagar a los productores a tiempo", "La confianza de la asociación depende de esto.", "Estado de cuenta por productor y pagos registrados.", null, false),
        new("d1", "D", "Preparar la ficha de proveedor", "Mayoristas y supermercados la exigen.", "Datos legales, contactos, calidad y calendario.", null, false),
        new("d2", "D", "Resolver la facturación electrónica con el contador", "Sin factura formal no hay ventas nacionales formales. (Verificar obligaciones con el contador.)", "Proveedor autorizado y flujo de cobro.", "factura", false),
        new("e1", "E", "Elegir un socio exportador o consolidador", "Exportar con socio evita asumir todos los registros y el riesgo a la vez.", "Compare 2 o 3 con referencias.", null, false),
        new("e2", "E", "Verificar la admisibilidad vigente del destino", "Cada país aprueba por producto y origen; no se asume. (Consultar SFE y PROCOMER.)", "Confirmar por escrito antes de enviar muestras.", "admisibilidad", false),
        new("e3", "E", "Registros y certificado fitosanitario", "Es el pasaporte de la fruta.", "Trámites ante el SFE con el socio.", "fito", false),
    ];

    public static readonly IReadOnlyList<SourceRecipe> Sources =
    [
        new("mapas", "Mapas y directorios locales", "Busque en Google Maps «frutas y verduras mayoristas», «fruterías», «hoteles» o «heladerías» cerca de la zona. Anote los que venden fruta fresca.", "fruterías en Heredia", "Organización, teléfono público, sitio web y tipo.", "Interés legítimo: datos de contacto publicados por la empresa."),
        new("procomer", "PROCOMER: programas y ruedas de negocios", "Revise las convocatorias de PROCOMER y regístrese en las ruedas de negocios del sector agrícola.", "rueda de negocios agro PROCOMER", "Organización, país, contacto asignado y requisitos.", "Relación iniciada en el evento."),
        new("ferias", "Expositores de ferias internacionales", "Descargue o recorra la lista de expositores de Fruit Logistica (Berlín, febrero) y Fruit Attraction (Madrid, octubre); filtre importadores de fruta tropical.", "Fruit Attraction exhibitors tropical fruit", "Organización, país, sitio web y correo de rol (compras@, info@).", "Interés legítimo con correo de rol profesional; en UE solo de rol."),
        new("directorios", "Directorios sectoriales", "Use directorios como Produce Blue Book para importadores y distribuidores con historial de pago.", "rambutan importer", "Organización, país, volumen estimado y referencias de pago.", "Interés legítimo; respetar los términos del directorio."),
        new("comercio", "Datos de comercio y precios", "Use fuentes como Tridge para dimensionar qué países importan rambután y a qué precio.", "rambutan import price", "Países, precios de referencia y temporadas (no personas).", "Datos agregados: no hay datos personales."),
        new("linkedin", "Perfiles de compras en LinkedIn", "Busque cargos de compras de fruta en importadores; contacte a mano con un mensaje corto. No se automatiza.", "fruit buyer importer", "Nombre, cargo y empresa; nunca correos inventados.", "Contacto manual; LinkedIn prohíbe la automatización."),
        new("referidos", "Recomendaciones de clientes actuales", "Pregunte a cada cliente satisfecho a quién más le serviría la fruta.", null, "Organización, persona y quién la recomendó.", "Relación iniciada por la recomendación; pida permiso para contactar."),
    ];

    public static readonly IReadOnlyList<CallScript> Scripts =
    [
        new("primera", "Primera llamada", "es",
            "1. Saludo: «Buenos días, le habla {remitente}, de {organizacion_propia}. ¿Hablo con quien compra la fruta?»\n" +
            "2. Motivo en una frase: somos productores de {producto} en Costa Rica y tenemos fruta fresca de {temporada}.\n" +
            "3. Pregunta: «¿Ustedes venden o usan {producto}? ¿Cuánto mueven por semana?»\n" +
            "4. Propuesta: «¿Le enviamos una muestra para que la pruebe sin compromiso?»\n" +
            "5. Cierre: confirme dirección para la muestra o una fecha para volver a llamar. Anote el resultado."),
        new("seguimiento", "Seguimiento de muestra", "es",
            "1. «¿Pudieron probar la muestra que les enviamos?»\n2. Calidad: ¿cómo la encontraron?\n3. Precio: ¿qué precio por kilo manejan?\n" +
            "4. Puntualidad y formato: ¿qué empaque y qué día de entrega les sirve?\n5. Siguiente paso: cotización o primer pedido pequeño."),
    ];

    /// <summary>Pasos de la secuencia estándar (requisitos §7.2): día 0, 4, 9 y 16. Marcadores: {nombre} {organizacion} {kit} {remitente}.</summary>
    public static IReadOnlyList<OutreachStep> Sequence(string language) => language == "en"
        ?
        [
            new(0, MarketChannel.Email, "Costa Rican rambutan for {organizacion}: sheet and sample", "Hello {nombre},\n\nWe are a small producers' association in Costa Rica. Here is our one-page sheet and weekly availability: {kit}\n\nIf useful, we can send a sample. Would a short call help?\n\nBest regards,\n{remitente}"),
            new(4, MarketChannel.Email, "Weekly availability of rambutan", "Hello {nombre},\n\nFollowing up with our weekly availability for the coming weeks: {kit}\n\nWe can adapt the packaging to your needs.\n\nBest regards,\n{remitente}"),
            new(9, MarketChannel.Email, "Shall we send you a sample?", "Hello {nombre},\n\nThe best way to judge the fruit is to try it. Would you like us to send a sample to {organizacion}?\n\nBest regards,\n{remitente}"),
            new(16, MarketChannel.Email, "Closing the loop", "Hello {nombre},\n\nI won't write again about this. If rambutan becomes interesting for {organizacion}, our sheet stays here: {kit}\n\nThank you for your time,\n{remitente}"),
        ]
        :
        [
            new(0, MarketChannel.Email, "Mamón chino de Costa Rica para {organizacion}: ficha y muestra", "Hola {nombre}:\n\nSomos una asociación de pequeños productores. Le compartimos la ficha de una página y la disponibilidad semanal: {kit}\n\nSi le sirve, le enviamos una muestra. ¿Coordinamos una llamada corta?\n\nSaludos,\n{remitente}"),
            new(4, MarketChannel.Email, "Disponibilidad semanal de mamón chino", "Hola {nombre}:\n\nLe compartimos la disponibilidad de las próximas semanas: {kit}\n\nPodemos adaptar el empaque a lo que necesite.\n\nSaludos,\n{remitente}"),
            new(9, MarketChannel.Email, "¿Le enviamos una muestra?", "Hola {nombre}:\n\nLa mejor forma de conocer la fruta es probarla. ¿Le enviamos una muestra a {organizacion}?\n\nSaludos,\n{remitente}"),
            new(16, MarketChannel.Email, "Cierro el tema", "Hola {nombre}:\n\nNo le escribiremos más sobre esto. Si el mamón chino llega a interesarle a {organizacion}, la ficha queda aquí: {kit}\n\nGracias por su tiempo,\n{remitente}"),
        ];
}

internal sealed record OutreachStep(int Day, MarketChannel Channel, string Subject, string Body);

/// <summary>Guarda y lee cada sección de la configuración de Mercado (JSON por clave).</summary>
internal sealed class MarketSettingsStore(CosechaDbContext db, Stamper stamper)
{
    public const string Weights = "weights";
    public const string Costs = "costs";
    public const string Sender = "sender";
    public const string Kit = "kit";
    public const string Roadmap = "roadmap";
    public const string Sources = "sources";
    public const string Scripts = "scripts";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new JsonStringEnumConverter() },
    };

    public async Task<T> GetAsync<T>(string key, Func<T> fallback, CancellationToken ct)
    {
        var row = await db.MarketSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key, ct);
        return row is null ? fallback() : JsonSerializer.Deserialize<T>(row.ValueJson, Json) ?? fallback();
    }

    public async Task<(T Value, uint Version)> GetVersionedAsync<T>(string key, Func<T> fallback, CancellationToken ct)
    {
        var row = await db.MarketSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key, ct);
        return row is null ? (fallback(), 0u) : (JsonSerializer.Deserialize<T>(row.ValueJson, Json) ?? fallback(), row.Version);
    }

    /// <summary>Guarda la sección. Con <paramref name="version"/> comprueba que nadie la cambió antes (409 si cambió).</summary>
    public async Task SaveAsync<T>(string key, T value, uint? version, CancellationToken ct)
    {
        var row = await db.MarketSettings.FirstOrDefaultAsync(s => s.Key == key, ct);
        var json = JsonSerializer.Serialize(value, Json);
        if (row is null)
        {
            db.MarketSettings.Add(new MarketSetting { Key = key, ValueJson = json, UpdatedAt = stamper.Now, UpdatedBy = stamper.UserId });
        }
        else
        {
            if (version is { } expected)
            {
                db.Entry(row).Property(x => x.Version).OriginalValue = expected;
            }

            row.ValueJson = json;
            row.UpdatedAt = stamper.Now;
            row.UpdatedBy = stamper.UserId;
        }

        await db.SaveChangesAsync(ct);
    }

    public Task<ScoreWeights> WeightsAsync(CancellationToken ct) => GetAsync(Weights, () => new ScoreWeights(), ct);

    public Task<CostModel> CostsAsync(CancellationToken ct) => GetAsync(Costs, () => new CostModel(), ct);

    public Task<SenderSettings> SenderAsync(CancellationToken ct) => GetAsync(Sender, () => new SenderSettings(), ct);

    public Task<KitSettings> KitAsync(CancellationToken ct) => GetAsync(Kit, () => new KitSettings(), ct);

    public Task<IReadOnlyList<RoadmapTask>> RoadmapAsync(CancellationToken ct) => GetAsync(Roadmap, () => MarketDefaults.Roadmap, ct);

    public Task<IReadOnlyList<SourceRecipe>> SourcesAsync(CancellationToken ct) => GetAsync(Sources, () => MarketDefaults.Sources, ct);

    public Task<IReadOnlyList<CallScript>> ScriptsAsync(CancellationToken ct) => GetAsync(Scripts, () => MarketDefaults.Scripts, ct);
}
