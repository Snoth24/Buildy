/**
 * Canvas (Stencils) contracts: the props of a `canvas` section and the website object usage.
 * The API validates them (Sites CanvasContent) and counts the objects against the plan's
 * ObjectsPerWebsite limit (docs/sites/canvas.md).
 */

export const CANVAS_OBJECT_TYPES = [
  'rectangle',
  'note',
  'text',
  'label',
  'link',
  'heading',
  'button',
  'select',
  'checkbox',
  'radio',
  'textarea',
  'text-input'
] as const;

export type CanvasObjectType = (typeof CANVAS_OBJECT_TYPES)[number];

/** One positioned object. Coordinates and sizes are px of the canvas design size. */
export interface CanvasObjectDto {
  /** Stable identity (GUID) kept across saves. */
  id: string;
  type: CanvasObjectType;
  x: number;
  y: number;
  width: number;
  height: number;
  /** Degrees, -360..360. */
  rotation: number;
  /** Visual order (higher is in front). */
  z: number;
  text?: string;
  href?: string;
  options?: string[];
  checked?: boolean;
  fill?: string;
  stroke?: string;
  strokeWidth: number;
  /** 0..1 */
  opacity: number;
  radius: number;
  fontSize: number;
  color?: string;
}

/** Props of a `canvas` section: a fixed design size; published pages scale it to the screen. */
export interface CanvasPropsDto {
  width: number;
  height: number;
  background?: string;
  objects: CanvasObjectDto[];
}

/** GET /api/sites/websites/{id}/canvas-objects/usage */
export interface CanvasObjectUsageDto {
  websiteId: string;
  /** Objects saved in every page of the website. */
  current: number;
  /** Plan limit; null when the plan does not configure one. */
  limit: number | null;
  planName?: string | null;
  canAdd: boolean;
}
