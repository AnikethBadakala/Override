export type ReferenceDocumentStatus = 'Draft' | 'Published' | 'Unpublished';

export interface ReferenceCategory {
  id: string;
  name: string;
  slug: string;
  description: string | null;
  displayOrder: number;
  documentCount: number;
  updatedAtUtc: string;
}

export interface ReferenceDocumentSummary {
  id: string;
  title: string;
  slug: string;
  description: string | null;
  categoryId: string;
  categoryName: string;
  tags: string[];
  status: ReferenceDocumentStatus;
  contentLengthBytes: number;
  sourceFileName: string | null;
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
