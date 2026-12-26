export type ReferenceType = 'markdown' | 'website';
export type ReferenceDocumentStatus = 'Draft' | 'Published' | 'Unpublished';

export interface ReferenceDocumentSummary {
  id: string;
  title: string;
  slug: string;
  description: string | null;
  referenceType: ReferenceType;
  externalUrl: string | null;
  categoryId: string | null;
  categoryName: string | null;
  tags: string[];
  status: ReferenceDocumentStatus;
  contentLengthBytes: number;
  sourceFileName: string | null;
  uploadedByUserId: string | null;
  uploadedByDisplayName: string | null;
  updatedByDisplayName: string | null;
  canEdit: boolean;
  canDelete: boolean;
  publishedAtUtc: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface ReferenceDocumentDetail extends ReferenceDocumentSummary {
  markdownContent: string;
  contentHash: string;
}

export interface ReferencePagedResponse<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface ReferenceValidationIssue {
  code: string;
  message: string;
  severity: 'error' | 'warning';
}

export interface ReferenceValidationResult {
  isValid: boolean;
  issues: ReferenceValidationIssue[];
  byteLength: number;
  charLength: number;
  lineCount: number;
  estimatedReadingMinutes: number;
}
