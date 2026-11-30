// Ficha comercial de una página del kit de Cosecha (requisitos §6.5). Plantilla fija: los datos llegan solo por data.json
// y cada cadena se imprime como texto. La disponibilidad es la oferta prometible por semana; nunca nombra productores.
#let d = json("data.json")
#let green = rgb("#1d6a43")
#let ink = rgb("#17201b")
#let muted = rgb("#55625a")
#let line-color = rgb("#d5dcd3")

#set document(title: d.title)
#set page(paper: "a4", margin: (x: 1.6cm, y: 1.4cm))
#set text(font: "Liberation Sans", size: 9.5pt, lang: d.lang, fill: ink, ligatures: false, hyphenate: false)
#set par(leading: 0.55em)

#grid(
  columns: (1fr, auto),
  column-gutter: 1cm,
  [
    #text(size: 20pt, weight: "bold", fill: green)[#d.title]
    #if d.subtitle != "" [ \ #text(size: 11pt, fill: muted)[#d.subtitle] ]
    #if d.description != "" [ #v(0.3cm) #d.description ]
  ],
  if d.qr != "" {
    align(center)[
      #image(bytes(d.qr), format: "svg", width: 3.2cm)
      #text(size: 7.5pt, fill: muted)[#d.labels.scan]
    ]
  },
)

#v(0.4cm)
#line(length: 100%, stroke: 0.6pt + line-color)
#v(0.2cm)

#grid(
  columns: (1fr, 1fr),
  column-gutter: 1cm,
  [
    #text(weight: "bold", fill: green)[#d.labels.facts]
    #v(0.1cm)
    #table(
      columns: (auto, 1fr),
      stroke: none,
      inset: (x: 0pt, y: 3pt),
      ..d.facts.map(f => (text(fill: muted)[#f.label], [#f.value])).flatten()
    )
  ],
  [
    #text(weight: "bold", fill: green)[#d.labels.availability]
    #v(0.15cm)
    #let top = calc.max(1, ..d.weeks.map(w => w.kg))
    #for w in d.weeks [
      #grid(
        columns: (2.2cm, 1fr, 1.8cm),
        align: (left, left + horizon, right),
        text(fill: muted)[#w.label],
        box(width: 100%, height: 7pt, fill: rgb("#e8efe9"), radius: 2pt)[
          #box(width: w.kg / top * 100%, height: 7pt, fill: green, radius: 2pt)
        ],
        [#w.text],
      )
      #v(-0.15cm)
    ]
    #v(0.1cm)
    #text(size: 7.5pt, fill: muted)[#d.labels.availabilityNote]
  ],
)

#if d.certifications.len() > 0 [
  #v(0.3cm)
  #text(weight: "bold", fill: green)[#d.labels.documents]
  #v(0.1cm)
  #for c in d.certifications [ • #c.name — #text(fill: muted)[#c.status] \ ]
]

#if d.faq.len() > 0 [
  #v(0.3cm)
  #text(weight: "bold", fill: green)[#d.labels.faq]
  #v(0.1cm)
  #for q in d.faq [
    #text(weight: "bold")[#q.question] \
    #q.answer
    #v(0.1cm)
  ]
]

#place(bottom, [
  #line(length: 100%, stroke: 0.6pt + line-color)
  #text(size: 8.5pt, fill: muted)[#d.contact]
])
