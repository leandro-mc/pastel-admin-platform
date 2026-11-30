// Cotización de Cosecha (requisitos §6.6). Plantilla fija: los datos llegan solo por data.json; cada cadena es texto.
#let d = json("data.json")
#let green = rgb("#1d6a43")
#let ink = rgb("#17201b")
#let muted = rgb("#55625a")
#let line-color = rgb("#d5dcd3")

#set document(title: d.title)
#set page(paper: "a4", margin: (x: 1.8cm, y: 1.6cm))
#set text(font: "Liberation Sans", size: 9.5pt, lang: d.lang, fill: ink, ligatures: false, hyphenate: false)

#grid(
  columns: (1fr, auto),
  [
    #text(size: 13pt, weight: "bold", fill: green)[#d.seller.name]
    #if d.seller.address != "" [ \ #text(fill: muted)[#d.seller.address] ]
    #if d.seller.email != "" [ \ #text(fill: muted)[#d.seller.email] ]
  ],
  align(right)[
    #text(size: 16pt, weight: "bold")[#d.title] \
    #text(fill: muted)[#d.labels.date: #d.date] \
    #text(fill: muted)[#d.labels.validUntil: #d.validUntil]
  ],
)

#v(0.5cm)
#grid(
  columns: (1fr, 1fr),
  column-gutter: 1cm,
  [
    #text(fill: muted)[#d.labels.buyer] \
    #text(weight: "bold")[#d.buyer.name] \
    #d.buyer.country
  ],
  [
    #text(fill: muted)[#d.labels.terms] \
    #text(weight: "bold")[#d.incoterm] #if d.place != "" [ · #d.place ] \
    #d.labels.currency: #d.currency
  ],
)

#v(0.4cm)
#table(
  columns: (1fr, auto, auto, auto),
  align: (left, right, right, right),
  stroke: (x, y) => if y == 0 { (bottom: 0.8pt + ink) } else { (bottom: 0.4pt + line-color) },
  inset: (x: 4pt, y: 5pt),
  table.header(
    text(weight: "bold")[#d.labels.description],
    text(weight: "bold")[#d.labels.kg],
    text(weight: "bold")[#d.labels.price],
    text(weight: "bold")[#d.labels.subtotal],
  ),
  ..d.lines.map(l => ([#l.description], [#l.kg], [#l.price], [#l.subtotal])).flatten(),
)
#align(right)[#text(size: 11pt, weight: "bold")[#d.labels.total: #d.total]]

#v(0.5cm)
#text(weight: "bold", fill: green)[#d.labels.payment] \
#d.paymentTerms

#if d.notes != "" [
  #v(0.3cm)
  #text(weight: "bold", fill: green)[#d.labels.notes] \
  #d.notes
]

#place(bottom, text(size: 8pt, fill: muted)[#d.labels.footer])
