# ERP Backend Contract Registry

> ⚠️ **Vigencia sin verificar (Bloque 16B, 2026-08-07).** Este archivo se autodeclaraba "Authoritative — generated from controller scan" pero (1) no tiene fecha/timestamp de generación, (2) no existe ningún script en `tools/`/`scripts/` que lo regenere automáticamente, y (3) su "Ghost Endpoint Inventory" lista como no-implementados varios módulos que `STATUS.md`/`FEATURES.md` documentan hoy como **FROZEN/CLOSED** (Sales Invoice, Establecimientos, Puntos de emisión, Pricing Engine v2, etc.). **`STATUS.md` y `FEATURES.md` son la fuente de verdad vigente sobre qué endpoints/módulos existen — no este archivo.** Antes de usar este registro para decidir si un endpoint existe, verificar contra el código real (`backend/src/ERP.API/Controllers/`) o contra `STATUS.md`/`FEATURES.md`. Pendiente: regenerar este archivo desde un scan real de controllers, con fecha de generación, o formalizar su automatización.

**Status:** Sin verificar — no autodeclarar "Authoritative" hasta regenerarse con fecha de generación explícita.
**Rule (si se revalida):** El frontend no debería llamar a un endpoint no listado aquí. Ghost calls deben guardarse o eliminarse — pero verificar primero que la lista de "ghost endpoints" de abajo sigue vigente.

---

## Base URL

Configured via `VITE_API_URL` environment variable (e.g. `http://localhost:5000`).  
All routes below are relative to that base, prefixed by `/api/v1` — except `/api/integration/v1/*` (Platform integration boundary) and `/api/dev/*` (dev-only diagnostics).  
Single centralized HTTP client: `frontend/src/modules/lib/api.ts`.

---

## Auth — `api/v1/auth`

| Method | Route | Auth | Request | Response |
|--------|-------|------|---------|----------|
| POST | `/api/v1/auth/login` | Anonymous | `LoginCommand` | `AuthResponseDto` |
| POST | `/api/v1/auth/refresh` | Anonymous | `RefreshRequest?` | `AuthResponseDto` |
| POST | `/api/v1/auth/logout` | Anonymous | `LogoutRequest?` | `string` |
| POST | `/api/v1/auth/forgot-password` | Anonymous | `ForgotPasswordCommand` | `object` |
| POST | `/api/v1/auth/reset-password` | Anonymous | `ResetPasswordWithTokenCommand` | `object` |
| GET | `/api/v1/auth/my-companies` | Bearer | — | `AccessibleCompanyDto[]` |
| POST | `/api/v1/auth/switch-company` | Bearer | `SwitchCompanyRequest` | `AuthResponseDto` |

---

## Session — `api/v1/me`

| Method | Route | Auth | Request | Response |
|--------|-------|------|---------|----------|
| GET | `/api/v1/me/menu` | Session | — | `NavMenuGroupDto[]` |

---

## Setup — `api/v1/setup`

| Method | Route | Auth | Request | Response |
|--------|-------|------|---------|----------|
| GET | `/api/v1/setup/status` | Anonymous | — | `SetupStatusDto` |
| POST | `/api/v1/setup/admin` | Anonymous | `CreateInitialAdminCommand` | `string` |

---

## Public — `api/v1/public`

| Method | Route | Auth | Request | Response |
|--------|-------|------|---------|----------|
| GET | `/api/v1/public/deployment` | Anonymous | — | deployment config object |

---

## Dashboard — `api/v1/dashboard`

| Method | Route | Auth | Request | Response |
|--------|-------|------|---------|----------|
| GET | `/api/v1/dashboard/kpis` | Bearer | `asOf?` (query, DateTime) | `DashboardKpisDto` |

---

## IAM Profiles — `api/v1/admin/iam`

| Method | Route | Auth | Request | Response |
|--------|-------|------|---------|----------|
| GET | `/api/v1/admin/iam/profiles` | Session | `onlyActive?` (query, bool) | `ProfileDto[]` |
| POST | `/api/v1/admin/iam/profiles` | Session + `perm:access.profiles.view` | `CreateProfileCommand` | `ProfileDto` |
| PUT | `/api/v1/admin/iam/profiles/{profileId}` | Session + `perm:access.profiles.view` | `UpdateProfileCommand` | `ProfileDto` |
| PUT | `/api/v1/admin/iam/profiles/{profileId}/permissions` | Session + `perm:access.profiles.view` | `UpsertProfilePermissionsCommand` | `PermissionUpsertResultDto` |
| GET | `/api/v1/admin/iam/profiles/{profileId}/permissions` | Session + `perm:access.profiles.view` | — | `ProfilePermissionsDto` |
| GET | `/api/v1/admin/iam/profiles/{profileId}/permission-audit` | Session + `perm:access.profiles.view` | — | `ProfilePermissionAuditDto` |
| GET | `/api/v1/admin/iam/me/permissions` | Session | — | `MyPermissionsDto` |

---

## Activity — `api/v1/admin/activity`

| Method | Route | Auth | Request | Response |
|--------|-------|------|---------|----------|
| GET | `/api/v1/admin/activity/my` | `perm:admin.activity.view` | `module?`, `page`, `pageSize` | `UserActivityDto[]` |
| GET | `/api/v1/admin/activity/entity` | `perm:admin.activity.view` | `entityType`, `entityId`, `take` | `UserActivityDto[]` |

---

## Companies — `api/v1/companies`

| Method | Route | Auth | Request | Response |
|--------|-------|------|---------|----------|
| GET | `/api/v1/companies/current` | Bearer + `perm:companies.view` | — | `CompanyDetailDto` |
| POST | `/api/v1/companies` | Bearer + policy `CompanyProvisioning` (Admin Global) | `CreateCompanyCommand` | `CompanyCreatedDto` |
| GET | `/api/v1/companies/profile` | Bearer + `perm:erp.companies.view` | — | `CompanyProfileDto` |
| PUT | `/api/v1/companies/profile` | Bearer + `perm:erp.companies.update` | `UpdateCompanyProfileCommand` (razón social, nombre comercial, contacto, representante legal, moneda, zona horaria; sin RUC ni estado) | `CompanyProfileDto` |
| PUT | `/api/v1/admin-core/companies/{id}` | Bearer + policy `PlatformAdmin` | `UpdateCompanyForAdminCoreCommand` (RUC, razón social, nombre comercial, activo) | `CompanyDetailDto` |

---

## Branches — `api/v1/settings/branches`

| Method | Route | Auth | Request | Response |
|--------|-------|------|---------|----------|
| GET | `/api/v1/settings/branches` | Bearer + `perm:settings.branches.view` | `active?`, `search?` | `BranchDto[]` |
| GET | `/api/v1/settings/branches/{id}` | Bearer + `perm:settings.branches.view` | — | `BranchDetailDto` |
| POST | `/api/v1/settings/branches` | Bearer + `perm:settings.branches.create` | `CreateBranchCommand` | `BranchDto` |
| PUT | `/api/v1/settings/branches/{id}` | Bearer + `perm:settings.branches.update` | `UpdateBranchCommand` | `BranchDto` |
| PATCH | `/api/v1/settings/branches/{id}/disable` | Bearer + `perm:settings.branches.delete` | — | — |
| PATCH | `/api/v1/settings/branches/{id}/enable` | Bearer + `perm:settings.branches.update` | — | — |

