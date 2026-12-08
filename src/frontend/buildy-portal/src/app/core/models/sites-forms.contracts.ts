/**
 * Sites API Contracts - Forms
 */

export interface FormDto {
  id: string;
  websiteId: string;
  pageId: string;
  sectionId: string;
  componentId: string;
  name: string;
  fields: FormFieldDto[];
  settings: FormSettingsDto;
  submissionsCount: number;
  createdAt: string;
  updatedAt: string;
}

export interface FormFieldDto {
  id: string;
  type: FormFieldType;
  label: string;
  placeholder?: string;
  helpText?: string;
  isRequired: boolean;
  order: number;
  validation?: FormFieldValidationDto;
  options?: FormFieldOptionDto[];
  defaultValue?: unknown;
  conditionalLogic?: ConditionalLogicDto;
}

export type FormFieldType =
  | 'text'
  | 'email'
  | 'phone'
  | 'number'
  | 'textarea'
  | 'select'
  | 'multiselect'
  | 'radio'
  | 'checkbox'
  | 'switch'
  | 'date'
  | 'datetime'
  | 'file'
  | 'hidden'
  | 'recaptcha'
  | 'html'
  | 'divider'
  | 'section';

export interface FormFieldValidationDto {
  minLength?: number;
  maxLength?: number;
  min?: number;
  max?: number;
  pattern?: string;
  customMessage?: string;
}

export interface FormFieldOptionDto {
  label: string;
  value: string;
  isDefault?: boolean;
}

export interface ConditionalLogicDto {
  showWhen: ConditionalRuleDto[];
}

export interface ConditionalRuleDto {
  fieldId: string;
  operator: 'equals' | 'not_equals' | 'contains' | 'not_contains' | 'is_empty' | 'is_not_empty' | 'greater_than' | 'less_than';
  value: unknown;
}

export interface FormSettingsDto {
  submitButtonText: string;
  successMessage: string;
  errorMessage: string;
  redirectUrl?: string;
  sendEmailNotification: boolean;
  notificationEmails: string[];
  sendWhatsappNotification: boolean;
  whatsappNumbers: string[];
  enableHoneypot: boolean;
  enableRecaptcha: boolean;
  recaptchaSiteKey?: string;
  limitSubmissions: boolean;
  maxSubmissions?: number;
  submissionPeriod?: 'hour' | 'day' | 'week' | 'month';
}

export interface FormSubmissionDto {
  id: string;
  formId: string;
  websiteId: string;
  pageId: string;
  data: Record<string, unknown>;
  leadId?: string;
  userAgent?: string;
  ipAddress?: string;
  referrer?: string;
  utmData?: UtmDataDto;
  createdAt: string;
}

export interface UtmDataDto {
  source?: string;
  medium?: string;
  campaign?: string;
  content?: string;
  term?: string;
}