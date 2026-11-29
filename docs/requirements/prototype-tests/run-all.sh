#!/usr/bin/env bash
# Ejecuta todas las comprobaciones de los prototipos. Requisitos: Node 20+ y `npm install` en esta carpeta.
set -u
cd "$(dirname "$0")"
R=..
fail=0
run() { echo; echo "── $1"; shift; "$@" || fail=1; }
run "Cosecha · algoritmo de reparto (casos 1–5 del plan de pruebas del MVP + propiedades)" node $R/cosecha/prototype/allocation.test.js
run "Cosecha · app por roles" node smoke.js $R/cosecha/prototype t-cosecha.js
run "Cosecha · módulo Mercado" node smoke.js $R/cosecha/prototype t-mercado.js
run "Brisa · lógica de fechas (vectores V1–V10, criterios AC1–AC7 y casos del inventario)" node $R/brisa/prototype/logic.test.js
run "Brisa · app por roles (persona, nueva, sin acceso, sin sesión, error)" node smoke.js $R/brisa/prototype t-brisa.js
run "Reglas duras de diseño (sin morado ni símbolos de IA)" node check-hard-rules.js
run "Contraste WCAG de las paletas" python3 contrast.py
run "Guías de Cosecha: cada captura abre en su rol y estado" node check-manuals.js
echo; [ $fail -eq 0 ] && echo "TODO EN VERDE" || echo "HAY FALLOS"
exit $fail
