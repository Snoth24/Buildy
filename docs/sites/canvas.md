# Lienzo libre (Stencils)

Edición drag & drop de objetos posicionados dentro de una sección de tipo `canvas`.
Front: `src/frontend/buildy-portal/src/app/features/builder/canvas-editor/`.
API: `Sites` (`CanvasContent`, `SavePageSections`, `GetCanvasObjectUsage`) y `Billing`
(límite `ObjectsPerWebsite`).

## Modelo

Un lienzo es una sección más de la página (`type = "canvas"`), así que usa el mismo flujo de
guardado (`PUT /api/sites/pages/{pageId}/sections`, autoguardado, borradores locales,
conflictos, deshacer/rehacer) y de publicación (snapshot) que el resto de secciones.

```json
{
  "width": 1200, "height": 600, "background": "#ffffff",
  "objects": [
    { "id": "3f0c…", "type": "button", "x": 40, "y": 40, "width": 160, "height": 44,
      "rotation": 0, "z": 0, "text": "Comprar", "href": "https://…",
      "fill": "#4f46e5", "color": "#ffffff", "strokeWidth": 0, "opacity": 1, "radius": 8, "fontSize": 16 }
  ]
}
```

| Campo | Regla (la valida el API; el editor aplica las mismas) |
|---|---|
| `width` / `height` | Tamaño de diseño en px: 320–1920 / 100–6000 |
| `id` | GUID, único dentro del lienzo (estable entre guardados) |
| `type` | `rectangle`, `note`, `text`, `label`, `link`, `heading`, `button`, `select`, `checkbox`, `radio`, `textarea`, `text-input` |
| `x`, `y`, `width`, `height` | ≥ 4 px y dentro del lienzo |
| `z` | Orden visual 0–100000 |
| `rotation`, `opacity`, `radius`, `strokeWidth`, `fontSize` | ±360°, 0–1, 0–500, 0–20, 8–120 |
| `fill`, `stroke`, `color`, `background` | Solo hex (`#rgb` / `#rrggbb`) |
| `text` | Texto plano (sin marcado), máx. 1000 |
| `href` | Solo `link` y `button`; URL segura (`https`, `mailto`, `tel`, relativa, `#ancla`); si no, se descarta |
| `options` | Solo `select` y `radio`; máx. 20 de 80 caracteres |
| `checked` | Solo `checkbox` y `radio` |

Cualquier otra clave se descarta: no se guarda HTML ni CSS arbitrario. Máx. 1000 objetos por
lienzo y 512 KB por sección. Un lienzo inválido devuelve 400 `Sites.InvalidCanvasContent`
indicando el objeto.

## Sitio publicado

El renderer genera HTML estático y semántico con marcado fijo por tipo: `h2`, `p`, `span`,
`aside` (nota), `a` (enlace/botón, con `rel="noopener noreferrer"` si es externo),
`select`/`label`+`input`/`fieldset` con `aria-label`, `textarea`, `input`. El rectángulo es
decorativo (`aria-hidden`). Los objetos se leen en orden de lectura (arriba→abajo,
izquierda→derecha).

Responsive: en pantallas anchas el lienzo mantiene su proporción (`aspect-ratio`) y los
objetos se posicionan en porcentajes con letra en `cqw`, así escalan con el ancho. En móviles
(≤ 640 px) los objetos se apilan en una columna en orden de lectura y se ocultan los
rectángulos decorativos, para evitar textos diminutos o superpuestos.

## Límite `ObjectsPerWebsite`

- Configurado en el catálogo de Billing (`BillingPlan.ObjectsPerWebsite`): **Free = 400**.
  Pro y Business no tienen valor (sin límite) hasta que producto lo defina; no se inventó.
- Cuenta los objetos guardados de **todas las páginas** del sitio. Eliminar un objeto libera
  cupo.
- El API es la autoridad: al guardar una página calcula cuántos objetos agrega respecto a lo
  guardado y, si es > 0, reserva ese cupo en Billing (`RegisterScopedUsageAsync`, transacción
  serializable, ámbito = id del sitio) antes de guardar. Dos guardados simultáneos no pueden
  superar el límite; si el guardado falla, la reserva se libera. Duplicar un sitio reserva sus
  objetos; eliminarlo los libera.
- Se aplica a agregar, duplicar objeto, pegar, duplicar sección e importar (cualquier
  guardado que aumente objetos), porque todos pasan por el mismo guardado.
- Si un cambio de plan deja el sitio por encima del límite, se pueden editar y eliminar
  objetos (esos guardados no agregan), pero no agregar.
- Respuesta al superar: 403 `Sites.PlanLimitExceeded` con el plan, el límite y el uso.

`GET /api/sites/websites/{id}/canvas-objects/usage` devuelve el uso guardado y el límite.
El editor muestra “Plan: {nombre} — {actual}/{límite} objetos”, deshabilita los stencils y
rechaza soltar al llegar al límite explicando el motivo, con el CTA **Mejorar plan**
(`/billing`). Si el API rechaza un guardado (por ejemplo, otra pestaña usó el cupo), el editor
refresca el uso y lo explica; los cambios quedan en el borrador local.

## Editor

- **Stencils** (panel izquierdo): búsqueda (sin acentos, también en inglés) y categorías.
  Arrastrar al lienzo o hacer clic / Enter para agregar (alternativa accesible).
- **Lienzo**: zoom 25–200 % y *Ajustar*; arrastrar para mover; 8 asas para redimensionar.
  Las coordenadas se convierten con `toCanvasPoint` (rect del lienzo escalado ÷ zoom), por lo
  que funcionan con scroll y zoom. Un arrastre se guarda como un único paso de historial.
- **Teclado** (fuera de campos de texto): Supr/Retroceso elimina, flechas mueven (Mayús: 10 px),
  Ctrl+D duplica, Ctrl+C / Ctrl+V copia y pega, Esc deselecciona. Escribir en un campo nunca
  elimina el objeto.
- **Propiedades** (panel derecho): X/Y, ancho/alto, rotación, texto, enlace, opciones,
  marcado, relleno, borde, opacidad, radio, letra; Duplicar, Al frente, Al fondo, Eliminar.
  Sin selección: nombre, visibilidad, alto y fondo del lienzo y lista accesible de objetos.

## Limitaciones conocidas

- La rotación se aplica en el sitio publicado y en el editor, pero las asas no rotan con el
  objeto.
- Sin selección múltiple, alineación ni ajuste a cuadrícula.
- El ancho de diseño es fijo (1200 px por defecto); no se edita desde el panel.
- La atomicidad entre guardados concurrentes depende de la transacción serializable de
  SQL Server; las pruebas con InMemory la verifican con un doble determinista.
