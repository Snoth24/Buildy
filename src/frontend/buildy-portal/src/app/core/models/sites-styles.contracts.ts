/**
 * Sites API Contracts - Global Styles
 */

export interface GlobalStylesDto {
  colors: ColorPaletteDto;
  typography: TypographyDto;
  spacing: SpacingDto;
  borderRadius: BorderRadiusDto;
  shadows: ShadowsDto;
  breakpoints: BreakpointsDto;
}

export interface ColorPaletteDto {
  primary: ColorShadeDto;
  secondary: ColorShadeDto;
  accent: ColorShadeDto;
  neutral: ColorShadeDto;
  success: ColorShadeDto;
  warning: ColorShadeDto;
  error: ColorShadeDto;
  background: BackgroundColorsDto;
  text: TextColorsDto;
}

export interface ColorShadeDto {
  50: string;
  100: string;
  200: string;
  300: string;
  400: string;
  500: string;
  600: string;
  700: string;
  800: string;
  900: string;
  950: string;
}

export interface BackgroundColorsDto {
  primary: string;
  secondary: string;
  tertiary: string;
  inverse: string;
}

export interface TextColorsDto {
  primary: string;
  secondary: string;
  muted: string;
  inverse: string;
  link: string;
}

export interface TypographyDto {
  fontFamilies: FontFamilyDto;
  fontSizes: FontSizeDto;
  fontWeights: FontWeightDto;
  lineHeights: LineHeightDto;
  letterSpacings: LetterSpacingDto;
}

export interface FontFamilyDto {
  sans: string;
  serif: string;
  mono: string;
  display: string;
}

export interface FontSizeDto {
  xs: string;
  sm: string;
  base: string;
  lg: string;
  xl: string;
  '2xl': string;
  '3xl': string;
  '4xl': string;
  '5xl': string;
}

export interface FontWeightDto {
  light: number;
  normal: number;
  medium: number;
  semibold: number;
  bold: number;
  extrabold: number;
}

export interface LineHeightDto {
  none: number;
  tight: number;
  snug: number;
  normal: number;
  relaxed: number;
  loose: number;
}

export interface LetterSpacingDto {
  tighter: string;
  tight: string;
  normal: string;
  wide: string;
  wider: string;
  widest: string;
}

export interface SpacingDto {
  0: string;
  1: string;
  2: string;
  3: string;
  4: string;
  5: string;
  6: string;
  8: string;
  10: string;
  12: string;
  16: string;
  20: string;
  24: string;
  32: string;
  40: string;
  48: string;
  64: string;
  80: string;
  96: string;
}

export interface BorderRadiusDto {
  none: string;
  sm: string;
  md: string;
  lg: string;
  xl: string;
  '2xl': string;
  full: string;
}

export interface ShadowsDto {
  sm: string;
  md: string;
  lg: string;
  xl: string;
  '2xl': string;
  inner: string;
}

export interface BreakpointsDto {
  sm: string;
  md: string;
  lg: string;
  xl: string;
  '2xl': string;
}

// ============================================================================
// SECTION & COMPONENT STYLES
// ============================================================================

export interface SectionStylesDto {
  padding?: SpacingValue;
  margin?: SpacingValue;
  backgroundColor?: string;
  backgroundImage?: string;
  backgroundSize?: string;
  backgroundPosition?: string;
  backgroundRepeat?: string;
  minHeight?: string;
  maxWidth?: string;
  borderRadius?: BorderRadiusValue;
  border?: BorderValue;
  boxShadow?: ShadowValue;
  opacity?: number;
  transform?: string;
  zIndex?: number;
}

export interface ComponentStylesDto extends SectionStylesDto {
  width?: string;
  height?: string;
  display?: string;
  flexDirection?: string;
  justifyContent?: string;
  alignItems?: string;
  gap?: SpacingValue;
  textAlign?: string;
  fontSize?: FontSizeValue;
  fontWeight?: FontWeightValue;
  lineHeight?: LineHeightValue;
  color?: string;
  fontFamily?: string;
}

export type SpacingValue = string;
export type BorderRadiusValue = string;
export type BorderValue = string;
export type ShadowValue = string;
export type FontSizeValue = string;
export type FontWeightValue = string | number;
export type LineHeightValue = string | number;