> ⚠️ Establishments (`/api/v1/settings/branches/{id}/establishments`) — **NOT implemented**.  
> ⚠️ Emission points (`/api/v1/settings/establishments/{id}/emission-points`) — **NOT implemented**.

---

## Geography — `api/v1/settings/geography`

| Method | Route | Auth | Request | Response |
|--------|-------|------|---------|----------|
| GET | `/api/v1/settings/geography/countries` | `perm:settings.geography.view` | — | `GeographyItemDto[]` |
| GET | `/api/v1/settings/geography/provinces` | `perm:settings.geography.view` | `countryId` (query) | `GeographyItemDto[]` |
| GET | `/api/v1/settings/geography/cantons` | `perm:settings.geography.view` | `provinceId` (query) | `GeographyItemDto[]` |
| GET | `/api/v1/settings/geography/parishes` | `perm:settings.geography.view` | `cantonId` (query) | `GeographyItemDto[]` |

---

## Items — `api/v1/items`

| Method | Route | Auth | Request | Response |
|--------|-------|------|---------|----------|
| GET | `/api/v1/items` | Bearer + `perm:items.view` | search, sku, isActive, isForSale, … (query) | `GetItemsResponse` |
| GET | `/api/v1/items/report` | Bearer + `perm:items.view` | (same as list) | `GetItemsResponse` |
| GET | `/api/v1/items/{id}` | Bearer + `perm:items.view` | — | `ItemDetailDto` |
| GET | `/api/v1/items/{id}/full-report` | Bearer + `perm:items.view` | — | `ItemFullReportDto` |
| POST | `/api/v1/items` | Bearer + `perm:items.create` | `CreateItemCommand` | `ItemDto` |
| PUT | `/api/v1/items/{id}` | Bearer + `perm:items.edit` | `UpdateItemCommand` | — |
| PATCH | `/api/v1/items/{id}/disable` | Bearer + `perm:items.edit` | — | — |
| PATCH | `/api/v1/items/{id}/enable` | Bearer + `perm:items.edit` | — | — |
| POST | `/api/v1/items/{id}/variants` | Bearer + `perm:items.edit` | `AddVariantRequest` | `ItemVariantDto` |
| PUT | `/api/v1/items/{id}/variants/{variantId}` | Bearer + `perm:items.edit` | `UpdateVariantRequest` | — |
| PATCH | `/api/v1/items/{id}/variants/{variantId}/disable` | Bearer + `perm:items.edit` | — | — |
| PATCH | `/api/v1/items/{id}/variants/{variantId}/enable` | Bearer + `perm:items.edit` | — | — |
| PUT | `/api/v1/items/{id}/images` | Bearer + `perm:items.edit` | `ReplaceImagesRequest` | `ItemDetailDto` |
| PATCH | `/api/v1/items/{id}/images/{imageId}/disable` | Bearer + `perm:items.edit` | — | — |
| PUT | `/api/v1/items/{id}/unit-conversions` | Bearer + `perm:items.edit` | `ReplaceConversionsRequest` | `ItemDetailDto` |
| PUT | `/api/v1/items/{id}/substitutes` | Bearer + `perm:items.edit` | `ReplaceSubstitutesRequest` | `ItemDetailDto` |
| PUT | `/api/v1/items/{id}/packaging-levels` | Bearer + `perm:items.edit` | `ReplacePackagingRequest` | `ItemDetailDto` |
| GET | `/api/v1/items/{id}/stock` | Bearer + `perm:items.view` | `warehouseId?` (query) | `StockByItemDto[]` |
| GET | `/api/v1/items/{id}/kardex` | Bearer + `perm:items.view` | variantId, warehouseId, from, to, page, size | `KardexResponse` |

---

## Item Catalog — `api/v1/catalog`

| Method | Route | Auth | Request | Response |
|--------|-------|------|---------|----------|
| GET | `/api/v1/catalog/item-families` | Bearer + `perm:catalog.manage` | `isActive?` | `ItemFamilyDto[]` |
| GET | `/api/v1/catalog/item-families/{id}` | Bearer + `perm:catalog.manage` | — | `ItemFamilyDto` |
| POST | `/api/v1/catalog/item-families` | Bearer + `perm:catalog.manage` | `CreateItemFamilyCommand` | `ItemFamilyDto` |
| PUT | `/api/v1/catalog/item-families/{id}` | Bearer + `perm:catalog.manage` | `UpdateItemFamilyCommand` | `ItemFamilyDto` |
| PATCH | `/api/v1/catalog/item-families/{id}/enable` | Bearer + `perm:catalog.manage` | — | — |
| PATCH | `/api/v1/catalog/item-families/{id}/disable` | Bearer + `perm:catalog.manage` | — | — |
| GET | `/api/v1/catalog/item-categories` | Bearer + `perm:catalog.manage` | `familyId?`, `isActive?` | `ItemCategoryDto[]` |
| GET | `/api/v1/catalog/item-categories/{id}` | Bearer + `perm:catalog.manage` | — | — |
| POST | `/api/v1/catalog/item-categories` | Bearer + `perm:catalog.manage` | `CreateItemCategoryCommand` | — |
| PUT | `/api/v1/catalog/item-categories/{id}` | Bearer + `perm:catalog.manage` | `UpdateItemCategoryCommand` | — |
| PATCH | `/api/v1/catalog/item-categories/{id}/enable` | Bearer + `perm:catalog.manage` | — | — |
| PATCH | `/api/v1/catalog/item-categories/{id}/disable` | Bearer + `perm:catalog.manage` | — | — |
| GET | `/api/v1/catalog/item-subcategories` | Bearer + `perm:catalog.manage` | `categoryId?`, `isActive?` | `ItemSubcategoryDto[]` |
| GET | `/api/v1/catalog/item-subcategories/{id}` | Bearer + `perm:catalog.manage` | — | — |
| POST | `/api/v1/catalog/item-subcategories` | Bearer + `perm:catalog.manage` | `CreateItemSubcategoryCommand` | — |
| PUT | `/api/v1/catalog/item-subcategories/{id}` | Bearer + `perm:catalog.manage` | `UpdateItemSubcategoryCommand` | — |
| PATCH | `/api/v1/catalog/item-subcategories/{id}/enable` | Bearer + `perm:catalog.manage` | — | — |
| PATCH | `/api/v1/catalog/item-subcategories/{id}/disable` | Bearer + `perm:catalog.manage` | — | — |
| GET | `/api/v1/catalog/brands` | Bearer + `perm:catalog.manage` | `isActive?` | `BrandDto[]` |
| GET | `/api/v1/catalog/brands/{id}` | Bearer + `perm:catalog.manage` | — | — |
| POST | `/api/v1/catalog/brands` | Bearer + `perm:catalog.manage` | `CreateBrandCommand` | — |
| PUT | `/api/v1/catalog/brands/{id}` | Bearer + `perm:catalog.manage` | `UpdateBrandCommand` | — |
| PATCH | `/api/v1/catalog/brands/{id}/enable` | Bearer + `perm:catalog.manage` | — | — |
| PATCH | `/api/v1/catalog/brands/{id}/disable` | Bearer + `perm:catalog.manage` | — | — |
| GET | `/api/v1/catalog/attribute-groups` | Bearer + `perm:catalog.manage` | `isActive?` | `AttributeGroupDto[]` |
| GET | `/api/v1/catalog/attribute-groups/{id}` | Bearer + `perm:catalog.manage` | — | — |
| POST | `/api/v1/catalog/attribute-groups` | Bearer + `perm:catalog.manage` | `CreateAttributeGroupCommand` | — |
| PUT | `/api/v1/catalog/attribute-groups/{id}` | Bearer + `perm:catalog.manage` | `UpdateAttributeGroupCommand` | — |
| PATCH | `/api/v1/catalog/attribute-groups/{id}/enable` | Bearer + `perm:catalog.manage` | — | — |
| PATCH | `/api/v1/catalog/attribute-groups/{id}/disable` | Bearer + `perm:catalog.manage` | — | — |
| GET | `/api/v1/catalog/attribute-definitions` | Bearer + `perm:catalog.manage` | `groupId?`, `isActive?` | `AttributeDefinitionDto[]` |
| GET | `/api/v1/catalog/attribute-definitions/{id}` | Bearer + `perm:catalog.manage` | — | — |
| POST | `/api/v1/catalog/attribute-definitions` | Bearer + `perm:catalog.manage` | `CreateAttributeDefinitionCommand` | — |
| PUT | `/api/v1/catalog/attribute-definitions/{id}` | Bearer + `perm:catalog.manage` | `UpdateAttributeDefinitionCommand` | — |
| PATCH | `/api/v1/catalog/attribute-definitions/{id}/enable` | Bearer + `perm:catalog.manage` | — | — |
| PATCH | `/api/v1/catalog/attribute-definitions/{id}/disable` | Bearer + `perm:catalog.manage` | — | — |

