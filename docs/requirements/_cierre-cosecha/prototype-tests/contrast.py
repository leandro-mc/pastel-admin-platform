#!/usr/bin/env python3
"""Verifica el contraste WCAG 2.x de los pares texto/fondo de las paletas de los prototipos (incluye Cosecha unificado y barra de desarrollo).
Texto normal >= 4.5:1 (AA). Componentes de interfaz y texto grande >= 3:1.
Uso: python3 contrast.py   (código de salida != 0 si algún par falla)"""
import sys

def lum(h):
    h = h.lstrip("#"); r, g, b = (int(h[i:i + 2], 16) / 255 for i in (0, 2, 4))
    f = lambda c: c / 12.92 if c <= 0.03928 else ((c + 0.055) / 1.055) ** 2.4
    return 0.2126 * f(r) + 0.7152 * f(g) + 0.0722 * f(b)

def ratio(a, b):
    la, lb = sorted((lum(a), lum(b)), reverse=True)
    return (la + 0.05) / (lb + 0.05)

# (app/tema, descripción, primer plano, fondo, mínimo)
T, UI = 4.5, 3.0
PAIRS = [
    # Cosecha
    ("Cosecha claro", "texto sobre fondo", "#17201b", "#f3f5f1", T), ("Cosecha claro", "texto secundario sobre tarjeta", "#55625a", "#ffffff", T), ("Cosecha claro", "botón (texto sobre verde)", "#ffffff", "#1d6a43", T),
    ("Cosecha claro", "chip ok", "#1d6a43", "#dff0e6", T), ("Cosecha claro", "chip atención", "#8a5200", "#fdf0d6", T), ("Cosecha claro", "chip error", "#9b1c1c", "#fbe3e1", T), ("Cosecha claro", "acción sobre tarjeta", "#1d6a43", "#ffffff", T),
    ("Cosecha claro", "punto de marca (componente)", "#d1304a", "#f3f5f1", UI),
    ("Cosecha oscuro", "texto sobre tarjeta", "#eaf0ec", "#1b231e", T), ("Cosecha oscuro", "texto secundario", "#a9b6ae", "#1b231e", T), ("Cosecha oscuro", "botón (texto sobre verde)", "#0c1a12", "#5fc08a", T),
    ("Cosecha oscuro", "chip ok", "#5fc08a", "#183a28", T), ("Cosecha oscuro", "chip atención", "#f1bf6a", "#3a2e13", T), ("Cosecha oscuro", "chip error", "#ff9a94", "#3d1c1b", T),
    ("Cosecha campo", "texto en modo campo (negro sobre blanco)", "#000000", "#ffffff", T),
    # Pares añadidos tras revisar el CSS (tres defectos reales corregidos: aviso de Cosecha y error de Ágora en oscuro)

    # ── v2: paletas nuevas ──
    ("Cosecha claro", "texto sobre superficie suave", "#17201b", "#e8efe9", T), ("Cosecha claro", "encabezado de tabla (mut sobre soft)", "#55625a", "#e8efe9", T), ("Cosecha oscuro", "texto sobre superficie suave", "#eaf0ec", "#222d26", T), ("Cosecha oscuro", "encabezado de tabla (mut sobre soft)", "#a9b6ae", "#222d26", T),
    ("Cosecha claro", "texto secundario sobre fondo", "#55625a", "#f3f5f1", T), ("Cosecha oscuro", "texto secundario sobre fondo", "#a9b6ae", "#121714", T),
    ("Cosecha claro", "burbuja propia (ink sobre ok-bg)", "#17201b", "#dff0e6", T), ("Cosecha oscuro", "burbuja propia (ink sobre ok-bg)", "#eaf0ec", "#183a28", T),
    ("Cosecha claro", "interruptor activo (texto sobre ink)", "#f3f5f1", "#17201b", T), ("Cosecha oscuro", "interruptor activo (texto sobre ink)", "#121714", "#eaf0ec", T),
    ("Cosecha claro", "enlace sobre fondo", "#1d6a43", "#f3f5f1", T), ("Cosecha oscuro", "enlace sobre fondo", "#5fc08a", "#121714", T),
    ("Cosecha oscuro", "aviso (pill) sobre warn-bg", "#f1bf6a", "#3a2e13", T),
    ("Barra de desarrollo", "claro: texto sobre franja 1", "#4a3b00", "#fff3bf", T), ("Barra de desarrollo", "claro: texto sobre franja 2", "#4a3b00", "#fff9db", T), ("Barra de desarrollo", "oscuro: texto sobre franja 1", "#f6e7a0", "#3b3410", T), ("Barra de desarrollo", "oscuro: texto sobre franja 2", "#f6e7a0", "#2f2a0d", T),
]

def main():
    bad = 0
    for app, d, fg, bg, mn in PAIRS:
        r = ratio(fg, bg); ok = r >= mn; bad += not ok
        print(f"{'OK  ' if ok else 'FALLA'} {r:5.2f}:1 (mín {mn})  {app:15} {d:45} {fg} sobre {bg}")
    print(f"\n{len(PAIRS) - bad}/{len(PAIRS)} pares cumplen")
    sys.exit(1 if bad else 0)

if __name__ == "__main__":
    main()
