/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseLocaleOverridesPageItemsItem } from './responseLocaleOverridesPageItemsItem';
import type { ResponseLocaleOverridesPageLocalesItem } from './responseLocaleOverridesPageLocalesItem';
import type { ResponseLocaleOverridesPageMessages } from './responseLocaleOverridesPageMessages';

export interface ResponseLocaleOverridesPage {
  canWrite: boolean;
  hasNext: boolean;
  items: ResponseLocaleOverridesPageItemsItem[];
  locale: string;
  locales: ResponseLocaleOverridesPageLocalesItem[];
  messages: ResponseLocaleOverridesPageMessages;
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
