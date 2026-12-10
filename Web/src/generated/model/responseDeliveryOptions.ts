/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseDeliveryOptionsDepartmentsItem } from './responseDeliveryOptionsDepartmentsItem';
import type { ResponseDeliveryOptionsRecipientsItem } from './responseDeliveryOptionsRecipientsItem';
import type { ResponseDeliveryOptionsRolesItem } from './responseDeliveryOptionsRolesItem';

export interface ResponseDeliveryOptions {
  /** @nullable */
  departments: ResponseDeliveryOptionsDepartmentsItem[] | null;
  recipients: ResponseDeliveryOptionsRecipientsItem[];
  /** @nullable */
  roles: ResponseDeliveryOptionsRolesItem[] | null;
}
