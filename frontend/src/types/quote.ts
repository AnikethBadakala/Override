export type QuoteCategory = 'anime' | 'personal';

export interface QuoteItem {
  id: string;
  text: string;
  character: string | null;
  anime: string | null;
  context: string | null;
  category: QuoteCategory;
  enabled: boolean;
  attributionVerified: boolean;
}
