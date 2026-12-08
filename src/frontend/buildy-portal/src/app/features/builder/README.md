# Constructor visual (Tarea 9)

Propietario: Agente C (`src/frontend/buildy-portal/src/app/features/builder/**`).
Ruta: `builder/:siteId` (declarada por B en `app.routes.ts`, carga `builder.routes.ts`).

## Qué permite

- Agregar las 12 `SectionTypes` de §3.10 (hero, about, services, gallery, testimonials,
  contact, form, cta, whatsapp, text, image, footer): clic en la paleta (se inserta debajo de
  la sección seleccionada) o arrastrar al lienzo en la posición exacta.
- Reordenar con drag & drop (`@angular/cdk`) o con flechas; duplicar, ocultar y eliminar.
- Editar textos, botones, enlaces, imágenes (URL, subida o biblioteca de medios), colores,
  listas (servicios, galería, testimonios) y espaciado, con avisos no bloqueantes
  (enlace inseguro, falta texto alternativo, número de WhatsApp sin código de país…).
- Vista previa responsive (escritorio, tablet 768 px, móvil 375 px) y modo "Vista previa"
  sin controles, que oculta las secciones no visibles igual que el sitio publicado.
- Deshacer / rehacer (Ctrl+Z, Ctrl+Y / Ctrl+Shift+Z) y guardar (Ctrl+S).
- Múltiples páginas: cambiar de página y crear nuevas (el API aplica `PagesPerWebsite`).

- **Lienzo libre (Stencils)**: la sección `canvas` abre un editor propio (panel Stencils,
  lienzo con zoom, mover/redimensionar, propiedades) con el contador del límite
  `ObjectsPerWebsite`. Ver [docs/sites/canvas.md](../../../../../../../docs/sites/canvas.md).

La vista previa usa el mismo `shared/section-renderer` que el sitio publicado, por lo que
representa el contenido guardado.

## Guardado automático y recuperación de cambios

1. Cada cambio se refleja al instante en un borrador local (`localStorage`,
   clave `buildy.builder.draft.v1.{siteId}.{pageId}`) junto con la versión del servidor en
   la que se basó (`page.updatedAt`).
2. Tras 1,5 s sin cambios se guardan todas las páginas modificadas con
   `PUT /api/sites/pages/{pageId}/sections`. Al terminar sin errores se borra el borrador.
3. Si la pestaña se cierra o el guardado falla, al volver se ofrece **Recuperar cambios** o
   **Descartar**. Si el servidor cambió desde entonces se avisa antes de recuperar.
4. Conflicto simple: antes de guardar se consulta `GET /api/sites/pages/{pageId}`; si su
   `updatedAt` no coincide con la versión base (otra sesión guardó) o el API responde
   409/412, se pausa el autoguardado y el usuario elige **Conservar mis cambios** o
   **Usar la del servidor**. No se publica mientras haya un conflicto sin resolver.
5. "Publicar" guarda primero todo lo pendiente; al salir del builder (`canDeactivate`) se
   intenta guardar y, si no se puede, se pide confirmación.

## Seguridad (XSS)

- La vista previa nunca usa `innerHTML`: el renderer usa interpolación de Angular y
  `sanitizeSafeUrl`.
- `utils/section-sanitizer.ts` limpia lo que se envía al servidor y lo que se restaura de
  `localStorage` (entrada no confiable): solo texto plano, URLs `http(s)`/`mailto`/`tel`/
  relativas, imágenes `https` o relativas, colores hex y valores CSS simples; descarta tipos
  de sección desconocidos y limita longitudes y número de elementos. El servidor vuelve a
  sanitizar.

## Estructura

| Carpeta | Contenido |
|---|---|
| `builder.component.ts` | Shell: layout, banners (borradores, conflicto, error), atajos de teclado |
| `state/builder.store.ts` | Estado con Signals, operaciones, historial, autoguardado y conflictos |
| `state/builder-draft-storage.ts` | Borradores locales |
| `data/builder-data-source.ts` | Acceso a datos (abstracción + implementación HTTP sobre `BuildyApiService`) |
| `schema/section-schema.ts` | Campos editables y contenido por defecto de cada `SectionType` |
| `utils/section-sanitizer.ts` | Sanitización de secciones |
| `palette/`, `canvas/`, `inspector/`, `toolbar/` | Componentes de la interfaz |
| `canvas-editor/` | Lienzo libre: modelo (`canvas-model.ts`), Stencils, editor, propiedades y contador |
| `testing/fake-builder-data-source.ts` | API en memoria para pruebas unitarias |

## API simulada

Con `environment.useMocks = true` las llamadas las responde el interceptor de mocks del
portal (de B). El builder solo depende de `BuilderDataSource`; para aislarlo de otra API basta
con proveer otra implementación en `builder.component.ts`. Las pruebas usan
`FakeBuilderDataSource`.

## Pruebas

`npm run test:ci` ejecuta `state/builder.store.spec.ts`, `state/builder.store.canvas.spec.ts`,
`utils/section-sanitizer.spec.ts`, `canvas-editor/canvas-model.spec.ts`,
`canvas-editor/canvas-editor.component.spec.ts` y `builder.component.spec.ts`.
