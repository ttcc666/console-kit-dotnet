/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */

export interface DeliveryInput {
  /** @nullable */
  audience: string | null;
  /**
     * @minLength 0
     * @maxLength 2000
     * @nullable
     */
  body: string | null;
  /** @nullable */
  categoryId?: string | null;
  /** @nullable */
  requestId?: string | null;
  /** @nullable */
  target: string | null;
  /**
     * @minLength 0
     * @maxLength 120
     * @nullable
     */
  title: string | null;
}