SRI lookups implementados en `CatalogController.cs`:

| Method | Path | Auth | Request | Response data |
|---|---|---|---|---|
| GET | `/api/v1/catalog/sri-uom` | Bearer + `perm:catalog.manage` | — | `SriUomDto[]` |
| GET | `/api/v1/catalog/sri-vat-rates` | Bearer | — | `SriVatRateDto[]` |
| GET | `/api/v1/catalog/sri-id-types` | Bearer + `perm:catalog.manage` | — | `SriIdTypeDto[]` |

Consumidores directos verificados: `useItemCreationCatalogs.ts` usa `sriLookupService.uoms/vatRates`
en `modules/items/catalog/api/catalogService.ts`; `useSriIdTypes.ts` usa `sriLookupFacade.idTypes`
y el mismo service canónico. Las tres rutas están implementadas; no son ghost endpoints.

---

## Master Data — Business Partners — `api/v1/master/business-partners`

| Method | Route | Auth | Request | Response |
|--------|-------|------|---------|----------|
| GET | `/api/v1/master/business-partners` | Session + `perm:masterdata.business_partner.view` | q, isActive, roles[], skip, take | `PagedResult<BusinessPartnerSummaryDto>` |
| GET | `/api/v1/master/business-partners/{id}` | Session + `perm:masterdata.business_partner.view` | — | `BusinessPartnerDetailDto` |
| POST | `/api/v1/master/business-partners` | Session + `perm:masterdata.business_partner.create` | `CreateBusinessPartnerRequest` | `BusinessPartnerSummaryDto` |
| PUT | `/api/v1/master/business-partners/{id}` | Session + `perm:masterdata.business_partner.update` | `UpdateBusinessPartnerRequest` | `BusinessPartnerSummaryDto` |
| PATCH | `/api/v1/master/business-partners/{id}/identification` | Session + `perm:masterdata.business_partner.update` | `UpdateIdentificationRequest` | `BusinessPartnerSummaryDto` |
| PATCH | `/api/v1/master/business-partners/{id}/activate` | Session + `perm:masterdata.business_partner.update` | — | `bool` |
| DELETE | `/api/v1/master/business-partners/{id}` | Session + `perm:masterdata.business_partner.disable` | — | `bool` |
| GET | `/api/v1/master/business-partners/{bpId}/roles` | Session + view | `onlyActive?` | `BusinessPartnerRoleDto[]` |
| POST | `/api/v1/master/business-partners/{bpId}/roles` | Session + update | `AssignRoleRequest` | `BusinessPartnerRoleDto` |
| DELETE | `/api/v1/master/business-partners/{bpId}/roles/{roleId}` | Session + update | — | `bool` |
| PATCH | `/api/v1/master/business-partners/{bpId}/roles/{roleId}/supplier-config` | Session + update | `SupplierConfigRequest` | `BusinessPartnerRoleDto` |
| PATCH | `/api/v1/master/business-partners/{bpId}/roles/{roleId}/carrier-config` | Session + update | `CarrierConfigRequest` | `BusinessPartnerRoleDto` |
| PATCH | `/api/v1/master/business-partners/{bpId}/roles/{roleId}/customer-config` | Session + update | `CustomerConfigRequest` | `BusinessPartnerRoleDto` |
| PATCH | `/api/v1/master/business-partners/{bpId}/roles/{roleId}/notes` | Session + update | `UpdateRoleNotesRequest` | `bool` |
| GET | `/api/v1/master/business-partners/{bpId}/locations` | Session + view | `onlyActive?` | `BpLocationDto[]` |
| GET | `/api/v1/master/business-partners/{bpId}/locations/{locationId}` | Session + view | — | `BpLocationDto` |
| POST | `/api/v1/master/business-partners/{bpId}/locations` | Session + update | `CreateLocationRequest` | `BpLocationDto` |
| PUT | `/api/v1/master/business-partners/{bpId}/locations/{locationId}` | Session + update | `UpdateLocationRequest` | `BpLocationDto` |
| PATCH | `/api/v1/master/business-partners/{bpId}/locations/{locationId}/set-primary` | Session + update | — | `bool` |
| PATCH | `/api/v1/master/business-partners/{bpId}/locations/{locationId}/activate` | Session + update | — | `bool` |
| DELETE | `/api/v1/master/business-partners/{bpId}/locations/{locationId}` | Session + update | — | `bool` |
| GET | `/api/v1/master/business-partners/{bpId}/contacts` | Session + view | `onlyActive?` | `BpContactDto[]` |
| GET | `/api/v1/master/business-partners/{bpId}/contacts/{contactId}` | Session + view | — | `BpContactDto` |
| POST | `/api/v1/master/business-partners/{bpId}/contacts` | Session + update | `CreateContactRequest` | `BpContactDto` |
| PUT | `/api/v1/master/business-partners/{bpId}/contacts/{contactId}` | Session + update | `UpdateContactRequest` | `BpContactDto` |
| PATCH | `/api/v1/master/business-partners/{bpId}/contacts/{contactId}/set-primary` | Session + update | — | `bool` |
| PATCH | `/api/v1/master/business-partners/{bpId}/contacts/{contactId}/activate` | Session + update | — | `bool` |
| DELETE | `/api/v1/master/business-partners/{bpId}/contacts/{contactId}` | Session + update | — | `bool` |
| GET | `/api/v1/master/business-partners/{bpId}/trading-settings` | Session + view | — | `CompanyBpTradingSettingsDto` |
| PUT | `/api/v1/master/business-partners/{bpId}/trading-settings` | Session + `configure_company` | `UpsertTradingSettingsRequest` | `CompanyBpTradingSettingsDto` |
| PATCH | `/api/v1/master/business-partners/{bpId}/trading-settings/block` | Session + `configure_company` | `BlockRequest` | `bool` |
| PATCH | `/api/v1/master/business-partners/{bpId}/trading-settings/unblock` | Session + `configure_company` | — | `bool` |

