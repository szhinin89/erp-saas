/** Longitud máxima del nombre de un ítem; igual a `ItemCode.ShortNameMaxLength` del backend. */
export const ITEM_NAME_MAX_LENGTH = 300;

/** Longitud máxima de la descripción de un ítem; igual a `ItemCode.DescriptionMaxLength` del backend. */
export const ITEM_DESCRIPTION_MAX_LENGTH = ITEM_NAME_MAX_LENGTH;

/** Tope de la descripción de una línea de documento; coincide con `descripcion` de los XML del SRI. */
export const DOCUMENT_LINE_DESCRIPTION_MAX_LENGTH = 300;

/**
 * Descripción de línea «SKU — nombre». Si no cabe en el límite del documento se usa solo el nombre
 * completo, sin truncarlo: el SKU viaja aparte en la línea.
 */
export function buildItemLineDescription(sku: string, name: string): string {
  const label = `${sku} \u2014 ${name}`;
  return label.length <= DOCUMENT_LINE_DESCRIPTION_MAX_LENGTH ? label : name;
}