---

## Integration API — `api/integration/v1`

Solo HTTPS y solo token técnico `IntegrationBearer` (ZH-PLATFORM-F2, [Seguridad § Identidad técnica de integración](security.md#identidad-técnica-de-integración-zh-platform-f2--implementado-pendiente-de-auditoría-y-ci)).
Cada operación exige la política `IntegrationApi` **y** su scope; el ámbito tenant/empresa se valida
contra la pertenencia real del recurso.

| Method | Route | Scope | Request | Response | Errores específicos |
|--------|-------|-------|---------|----------|---------------------|
| POST | `/api/integration/v1/token` | — (anónimo, credenciales de cliente) | `IntegrationTokenRequest` (`clientId`, `clientSecret`) | `ApiResponse<IntegrationTokenDto>` (`accessToken`, `tokenType`=`Bearer`, `expiresIn`=600, `expiresAtUtc`, `scopes`); `Cache-Control: no-store` | 401 `INTEGRATION_INVALID_CLIENT` (cualquier credencial rechazada), 429 `RATE_LIMITED` (IP o identidad técnica) |
| GET | `/api/integration/v1/catalog` | `integration.catalog.read` | — | `ApiResponse<IntegrationCatalogDto>` | — |
| POST | `/api/integration/v1/tenants` | `integration.tenants.create` | `IntegrationTenantCreateRequest` | `ApiResponse<IntegrationTenantStatusDto>` (201) | 403 si el ámbito de tenants no es comodín; 409; 422 |
| GET | `/api/integration/v1/tenants/{id}/status` | `integration.tenants.read` | — | `ApiResponse<IntegrationTenantStatusDto>` | 404 inexistente o fuera de ámbito |
| PUT | `/api/integration/v1/tenants/{id}/activate` | `integration.tenants.activate` | — | `ApiResponse<IntegrationTenantStatusDto>` | 404 inexistente o fuera de ámbito |
| PUT | `/api/integration/v1/tenants/{id}/suspend` | `integration.tenants.suspend` | — | `ApiResponse<IntegrationTenantStatusDto>` | 404 inexistente o fuera de ámbito |
| POST | `/api/integration/v1/companies` | `integration.companies.create` | `IntegrationCompanyCreateRequest` | `ApiResponse<IntegrationCompanyStatusDto>` (201) | 404 tenant inexistente o fuera de ámbito; 409; 422 (RUC, `brandingJson`, `creatorRole`≠`Admin`, tenant inactivo, creador no válido para el tenant) |
| GET | `/api/integration/v1/companies/{id}/status` | `integration.companies.read` | — | `ApiResponse<IntegrationCompanyStatusDto>` | 404 inexistente o fuera de ámbito |
| PUT | `/api/integration/v1/companies/{id}/activate` | `integration.companies.activate` | — | `ApiResponse<IntegrationCompanyStatusDto>` | 404 inexistente o fuera de ámbito |
| PUT | `/api/integration/v1/companies/{id}/suspend` | `integration.companies.suspend` | — | `ApiResponse<IntegrationCompanyStatusDto>` | 404 inexistente o fuera de ámbito |
| PUT | `/api/integration/v1/tenants/{tenantId}/entitlements` | `integration.entitlements.write` | `TenantEntitlementsPublishRequest` | `ApiResponse<TenantEntitlementsPublishResultDto>` | 404; 409 `ENTITLEMENT_VERSION_STALE`, `ENTITLEMENT_VERSION_CONFLICT`, `ENTITLEMENTS_NOT_APPLICABLE`; 422 `ENTITLEMENT_INVALID`; 503 invalidación no garantizada |
| GET | `/api/integration/v1/tenants/{tenantId}/entitlements` | `integration.entitlements.read` | — | `ApiResponse<TenantEntitlementsStatusDto>` | 404 inexistente o fuera de ámbito |
| GET | `/api/integration/v1/tenants/{tenantId}/usage` | `integration.usage.read` | — | `ApiResponse<TenantUsageDto>` | 404 inexistente o fuera de ámbito |
| POST | `/api/integration/v1/provisioning` | `integration.provisioning.create` | `TenantProvisioningRequest` | `ApiResponse<TenantProvisioningStatusDto>` | 403 ámbito no comodín o `COMMERCIAL_LIMIT_UNAVAILABLE`; 409 `PROVISIONING_IDEMPOTENCY_CONFLICT`, `PROVISIONING_RESOURCE_CONFLICT`, `COMPANY_RUC_ALREADY_EXISTS`, `COMMERCIAL_LIMIT_EXCEEDED`, `PROVISIONING_NOT_APPLICABLE`, errores F3 de la proyección; 422 `PROVISIONING_INVALID`; 503 invalidación no garantizada |
| GET | `/api/integration/v1/provisioning/{id}` | `integration.provisioning.read` | — | `ApiResponse<TenantProvisioningStatusDto>` | 404 inexistente, de otro cliente o fuera de ámbito |
| POST | `/api/integration/v1/provisioning/{id}/invitation` | `integration.provisioning.invite` | — | `ApiResponse<TenantProvisioningInvitationDto>`; `Cache-Control: no-store` | 404; 409 `PROVISIONING_STAGE_CONFLICT` |
| POST | `/api/integration/v1/provisioning/{id}/activate` | `integration.provisioning.activate` | — | `ApiResponse<TenantProvisioningStatusDto>` | 404; 409 `PROVISIONING_STAGE_CONFLICT`, `PROVISIONING_ACTIVATION_REJECTED`, `PROVISIONING_NOT_APPLICABLE` |
| GET | `/api/integration/v1/finance/context` | `integration.finance.context.read` + identidad `Financial` | — | `ApiResponse<IntegrationFinancialContextDto>`; `Cache-Control: no-store` | 403 identidad no financiera o scope ausente; 409 `INTEGRATION_FINANCE_CONTEXT_INVALID` |
| POST | `/api/integration/v1/finance/invoices` | `integration.finance.invoices.create` + identidad `Financial` | `IntegrationFinancialInvoiceRequest` | `ApiResponse<IntegrationFinancialInvoiceDto>`; `Cache-Control: no-store` | 403; 409 `INTEGRATION_FINANCE_INVOICE_CONFLICT`, `…_IN_PROGRESS`, `…_ISSUER_MISMATCH`, `INTEGRATION_FINANCE_CONTEXT_INVALID`, `INTEGRATION_FINANCE_EXECUTION_REJECTED`; 422 `INTEGRATION_FINANCE_INVOICE_INVALID`, `INTEGRATION_FINANCE_INVOICE_REJECTED` |
| GET | `/api/integration/v1/finance/invoices/{externalOperationId}` | `integration.finance.invoices.read` + identidad `Financial` | — | `ApiResponse<IntegrationFinancialInvoiceDto>`; `Cache-Control: no-store` | 403; 404 inexistente u otra empresa emisora; 409 contexto inválido o ejecución rechazada |
| POST | `/api/integration/v1/finance/collections` | `integration.finance.collections.create` + identidad `Financial` | `IntegrationFinancialCollectionRequest` | `ApiResponse<IntegrationFinancialCollectionDto>`; `Cache-Control: no-store` | 403; 409 `INTEGRATION_FINANCE_COLLECTION_CONFLICT`, `…_ISSUER_MISMATCH`, `INTEGRATION_FINANCE_CONTEXT_INVALID`, `INTEGRATION_FINANCE_EXECUTION_REJECTED`; 422 `INTEGRATION_FINANCE_COLLECTION_INVALID`, `INTEGRATION_FINANCE_COLLECTION_REJECTED` |
| GET | `/api/integration/v1/finance/collections/{externalOperationId}` | `integration.finance.collections.read` + identidad `Financial` | — | `ApiResponse<IntegrationFinancialCollectionDto>`; `Cache-Control: no-store` | 403; 404 inexistente u otra empresa emisora; 409 contexto inválido o ejecución rechazada |

Comunes a todas: 403 `INTEGRATION_HTTPS_REQUIRED` sin HTTPS (antes de leer credenciales, sin
redirección); 401 sin token técnico válido (ausente, humano, firma/emisor/audiencia/algoritmo
incorrectos, vencido, cliente deshabilitado o `cver` revocada); 403 sin el scope de la operación.
Las operaciones de creación, activación y suspensión registran el actor técnico (`sub`) en
`CreatedBy`/`UpdatedBy` del tenant y en `UpdatedBy` de la empresa.

### Derechos comerciales — `/api/integration/v1/tenants/{tenantId}/entitlements` (ZH-PLATFORM-F3)

Proyección local de derechos efectivos que Platform publica (solo ManagedSaaS; reglas en
[Seguridad § Cumplimiento comercial](security.md#cumplimiento-comercial-por-tenant-zh-platform-f3),
decisión en [ADR-055](../decisions/ADR-055-commercial-entitlements-local-enforcement.md)).

**PUT** — cuerpo `TenantEntitlementsPublishRequest`:

| Campo | Regla |
|---|---|
| `version` | Entero > 0, monotónico por tenant |
| `catalogContractVersion` | Mismo major que el catálogo (`1.x`) |
| `catalogFingerprint` | `sha256:` + 64 hex; una diferencia no rechaza (`catalogFingerprintMatches=false`) |
| `commercialStatus` | `active`, `restricted` o `suspended` |
| `capabilities` | Claves `commercial` del catálogo, sin repetir, con sus `requires` comerciales |
| `issuedAtUtc`, `expiresAtUtc` | UTC con `Z`; `issuedAt ≤ ahora + 5 min`; `expiresAt > ahora`; vigencia 1–72 h (48 h ordinaria) |
| `limits` (F4-A) | Objeto obligatorio con `companies`, `users`, `branches`, `warehouses`: entero ≥ 0 o `"unlimited"`; ninguno puede omitirse ni ser `null`; no inferior al consumo real |

Respuesta 200 `TenantEntitlementsPublishResultDto`: `outcome` (`applied` | `duplicate`), `version`,
`contentHash` (`sha256:` del contenido canónico; identifica, no autentica) y `status`. Misma versión y
contenido = `duplicate` (sin ampliar vigencia); misma versión con otro contenido = 409
`ENTITLEMENT_VERSION_CONFLICT`; menor = 409 `ENTITLEMENT_VERSION_STALE` (`currentVersion=N` en
`data.errors`); Standalone = 409 `ENTITLEMENTS_NOT_APPLICABLE`; inválida = 422 `ENTITLEMENT_INVALID` con
motivos cerrados (`invalid_version`, `incompatible_contract`, `invalid_fingerprint`, `invalid_status`,
`invalid_capabilities`, `unknown_capability:k`, `non_commercial_capability:k`, `missing_dependency:k->d`,
`invalid_timestamp`, `issued_in_future`, `already_expired`, `invalid_validity`; F4-A: `missing_limit:r`,
`invalid_limit:r`, `limit_below_usage:r`, con `r` = `companies`|`users`|`branches`|`warehouses`; el
consumo se compara bajo el bloqueo por tenant y nada se aplica). Un cambio solo de límites es un cambio
efectivo (historial). 503
`PERMISSIONS_INVALIDATION_UNAVAILABLE` = no se aplicó; 503 `PERMISSIONS_INVALIDATION_INCOMPLETE` = aplicada
sin confirmar la invalidación (los lectores usan la base de datos).

**GET** — `TenantEntitlementsStatusDto`: `deploymentMode`, `commerciallyExempt`, `hasProjection`, `version`,
`commercialStatus`, `capabilities`, `historicalCapabilities`, `limits` (F4-A; `null` sin proyección), `issuedAtUtc`, `expiresAtUtc`,
`contingencyUntilUtc`, `receivedAtUtc`, `effectiveState` (`active`, `contingency`, `restricted`, `suspended`,
`expired`, `missing`, `unrestricted`), `contentHash`, `catalogContractVersion`, `catalogFingerprint`,
`catalogFingerprintMatches`.

**API funcional (ManagedSaaS):** 403 `COMMERCIAL_CAPABILITY_UNAVAILABLE` (capacidad no contratada) o
`COMMERCIAL_ACCESS_RESTRICTED` (capacidad limitada: solo consulta histórica, continuidad y correcciones);
`GET /api/v1/session/context` añade `commercial` (`state`, `allowsNewOperations`); el catálogo de permisos
añade `commercialAccess` por pantalla y `commerciallyAssignable` por acción; `GET /api/v1/dashboard/kpis`
añade `hiddenSections`; la auditoría de perfil usa `CommerciallyRestricted`.

### Consumo comercial — `/api/integration/v1/tenants/{tenantId}/usage` (ZH-PLATFORM-F4-A)

Reglas en [Seguridad § Límites comerciales](security.md#límites-comerciales-por-tenant-zh-platform-f4-a);
decisión en [ADR-056](../decisions/ADR-056-commercial-quantitative-limits.md). Solo agregados por recurso.

**GET** — `TenantUsageDto`: `tenantId`, `deploymentMode`, `commerciallyExempt`, `enforced` (ManagedSaaS y
no exento), `hasProjection`, `version`, `effectiveState`, `allowsIncrease` (`active` o `contingency`) y
`resources` (`companies`, `users`, `branches`, `warehouses`), cada uno con `used` (consumo real),
`limit` (entero o `"unlimited"`; `"unlimited"` si no se controla; `null` sin proyección) y `available`
(unidades que pueden agregarse o reactivarse ahora; `null` = ilimitado; 0 sin derechos de incremento).

**API funcional (ManagedSaaS, operaciones que crean o reactivan esos recursos, incluidos el aprovisionamiento
por integración, la creación de usuarios y el First Run):** 409 `COMMERCIAL_LIMIT_EXCEEDED` (sin cupo) y 403
`COMMERCIAL_LIMIT_UNAVAILABLE` (proyección ausente, restringida, suspendida o vencida); nada se persiste.

### Aprovisionamiento — `/api/integration/v1/provisioning` (ZH-PLATFORM-F4-B)

Reglas en [Seguridad § Aprovisionamiento automatizado](security.md#aprovisionamiento-automatizado-zh-platform-f4-b);
decisión en [ADR-057](../decisions/ADR-057-automated-tenant-provisioning.md). Solo ManagedSaaS.

**POST** — `TenantProvisioningRequest`: `idempotencyKey` (UUID ≠ vacío, de Platform), `tenant` (`name`, `slug`,
`preferredLanguage`), `company` (`taxId` con las reglas de `POST /companies`, `legalName`, `mainAddress`, opcionales
`tradeName`, `email`, `phone`, `countryCode`, `timezone`, `currencyCode`), `administrator` (`username`, `email`,
`firstName`, `lastName`; reglas de la identidad; sin contraseña) y `entitlements` (mismo contrato que
`PUT …/entitlements`, límites obligatorios). Motivos de 422 en `data.errors`: `missing_idempotency_key`,
`invalid_tenant`, `invalid_company`, `invalid_company_tax_id`, `invalid_administrator`, `missing_entitlements`,
`entitlements:<motivo F3>`. Ejecuta o continúa las etapas hasta `administrator_ready`; repetir la misma solicitud
(hash canónico) devuelve el mismo proceso. La vigencia de `entitlements` solo se exige al registrar o al publicar: una solicitud
existente con derechos vencidos sigue siendo identificable; sin la etapa 3 confirmada continúa solo con una
proyección posterior no vencida publicada por F3, si no 409 `PROVISIONING_STAGE_CONFLICT` (`entitlements_expired`).
Una solicitud existente cuyo tenant quedó fuera del ámbito del cliente responde 404 sin efectos. Conflictos de recurso en `data.errors`: `tenant_slug_unavailable`,
`administrator_identity_unavailable`.

**`TenantProvisioningStatusDto`:** `id`, `stage` (`registered`, `tenant_created`, `entitlements_published`,
`administrator_ready`, `invitation_issued`, `credentials_established`, `activated`), `tenantId`, `companyId`,
`administratorUserId`, `operationalAccessEnabled` (activado y tenant activo), `invitationStatus` (`none`, `pending`,
`expired`, `revoked`, `accepted`), `invitationExpiresAtUtc`, `attemptCount`, `lastFailureCode`, `lastFailureAtUtc`,
`credentialsEstablishedAtUtc`, `activatedAtUtc`, `createdAtUtc`, `updatedAtUtc`. Nunca el token.

**POST `{id}/invitation`** — `TenantProvisioningInvitationDto`: `provisioningId`, `invitationId`,
`administratorUserId`, `token`, `expiresAtUtc` (24 h). Único lugar donde viaja el token. Motivos 409:
`administrator_not_ready`, `credentials_already_established`.

**POST `{id}/activate`** — estado resultante. Motivos 409 en `data.errors`: `credentials_pending`
(`PROVISIONING_STAGE_CONFLICT`); `tenant_missing`, `administrator_inactive`, `administrator_membership_invalid`,
`company_inactive`, `entitlements_unavailable`, `limit_below_usage:{recurso}` (`PROVISIONING_ACTIVATION_REJECTED`).

**Auth — `POST /api/v1/auth/accept-invitation`** (anónimo, límite por IP): `{ token, newPassword }` → 200
`ApiResponse<bool>` sin sesión; 400 `PROVISIONING_INVITATION_INVALID` (inexistente, vencida, revocada o usada) o
contraseña fuera de política; 429. `Cache-Control: no-store`.

### Frontera financiera — `/api/integration/v1/finance` (ZH-PLATFORM-F5-A)

Reglas en [Seguridad § Frontera financiera](security.md#frontera-financiera-zh-platform-f5-a); decisión en
[ADR-058](../decisions/ADR-058-financial-integration-security-boundary.md). Solo la identidad técnica `Financial`,
sobre el único contexto facturador de ZH de su configuración; `X-Company-Id`/`X-Branch-Id` se ignoran.
`integration.finance.invoices.{create,read}` habilitan la facturación (F5-B2) e `integration.finance.collections.{create,read}`
los cobros bancarios (F5-C).

**`GET /api/integration/v1/finance/context`** (solo lectura; no abre cajas, no crea sesiones, no consume
secuenciales, no emite ni escribe):

- **200** `IntegrationFinancialContextDto`: `tenantId`, `companyId`, `companyLegalName`, `companyTaxId`, `branchId`,
  `branchCode`, `branchName`, `cashRegisterId`, `cashRegisterCode`, `cashRegisterName`, `emissionPointId`,
  `establishmentCode`, `emissionPointCode`, `emissionType`, `availability` (`Available`/`Unavailable`),
  `fiscalStatus` (company-readiness de la caja), `blockingCodes`, `warningCodes`, `checkedAtUtc` (UTC `Z`),
  `operatorUserId` (identidad operativa de servicio configurada, F5-B1) y `dedicatedCashSession` (`None`,
  `OpenCompatible`, `OpenIncompatible`, `RegisterInUse`). Códigos F5-B1: `finance.operatorInactive`,
  `finance.operatorMembershipInactive`, `finance.operatorProfileMissing`, `finance.operatorProfileInvalid`,
  `finance.operatorProfileInactive` (F5B1-02: perfil inexistente o ajeno al tenant/empresa, o desactivado),
  `finance.operatorBranchNotAuthorized`,
  `finance.cashSessionIncompatible`, `finance.cashRegisterInUse`; una identidad operativa inexistente, humana, global,
  no exclusiva o con rol administrativo es configuración inválida (409).
  `Unavailable` = contexto coherente pero hoy sin precondiciones: códigos propios `finance.tenantInactive`,
  `finance.companyInactive`, `finance.companyNotOperational`, `finance.branchInactive`,
  `finance.cashRegisterInactive`, `finance.establishmentInactive`, `finance.emissionPointInactive`,
  `finance.cashRegisterNotReady` y los ítems de company-readiness (`operationalReadiness.items.{code}`) de las
  áreas Ventas/Caja (y Facturación electrónica si el punto es electrónico). `Available` no autoriza ninguna factura
  ni cobro: cada operación futura revalida todo.
- **409** `INTEGRATION_FINANCE_CONTEXT_INVALID`: la configuración no coincide con la persistencia (tenant
  inexistente, empresa de otro tenant, sucursal de otra empresa, caja de otra sucursal, punto no asociado a la caja
  o con establecimiento fuera de la sucursal). Respuesta uniforme sin motivo; el motivo queda en la auditoría.
- **401** sin token técnico válido (humano, revocado, integración deshabilitada); **403** identidad administrativa,
  scope ausente o sin HTTPS (`INTEGRATION_HTTPS_REQUIRED`).

**`POST /api/integration/v1/finance/invoices`** (ZH-PLATFORM-F5-B2) — `IntegrationFinancialInvoiceRequest`:
`externalOperationId` (estable, 1–100, `[A-Za-z0-9._:-]`, único en el ERP), `customerId`, `issueDate`
(`YYYY-MM-DD`), `commercialReference` (≤ 200), `periodStart`/`periodEnd`, `paymentTermId` (condición de crédito),
`dueDate` opcional y `lines[]` (`itemId` de servicio, `quantity`, `unitPrice`, `discountPct`; precisión vigente).
Emisor, contexto, comprobante 01, IVA, forma de cobro Crédito y forma de pago SRI, secuencial y contabilización los
resuelve el ERP. **200** `IntegrationFinancialInvoiceDto`: `externalOperationId`, `correlationId`, `tenantId`,
`companyId` (emisor original), `processingStatus` (`Received`/`DraftCreated`/`Authorized`/`Rejected`),
`salesInvoiceId`, `invoiceStatus`, `invoiceNumber`, `issueDate`, `subtotal`, `totalDiscount`, `totalTax`,
`grandTotal`, `electronicStatus` (estado del comprobante), `sriAuthorized` (solo con autorización definitiva),
`sriAuthorizationNumber`, `sriAuthorizationDateUtc`, `accessKey` (XML/RIDE permanecen en el ERP), `receivableId`,
`receivableBalance`, `receivableStatus`, `lastFailureCode`, `createdAtUtc`, `updatedAtUtc`, `authorizedAtUtc`.
Misma obligación y contenido → mismo resultado sin otro secuencial; errores en la tabla anterior.

**`GET /api/integration/v1/finance/invoices/{externalOperationId}`** — mismo DTO, solo lectura; 404 si no existe o
pertenece a otra empresa emisora.

**`POST /api/integration/v1/finance/collections`** (ZH-PLATFORM-F5-C) — `IntegrationFinancialCollectionRequest`:
`externalOperationId` (estable, 1–100, `[A-Za-z0-9._:-]`, único en el ERP), `invoiceExternalOperationId` (obligación
facturada por F5-B2 en la empresa facturadora vigente), `amount` (> 0, precisión monetaria vigente), `paymentDate`
(`YYYY-MM-DD`), `paymentMethodId` (forma de cobro ERP activa, no física, no crédito, de detalle transferencia o
tarjeta), `companyBankAccountId` (cuenta bancaria activa de la empresa facturadora con cuenta contable imputable y
activa), `paymentReference` (1–100) e `installments[]` opcional (`installmentNumber`, `amount`; números distintos, la
suma debe igualar `amount`). Sin `installments` el motor distribuye por vencimiento. Cliente, empresa, factura,
cartera e identificadores de cuota los resuelve el ERP; nunca efectivo, caja, excedente ni anticipo. Motivos 422
`INTEGRATION_FINANCE_COLLECTION_INVALID` (en el mensaje): `invoice_not_found_for_issuer`, `invoice_not_authorized`,
`receivable_not_collectable`, `installment_invalid`, `amount_exceeds_balance`, `payment_method_not_bank_collection`,
`bank_account_not_authorized`, `historical_context_changed`; una solicitud nueva inválida no deja efectos. 422
`INTEGRATION_FINANCE_COLLECTION_REJECTED`: regla del motor de Finanzas (p. ej. saldo consumido por un cobro
concurrente). **200** `IntegrationFinancialCollectionDto`: `externalOperationId`, `correlationId`, `tenantId`,
`companyId` (empresa original), `processingStatus` (`Received`/`Registered`/`Rejected`), `paymentId`,
`paymentStatus` (vigente: `Applied`/`Reversed`), `invoiceExternalOperationId`, `salesInvoiceId`, `invoiceNumber`,
`receivableId`, `registeredAmount`, `appliedAmount`, `receivableBalance` (saldo oficial vigente), `receivableStatus`,
`paymentDate`, `paymentMethodId`, `companyBankAccountId`, `paymentReference`, `applications[]` (`receivableId`,
`installmentId`, `installmentNumber`, `appliedAmount`), `journalEntryId`, `journalEntryNumber` (asiento
`CollectionApplied` si ya existe), `lastFailureCode`, `createdAtUtc`, `updatedAtUtc`, `appliedAtUtc`. Misma operación
y contenido → mismo cobro (también tras perder la respuesta); contenido distinto → 409 `…_CONFLICT` (un contenido
corregido exige otro `externalOperationId`). ERP no calcula vigencias ni renueva: Platform decide con este resultado.

**`GET /api/integration/v1/finance/collections/{externalOperationId}`** — mismo DTO, solo lectura y sin efectos
financieros; 404 si no existe o pertenece a otra empresa emisora.

### Catálogo funcional — `GET /api/integration/v1/catalog` (ZH-PLATFORM-F1)

Consulta de solo lectura (`GetIntegrationCatalogQuery`, `IPlatformScopedRequest`) del catálogo
funcional definido en [Arquitectura § Catálogo funcional y capacidades](architecture.md#catálogo-funcional-y-capacidades-zh-platform-f1).
No lee ni escribe datos de tenants, empresas o usuarios, no consulta estados comerciales y no
depende de ZH Platform.

| Campo | Contenido |
|---|---|
| `contractVersion` | `"1.0"`. Un cambio incompatible exige una versión nueva del contrato. |
| `fingerprint` | `sha256:` + SHA-256 (hex) del JSON del catálogo con `fingerprint` vacío; cambia solo si cambia el contenido. |
| `modules` | `code`, `labelKey`, `sortOrder` de cada `[Module]`. |
| `categories` | Contenedores de navegación: `id`, `moduleCode`, `parentId`, `labelKey`, `label`, `sortOrder`. |
| `screens` | Pantallas: `id`, `moduleCode`, `categoryId`, `route`, `labelKey`, `label`, `sortOrder`, `capability` (`FeatureKey`), `requiresExternalEntitlement`, `accessPermission`, `actionPermissions`. |
| `capabilities` | `key`, `moduleCode`, `kind` (`commercial`, `operationalDependency`, `internalProcess`), `label`, `description`, `sortOrder`, `screens`, `permissions`, `requires`, `conditional`. |
| `permissions` | Permisos en uso: `key`, `screens`, `capabilities`, `operations`, `sharedAcrossScreens`, `sharedAcrossCapabilities`. |
| `operations` | Endpoints reales protegidos por `perm:*`: `id` (`MÉTODO /ruta`), `httpMethod`, `route`, `handler` (`Controller.Action`), `permissions`, `functionalCapability`, `sharedCapabilities`, `relatedCapabilities`, `resolution`. |

Identificadores estables: `id` de pantallas y categorías son los GUID del Kernel; claves de capacidad
y de permiso son constantes del Kernel. Orden determinista: módulos por `sortOrder`/`code`;
categorías y pantallas por módulo y ruta; capacidades y permisos por clave; operaciones por ruta y
método (todo ordinal).

Relación operación ↔ capacidad (las candidatas son las capacidades cuyas pantallas exponen alguno
de los permisos exigidos):

| Campo | Significado |
|---|---|
| `resolution` | `accredited`: capacidad funcional principal acreditada por evidencia declarada (`HandlersCsv`) entre las candidatas. `inferred`: única candidata por permiso exclusivo, **sin evidencia**: relación funcional todavía no acreditada. `shared`: operación genuinamente compartida (`SharedHandlersCsv`), sin capacidad principal. `ambiguous`: varias candidatas sin evidencia. `unresolved`: ninguna candidata. |
| `functionalCapability` | Capacidad funcional principal (`accredited` o `inferred`); `null` en los demás casos. |
| `sharedCapabilities` | Capacidades que comparten la operación (`shared`); vacío en los demás casos. |
| `relatedCapabilities` | Candidatas restantes: relación indirecta por permisos compartidos o adicionales. |

La evidencia se busca primero para la acción exacta y luego para su controlador, y solo cuenta si la
capacidad declarada ya es candidata por los permisos de la operación.

Ninguna de estas relaciones es una regla de autorización (ni ANY/ALL): el acceso depende solo de los
permisos RBAC y del contexto; el cumplimiento comercial pertenece a F3.
Respuestas: 200; 401 sin token técnico válido; 403 sin el scope `integration.catalog.read` o sin
HTTPS (ZH-PLATFORM-F2).

---

## Dev Only (non-production)

| Method | Route | Auth | Notes |
|--------|-------|------|-------|
| GET | `/api/dev/redis-health` | Anonymous | Returns 404 outside Development env |
| GET | `/api/dev/cache-metrics` | Anonymous | Returns 404 outside Development env |

---

## Ghost Endpoint Inventory (Frontend calls — Backend NOT implemented)

The following frontend service files call endpoints that have no corresponding backend controller.
They will return 404. Frontend pages that use them will show empty state or error.

| Frontend Service | Ghost Endpoint(s) | Backend Module Needed |
|---|---|---|
| `accountingService.ts` | `GET/POST /api/v1/finance/accounts`, `GET/POST /api/v1/finance/accounts/journal-entries`, etc. | Finance/Accounting |
| `accountingConfigService.ts` | `GET/PUT /api/v1/finance/config`, `GET/POST/DELETE /api/v1/finance/config/gastos` | Finance config |
| `salesInvoicesService.ts` | `GET/POST /api/v1/sales/invoices/*` | Sales module |
| `salesOrderService.ts` | `GET/POST /api/v1/sales/orders/*` | Sales module |
| `quoteService.ts` | `GET/POST /api/v1/sales/quotes/*` | Sales module |
| `creditNotesService.ts` | `GET/POST /api/v1/sales/credit-notes/*` | Sales module |
| `withholdingReceivedService.ts` | `GET/POST /api/v1/sales/withholding-received` | Sales module |
| `purchaseInvoicesService.ts` | `GET/POST /api/v1/purchases/invoices/*` | Purchasing module |
| `purchaseOrderService.ts` | `GET/POST /api/v1/purchases/orders/*` | Purchasing module |
| `purchaseCreditNotesService.ts` | `GET/POST/PUT /api/v1/purchases/credit-notes/*` | Purchasing module |
| `withholdingIssuedService.ts` | `GET/PUT /api/v1/purchases/withholding-issued/*` | Purchasing module |
| `adjustmentService.ts` | `GET/POST /api/v1/inventory/adjustments/*` | Inventory module |
| `kardexService.ts` | `GET /api/v1/inventory/kardex/*` | Inventory module |
| `stockService.ts` | `GET /api/v1/inventory/stock/*` | Inventory module |
| `transferService.ts` | `GET/POST /api/v1/inventory/transfers/*` | Inventory module |
| `warehouseService.ts` | `GET/POST/PUT /api/v1/inventory/warehouses/*` | Inventory module |
| `inventoryItemService.ts` | `GET/POST /api/v1/inventory/lots`, `GET/POST /api/v1/inventory/serials` | Inventory module |
| `establishmentService.ts` | `GET/POST/PUT /api/v1/settings/branches/{id}/establishments/*` | Branches settings |
| `emissionPointService.ts` | `GET/POST/PUT /api/v1/settings/establishments/{id}/emission-points/*` | Branches settings |
| `billingSettingsService.ts` | `GET/PUT /api/v1/settings/ride` | SRI/Billing config |
| `sriService.ts` | `GET/PUT /api/v1/settings/sri` | SRI config |
| `carrierService.ts` | `GET/POST/PUT /api/v1/logistics/carriers/*` | Logistics module |
| `cashBankService.ts` | `GET /api/v1/cash/bank/*` | Cash/Bank module |
| `expensesService.ts` | `GET/POST /api/v1/expenses/*` | Expenses module |
| `digitalItemService.ts` | `GET/POST /api/v1/digital-items/*` | Digital items |
| `kitService.ts` | `GET/POST /api/v1/kits/*` | Kits |
| `pricingService.ts` | `GET/POST /api/v1/pricing/*` | Pricing |
| `supplierCatalogService.ts` | `GET/POST /api/v1/supplier-catalog/*` | Supplier catalog |

---

## Rules

1. **No frontend code may call an endpoint not in this registry.**
2. Endpoints marked ⚠️ are known gaps — use `apiContractValidator` to log warnings in dev.
3. When a new backend controller is added, update this file in the same PR.
4. Route format: `/api/v1/{bounded-context}/{resource}` (or `/api/integration/v1/*`, `/api/dev/*` for the documented exceptions) — no aliases, no duplicates.
