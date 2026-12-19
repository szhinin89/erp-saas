import { HELP_KEYS, type HelpKeyId } from "./helpKeys";
import type { HelpContent } from "./helpTypes";

/** Único punto de datos de ayuda contextual (equivalente a messageCatalog.ts). 1 helpKey = 1 entrada. */
export const HELP_REGISTRY: Record<HelpKeyId, HelpContent> = {
  [HELP_KEYS.COMPANY_FISCAL_TAX_REGIME]: {
    i18nPrefix: "help.companyFiscal.taxRegime",
    title: "Régimen tributario",
    short: "Clasificación tributaria de la empresa. Seleccione el régimen que consta en su información fiscal vigente.",
    long: "El ERP lo guarda en el perfil fiscal y lo utiliza al resolver la política de Consumidor Final."
  },
  [HELP_KEYS.COMPANY_FISCAL_SPECIAL_TAXPAYER]: {
    i18nPrefix: "help.companyFiscal.specialTaxpayer",
    title: "Contribuyente especial",
    short: "Número de resolución que acredita la designación de contribuyente especial. Complételo solo si la empresa tiene esa designación.",
    long: "El ERP conserva este dato fiscal para los comprobantes; ingresarlo no otorga la designación del SRI."
  },
  [HELP_KEYS.COMPANY_FISCAL_RETENTION_AGENT_RESOLUTION]: {
    i18nPrefix: "help.companyFiscal.retentionAgentResolution",
    title: "Agente de retención: resolución",
    short: "Resolución de designación como agente de retención. Complete su número y vigencia cuando exista una designación aplicable a la empresa.",
    long: "El ERP registra la designación del emisor con su vigencia para los comprobantes. Es distinta de las casillas operativas de retención de renta e IVA."
  },
  [HELP_KEYS.COMPANY_FISCAL_RETENTION_AGENT_EFFECTIVE_FROM]: {
    i18nPrefix: "help.companyFiscal.retentionAgentEffectiveFrom",
    title: "Agente de retención: vigencia",
    short: "Fecha desde la que rige la resolución de agente de retención. Complétela junto con el número de resolución, según la designación recibida.",
    long: "El ERP conserva la fecha para determinar la vigencia de la designación del emisor en los comprobantes."
  },
  [HELP_KEYS.COMPANY_FISCAL_LARGE_TAXPAYER_RESOLUTION]: {
    i18nPrefix: "help.companyFiscal.largeTaxpayerResolution",
    title: "Gran contribuyente: resolución",
    short: "Resolución de designación como gran contribuyente. Complétela con su vigencia solo cuando la empresa tenga esa designación.",
    long: "El ERP registra esta condición fiscal del emisor para los comprobantes; el registro no concede una calificación del SRI."
  },
  [HELP_KEYS.COMPANY_FISCAL_LARGE_TAXPAYER_EFFECTIVE_FROM]: {
    i18nPrefix: "help.companyFiscal.largeTaxpayerEffectiveFrom",
    title: "Gran contribuyente: vigencia",
    short: "Fecha desde la que rige la resolución de gran contribuyente. Complétela junto con la resolución según la designación recibida.",
    long: "El ERP conserva la fecha para determinar la vigencia de esta condición del emisor en los comprobantes."
  },
  [HELP_KEYS.COMPANY_FISCAL_ACCOUNTING_REQUIRED]: {
    i18nPrefix: "help.companyFiscal.accountingRequired",
    title: "Obligación de llevar contabilidad",
    short: "Indica si la empresa está obligada a llevar contabilidad. Actívela cuando esa obligación conste en su información fiscal vigente.",
    long: "El ERP registra la obligación fiscal para los comprobantes. El modo de operación contable se configura por separado."
  },
  [HELP_KEYS.COMPANY_FISCAL_FOREIGN_TRADE]: {
    i18nPrefix: "help.companyFiscal.foreignTrade",
    title: "Comercio exterior",
    short: "Indica que la empresa realiza operaciones de comercio exterior. Actívela si corresponde a su actividad.",
    long: "El ERP guarda este indicador en el perfil fiscal. No activa, desactiva ni oculta las retenciones de renta o IVA."
  },
  [HELP_KEYS.COMPANY_FISCAL_WITHHOLDS_RENTA]: {
    i18nPrefix: "help.companyFiscal.withholdsRenta",
    title: "Retención de renta",
    short: "Active esta opción si la empresa debe efectuar retenciones de Impuesto a la Renta a sus proveedores. El ERP evaluará si corresponde retener en cada operación",
    long: "El ERP lo consulta para evaluar si procede retener renta en compras, junto con las demás reglas aplicables. Es independiente de comercio exterior y de IVA; esta configuración no sustituye y no acredita una designación oficial del SRI como agente de retención."
  },
  [HELP_KEYS.COMPANY_FISCAL_WITHHOLDS_VAT]: {
    i18nPrefix: "help.companyFiscal.withholdsVat",
    title: "Retención de IVA",
    short: "Active esta opción si la empresa debe efectuar retenciones de IVA a sus proveedores. El ERP evaluará si corresponde retener en cada operación",
    long: "El ERP lo consulta para evaluar si procede retener IVA en compras, junto con las demás reglas aplicables. Es independiente de comercio exterior y de renta; esta configuración no sustituye y no acredita una designación oficial del SRI como agente de retención."
  },

  [HELP_KEYS.SALES_CUSTOMER_CONSUMER_FINAL]: {
    title: "Consumidor Final",
    short: "Solo para ventas a contado hasta {maxConsumerFinalAmount}.",
    long: "Para superar este valor, seleccione un cliente identificado.",
  },
  [HELP_KEYS.SALES_EMISSION_SECTION]: {
    title: "Datos de Emisión",
    short: "Sucursal, caja, punto y tipo de documento se resuelven automáticamente según su sesión.",
    long: "Los define el servidor a partir de la caja/sucursal abierta; no se editan aquí.",
  },
  [HELP_KEYS.SALES_EMISSION_TYPE]: {
    title: "Tipo de Emisión",
    short: "Física o Electrónica según la configuración SRI del punto de emisión.",
    long: "Lo determina la configuración del punto de emisión, no se puede cambiar desde esta pantalla.",
  },
  [HELP_KEYS.SALES_SRI_PAYMENT_METHOD_DEFAULT]: {
    title: "Forma Pago SRI por defecto",
    short: "Se usa solo si una forma de cobro no tiene mapeo SRI configurado.",
    long: "Cada forma de cobro (Efectivo, Tarjeta, Transferencia, etc.) puede tener su propio código SRI configurado en Métodos de Pago. Este valor de cabecera es el respaldo que se aplica únicamente cuando esa forma de cobro no tiene su propio mapeo.",
  },
  [HELP_KEYS.SALES_CASH_SESSION]: {
    title: "Caja",
    short: "Caja asociada a su sesión activa; se abre desde el módulo de Caja antes de facturar.",
  },
  [HELP_KEYS.SALES_PAYMENTS_SECTION]: {
    title: "Formas de Cobro",
    short: "Registre uno o varios medios de pago hasta cubrir el total a cobrar.",
    long: "Puede combinar efectivo, tarjeta, transferencia, cheque o crédito (si el cliente lo permite).",
  },
  [HELP_KEYS.SALES_PAYMENTS_CASH_RECEIVED]: {
    title: "Efectivo recibido",
    short: "Dinero en efectivo que el cliente entrega en caja.",
    long: "Se usa solo para calcular Falta / Pago exacto / Vuelto; no cambia el monto aplicado a la factura.",
  },
  [HELP_KEYS.SALES_PAYMENTS_CHANGE]: {
    title: "Vuelto",
    short: "Diferencia entre el monto recibido en efectivo y el total a cobrar.",
  },
  [HELP_KEYS.SALES_CHECKLIST]: {
    title: "Checklist de emisión",
    short: "Resume qué falta completar antes de poder emitir la factura.",
    long: "Se actualiza automáticamente según cliente, líneas, caja y formas de pago registradas.",
  },
  [HELP_KEYS.SALES_PRODUCT_SEARCH]: {
    title: "Buscar productos",
    short: "Escriba nombre, código o escanee con lector de código de barras (F2).",
  },
  [HELP_KEYS.SALES_STOCK]: {
    title: "Stock disponible",
    short: "Cantidad disponible en la bodega seleccionada para esta línea.",
    long: "Se actualiza en tiempo real; una venta puede quedar bloqueada si supera el stock disponible.",
  },
  [HELP_KEYS.SALES_PRICING]: {
    title: "Precios",
    short: "Precio sin IVA, IVA calculado y precio final por unidad.",
    long: "El precio final es el que paga el cliente; el costo nunca se muestra en ventas.",
  },
  [HELP_KEYS.PURCHASES_SUPPLIER]: {
    i18nPrefix: "help.purchases.supplier",
    title: "Proveedor",
    short: "Selecciónelo por RUC o nombre; sus datos fiscales se completan automáticamente.",
  },
  [HELP_KEYS.PURCHASES_SRI_AUTHORIZATION]: {
    i18nPrefix: "help.purchases.sriAuthorization",
    title: "Autorización SRI",
    short: "Número de autorización emitido por el SRI para este comprobante electrónico.",
  },
  [HELP_KEYS.PURCHASES_SRI_AUTHORIZATION_DATE]: {
    i18nPrefix: "help.purchases.sriAuthorizationDate",
    title: "Fecha y hora de autorización",
    short: "Fecha y hora en que el SRI autorizó este comprobante.",
  },
  [HELP_KEYS.PURCHASES_XML_RECEIVED]: {
    i18nPrefix: "help.purchases.xmlReceived",
    title: "XML recibido",
    short: "Indica si esta línea proviene del XML/TXT enviado por el proveedor.",
    long: "Si la compra fue manual, no hay XML de origen.",
  },
  [HELP_KEYS.PURCHASES_ITEM_MATCHING]: {
    i18nPrefix: "help.purchases.itemMatching",
    title: "Matching de ítems",
    short: "Compara el producto de la línea con el ítem ya registrado en el catálogo interno.",
  },
  [HELP_KEYS.PURCHASES_WAREHOUSE]: {
    i18nPrefix: "help.purchases.warehouse",
    title: "Bodega",
    short: "Bodega destino donde ingresará el stock de esta compra.",
    long: "Puede sobrescribirse por línea si un producto va a otra bodega.",
  },
  [HELP_KEYS.PURCHASES_VAT]: {
    i18nPrefix: "help.purchases.vat",
    title: "IVA",
    short: "Impuesto al valor agregado calculado sobre las líneas gravadas de la factura.",
  },
  [HELP_KEYS.PURCHASES_RETENTIONS]: {
    i18nPrefix: "help.purchases.retentions",
    title: "Retenciones",
    short:
      "Retenciones de IVA y Renta según el proveedor y la empresa. Se definen en el borrador y se emiten al confirmar la compra; el registro ante el SRI se hace después.",
  },
  [HELP_KEYS.PURCHASES_PAYMENT_SCHEDULE]: {
    i18nPrefix: "help.purchases.paymentSchedule",
    title: "Plazos de pago",
    short: "Cuotas y fechas de vencimiento de esta compra a crédito.",
  },
  [HELP_KEYS.PURCHASES_CREDIT_NOTE]: {
    title: "Nota de crédito",
    short: "Tipo de nota de crédito según si el origen es una compra registrada o un XML recibido.",
  },
  [HELP_KEYS.PURCHASES_RECEPTION_OVERVIEW]: {
    title: "¿Qué puede hacer aquí?",
    short:
      "Aquí puede consultar el XML, validar el proveedor y procesar cada comprobante como Compra, Gasto o Nota de crédito de compra.",
  },
  // PURCHASES-RECEPTION-FILTERS-01 — criterio del filtro "Solo requieren atención".
  [HELP_KEYS.PURCHASES_RECEPTION_ATTENTION]: {
    i18nPrefix: "help.purchasesReception.attention",
    title: "Solo requieren atención",
    short:
      "Comprobantes sin registro ERP activo que tienen algo pendiente: proveedor pendiente o inactivo, XML pendiente o con error en esta sesión, o lectura fallida o con advertencias.",
    long: "No equivale a «Sin registrar»: un comprobante listo para registrar no aparece aquí.",
  },
  [HELP_KEYS.ACCOUNTING_REPORTS_GENERAL_JOURNAL]: {
    i18nPrefix: "help.accountingReports.generalJournal",
    title: "Libro Diario: qué es y cómo se lee",
    short: "¿Qué es? El registro cronológico de todos los asientos contabilizados: cada operación del ERP con las cuentas que afecta.",
    long: "¿Cómo se lee? Cada bloque es un asiento: su encabezado indica número, fecha, operación y documento de origen; debajo, el código y la cuenta de cada línea con su monto en Debe o en Haber, y el total del asiento, donde Debe y Haber son iguales. El pie suma los asientos de la página indicada.",
  },
  [HELP_KEYS.ACCOUNTING_REPORTS_GENERAL_LEDGER]: {
    i18nPrefix: "help.accountingReports.generalLedger",
    title: "Libro Mayor: qué es y cómo se lee",
    short: "¿Qué es? El historial de cada cuenta: su saldo inicial, los movimientos del período y el saldo con el que termina.",
    long: "¿Cómo se lee? Elija una cuenta del índice para ver su mayor: parte del saldo inicial, cada movimiento muestra fecha, asiento, referencia, Debe, Haber y el saldo acumulado después de él, y termina en el saldo final. Los saldos siguen la naturaleza de la cuenta: un valor negativo indica saldo contrario a su naturaleza.",
  },
  [HELP_KEYS.ACCOUNTING_REPORTS_TRIAL_BALANCE]: {
    i18nPrefix: "help.accountingReports.trialBalance",
    title: "Balance de Comprobación: qué es y cómo se lee",
    short: "¿Qué es? La matriz de todas las cuentas con sus saldos y movimientos, que comprueba que lo registrado en el Debe es igual a lo registrado en el Haber.",
    long: "¿Cómo se lee? Por cuenta, agrupada por tipo: saldo inicial, movimientos del período y saldo final, en columnas deudoras y acreedoras. La fila Comprobación indica si los movimientos cuadran (Debe = Haber) y si los totales de saldo inicial y de saldo final son iguales entre Deudor y Acreedor.",
  },
  [HELP_KEYS.ACCOUNTING_REPORTS_INCOME_STATEMENT]: {
    i18nPrefix: "help.accountingReports.incomeStatement",
    title: "Estado de Resultados: qué es y cómo se lee",
    short: "¿Qué es? El resultado económico del período: cuánto se ganó o se perdió con las operaciones contabilizadas.",
    long: "¿Cómo se lee? Se lee de arriba hacia abajo: Ingresos (−) Costos (=) Utilidad bruta (−) Gastos (=) Utilidad o pérdida neta. La columna Detalle muestra cada cuenta y la columna Total, el total de cada concepto. Solo incluye lo contabilizado en el período, sin saldo inicial; un resultado negativo se presenta como pérdida.",
  },
  [HELP_KEYS.ACCOUNTING_REPORTS_BALANCE_SHEET]: {
    i18nPrefix: "help.accountingReports.balanceSheet",
    title: "Balance General: qué es y cómo se lee",
    short: "¿Qué es? La situación financiera de la empresa a la fecha de corte: lo que tiene (Activo), lo que debe (Pasivo) y lo que pertenece a sus propietarios (Patrimonio).",
    long: "¿Cómo se lee? Saldos acumulados hasta la fecha de corte. Las cuentas aparecen bajo su grupo del Plan de Cuentas, con su monto en Detalle y el total de cada sección en Total. Debe cumplirse Activo = Pasivo + Patrimonio: la fila Comprobación muestra el resultado y la diferencia. Patrimonio incluye los resultados aún no cerrados, calculados por el sistema contable.",
  },
  [HELP_KEYS.ACCOUNTING_POSTING_RULES_OVERVIEW]: {
    i18nPrefix: "help.accountingPostingRules.overview",
    title: "Reglas contables: qué son",
    short: "Cada regla indica qué cuentas usa el ERP para contabilizar automáticamente una operación de un módulo, por ejemplo una venta o un depósito bancario.",
    long: "Hay una regla por operación. Fija: todas sus cuentas se configuran aquí. Mixta: aquí se configura una parte y el módulo origen aporta el resto. Habilitadora: el módulo origen aporta todas las cuentas y la regla solo permite contabilizar. Una operación sin regla, o con su regla inactiva, no se contabiliza.",
  },
  [HELP_KEYS.ACCOUNTING_POSTING_RULES_ENTRY]: {
    i18nPrefix: "help.accountingPostingRules.entry",
    title: "Asiento que genera: cómo se lee",
    short: "Cada fila es una línea del asiento, en el Debe o en el Haber. «Cuenta fija» es la cuenta configurada en esta regla; «Aporta el origen» es una cuenta que el módulo origen determina en cada operación.",
    long: "La base del monto indica qué valor del documento lleva cada línea fija, por ejemplo el subtotal o el IVA. Las cuentas del origen salen de la configuración de ese módulo (caja, banco, motivo, medio de pago o subcategoría), no de esta pantalla. «Editar líneas» cambia solo las líneas fijas y afecta únicamente contabilizaciones futuras.",
  },
  [HELP_KEYS.ACCOUNTING_POSTING_RULES_STATUS]: {
    i18nPrefix: "help.accountingPostingRules.status",
    title: "Activar o desactivar una regla",
    short: "Una regla activa se usa en cada nueva operación de su tipo. Al desactivarla, esas operaciones no podrán contabilizarse hasta reactivar una regla válida.",
    long: "Los asientos ya publicados no cambian. Para reactivarla, la regla debe volver a cumplir la validación: cuentas activas que admiten movimientos y las líneas de Debe y Haber que exige la operación.",
  },
  [HELP_KEYS.ELECTRONIC_DOCUMENTS_MONITOR_CURRENT_STATE]: {
    i18nPrefix: "help.electronicDocumentsMonitor.currentState",
    title: "Estado actual",
    short: "Cantidad de documentos según su estado actual, sin límite de fecha y de ambos ambientes (Pruebas y Producción). Pulse un indicador para ver esos documentos.",
    long: "Pendientes: Borrador y XML generado. En proceso: Firmado, Enviado y Recibido. Con error: Reintentos agotados y Falló la generación. Despachando, Anulación en trámite, Anulado y Descartado no se cuentan aquí; búsquelos con el filtro Estado.",
  },
  [HELP_KEYS.ELECTRONIC_DOCUMENTS_MONITOR_TODAY]: {
    i18nPrefix: "help.electronicDocumentsMonitor.today",
    title: "Hoy",
    short: "Indicadores del día en curso, según la zona horaria de la empresa.",
    long: "Registrados hoy: documentos creados hoy, en cualquier estado. Autorizados hoy: autorizados por el SRI hoy. Errores hoy: documentos Rechazados, con Reintentos agotados o con Falló la generación cuya última actualización fue hoy.",
  },
  [HELP_KEYS.ELECTRONIC_DOCUMENTS_MONITOR_FOLLOW_UP]: {
    i18nPrefix: "help.electronicDocumentsMonitor.followUp",
    title: "Seguimiento",
    short: "Rechazados y Reintentos pendientes muestran la situación actual; el tiempo promedio de autorización es histórico.",
    long: "Reintentos pendientes: documentos con al menos un intento que el proceso automático volverá a intentar. Tiempo promedio: desde la creación hasta la autorización, considerando todos los documentos autorizados.",
  },
  [HELP_KEYS.ELECTRONIC_DOCUMENTS_MONITOR_ATTENTION]: {
    i18nPrefix: "help.electronicDocumentsMonitor.attention",
    title: "Documentos que requieren atención",
    short: "Los más recientes en estados que pueden requerir revisión: Rechazado, Reintentos agotados, Falló la generación y Despachando.",
    long: "Abra el detalle para ver los mensajes del SRI, el historial y las acciones disponibles según sus permisos. «Ver todos» abre Documentos con este mismo filtro.",
  },
  [HELP_KEYS.ELECTRONIC_DOCUMENTS_MONITOR_SRI_SERVICES]: {
    i18nPrefix: "help.electronicDocumentsMonitor.sriServices",
    title: "Comunicación con el SRI",
    short: "Estado técnico de Recepción y Autorización en el ambiente vigente de la empresa, calculado con las comunicaciones recientes. No indica si un comprobante fue autorizado.",
    long: "«Sin verificar» significa que aún no hay comunicaciones suficientes para evaluar el servicio; no significa que esté caído. El estado de cada comprobante se consulta en Documentos.",
  },
  [HELP_KEYS.EXPENSES_DOCUMENT_DATA]: {
    i18nPrefix: "help.expenses.documentData",
    title: "Datos del comprobante",
    short: "Datos de la factura o comprobante que entregó el proveedor.",
    long: "Los datos marcados «Del XML» provienen del comprobante electrónico recibido; puede corregirlos si es necesario. El resto lo completa usted.",
  },
  [HELP_KEYS.EXPENSES_DOCUMENT_CONCEPTS]: {
    i18nPrefix: "help.expenses.concepts",
    title: "Conceptos del gasto",
    short: "Cada concepto se asigna a una categoría de gasto.",
    long: "La categoría elegida define la cuenta contable donde se registra el gasto. «Categoría por asignar» indica un concepto que aún no tiene categoría.",
  },
  [HELP_KEYS.EXPENSES_TAX_SUPPORT]: {
    i18nPrefix: "help.expenses.taxSupport",
    title: "Sustento tributario",
    short: "Código del SRI que indica cómo sustenta este gasto el crédito tributario o el costo.",
    long: "Si lo deja vacío, se usa el código configurado para el proveedor, cuando exista.",
  },
  [HELP_KEYS.EXPENSES_RETENTION_EVALUATION]: {
    i18nPrefix: "help.expenses.retentionEvaluation",
    title: "Evaluación de retención",
    short: "Indica si este gasto está sujeto a retención de IVA o de Renta con la configuración actual.",
    long: "Depende de la empresa, del proveedor y de los códigos de retención configurados. Si aplica, puede generar la retención al confirmar el gasto.",
  },
  [HELP_KEYS.LABELS_DESIGN_GEOMETRY]: {
    i18nPrefix: "help.labels.designGeometry",
    title: "Posición y tamaño",
    short: "Todas las medidas están en milímetros (mm), con hasta dos decimales. X es la distancia desde el borde izquierdo y Y desde el borde superior de la etiqueta.",
    long: "El origen (0, 0) es la esquina superior izquierda. X + ancho no puede superar el ancho de la etiqueta y Y + alto no puede superar su alto. Las medidas nunca se redondean.",
  },
  [HELP_KEYS.LABELS_DESIGN_LAYERS]: {
    i18nPrefix: "help.labels.designLayers",
    title: "Orden de los elementos",
    short: "Los elementos se dibujan en el orden de la lista: el primero queda al fondo y el último encima.",
    long: "Use las flechas para cambiar el orden. Evite tapar el precio o el código de barras con otros elementos.",
  },
  [HELP_KEYS.LABELS_DESIGN_TYPOGRAPHY]: {
    i18nPrefix: "help.labels.designTypography",
    title: "Tipografía",
    short: "El tamaño de letra se indica en puntos (pt): 1 pt equivale a 0.35 mm. Un texto de 8 pt ocupa unos 2.8 mm de alto por línea.",
    long: "Solo se ofrecen las familias tipográficas instaladas en el servidor. La negrita usa la variante real de la familia.",
  },
  [HELP_KEYS.LABELS_DESIGN_OVERFLOW]: {
    i18nPrefix: "help.labels.designOverflow",
    title: "Cuando el texto no cabe",
    short: "Detener y avisar: la impresión no se genera y se indica el producto. Continuar en la línea siguiente: el texto se reparte en varias líneas. Cortar con «…» y avisar: queda una línea terminada en puntos suspensivos.",
    long: "La letra nunca se reduce automáticamente. El precio solo admite «Detener y avisar», porque nunca se divide ni se corta.",
  },
  [HELP_KEYS.LABELS_DESIGN_SCHEMATIC]: {
    i18nPrefix: "help.labels.designSchematic",
    title: "Vista aproximada",
    short: "Muestra la etiqueta a escala, con datos de ejemplo, la posición y el tamaño de cada elemento. Haga clic en un elemento para editarlo.",
    long: "No es el resultado final: el servidor mide el texto y dibuja el código de barras y el logotipo. Use Vista previa PDF para ver el documento exacto.",
  },
  [HELP_KEYS.LABELS_DESIGN_RESOLUTION]: {
    i18nPrefix: "help.labels.designResolution",
    title: "Resolución de la impresora",
    short: "Seleccione la resolución real de la impresora que imprimirá las etiquetas: 203 DPI (estándar) o 300 DPI (alta resolución).",
    long: "No elija la resolución que permita acomodar más contenido: si no coincide con la impresora, las barras se imprimen con otro ancho y el código puede no leerse. La resolución cambia las dimensiones mínimas del código de barras.",
  },
  [HELP_KEYS.LABELS_DESIGN_BARCODE]: {
    i18nPrefix: "help.labels.designBarcode",
    title: "Compatibilidad del código de barras",
    short: "El servidor calcula el espacio mínimo con las mismas reglas con las que imprime: tipo de código, resolución, zonas de silencio y texto legible.",
    long: "El código de ejemplo solo sirve para diseñar. Si el espacio es menor que el mínimo, la etiqueta no se puede imprimir: aumente el elemento, use «Ajustar al tamaño mínimo» o una etiqueta más grande. El código nunca se comprime ni se deforma.",
  },
  [HELP_KEYS.LABELS_PAPER_KIND]: {
    i18nPrefix: "help.labels.paperKind",
    title: "Rollo u hoja",
    short: "Rollo: impresora de etiquetas continua; cada página contiene una sola etiqueta. Hoja: papel con varias etiquetas, distribuidas en filas y columnas.",
    long: "En un rollo el ERP fija una fila, una columna y separaciones en cero.",
  },
  [HELP_KEYS.LABELS_PAPER_PAGE]: {
    i18nPrefix: "help.labels.paperPage",
    title: "Dimensiones del papel",
    short: "Ancho y alto de la página en milímetros. En un rollo, es el tamaño de cada etiqueta más sus márgenes.",
    long: "Use las medidas reales del papel, con hasta dos decimales y como máximo 500 mm por lado.",
  },
  [HELP_KEYS.LABELS_PAPER_MARGINS]: {
    i18nPrefix: "help.labels.paperMargins",
    title: "Márgenes",
    short: "Espacio en blanco entre el borde del papel y la primera etiqueta, en milímetros.",
    long: "Tras restar los márgenes deben quedar al menos 10 mm útiles por cada lado.",
  },
  [HELP_KEYS.LABELS_PAPER_GRID]: {
    i18nPrefix: "help.labels.paperGrid",
    title: "Distribución",
    short: "Columnas y filas indican cuántas etiquetas hay en la hoja. Los espacios entre columnas y entre filas separan etiquetas vecinas.",
    long: "El tamaño máximo de cada etiqueta es el papel menos los márgenes y los espacios, repartido entre columnas y filas. La plantilla elegida al imprimir debe caber en ese tamaño.",
  },
  [HELP_KEYS.LABELS_PRINT_PROFILE]: {
    i18nPrefix: "help.labels.printProfile",
    title: "Perfil de impresión y resolución",
    short: "El perfil es un nombre para reconocer esta configuración de impresión (por ejemplo, «Térmica mostrador»). La resolución (DPI) debe coincidir con la impresora que usará: 203 o 300 puntos por pulgada.",
    long: "La impresora física no se elige aquí: se selecciona en el diálogo de impresión del sistema operativo al imprimir el PDF. El ERP no guarda impresoras, direcciones ni controladores; el código de barras se calcula para la resolución indicada.",
  },
  [HELP_KEYS.LABELS_PRINT_CONFIGURATION]: {
    i18nPrefix: "help.labels.printConfiguration",
    title: "Configuración de impresión",
    short: "Por defecto se usa la configuración predeterminada del contexto. Cambie la plantilla, el formato o el perfil solo para esta impresión.",
    long: "Un campo vacío usa el predeterminado. El perfil y el DPI se indican juntos.",
  },
  [HELP_KEYS.LABELS_TEMPLATES_OVERVIEW]: {
    i18nPrefix: "help.labels.templatesOverview",
    title: "Plantillas de etiquetas",
    short: "Reúne los diseños de etiqueta de la empresa, con su tamaño y si se pueden usar para imprimir.",
    long: "«Nueva plantilla» y «Ver» abren el diseñador; abrirlo no modifica nada. Al guardar, los cambios se publican como una versión nueva y las anteriores quedan en el historial. Solo se imprime con plantillas activas que tengan una versión publicada. «Borrador pendiente» indica cambios anteriores sin publicar, recuperables con «Ver». Al desactivar una plantilla deja de ofrecerse para imprimir y los predeterminados que la usen quedan inválidos hasta que elija otra; no se elimina y puede activarla de nuevo.",
  },
  [HELP_KEYS.LABELS_TEMPLATES_HISTORY]: {
    i18nPrefix: "help.labels.templatesHistory",
    title: "Historial de versiones",
    short: "Muestra todas las versiones de la plantilla: la vigente, las anteriores y, si existe, un borrador pendiente.",
    long: "Al imprimir se usa la versión vigente. Las versiones guardadas no se modifican. «Consultar» abre la versión en solo lectura. «Usar como base» inicia una plantilla nueva con ese diseño: la plantilla original no cambia y nada se guarda hasta que pulse Guardar.",
  },
  [HELP_KEYS.LABELS_PAPERS_OVERVIEW]: {
    i18nPrefix: "help.labels.papersOverview",
    title: "Formatos de papel",
    short: "Define el papel donde se imprimen las etiquetas: rollo continuo u hoja con varias etiquetas.",
    long: "«Papel» es la medida física y «Espacio por etiqueta» es el tamaño máximo que admite cada una, ya descontados márgenes y separaciones. Una plantilla solo puede imprimirse en un formato donde quepa. Al desactivar un formato deja de ofrecerse para imprimir y los predeterminados que lo usen quedan inválidos hasta que elija otro; no se elimina y puede activarlo de nuevo.",
  },
  [HELP_KEYS.LABELS_PAPER_FORM]: {
    i18nPrefix: "help.labels.paperForm",
    title: "Formato de papel",
    short: "Registra las medidas reales de un rollo u hoja para que las etiquetas se impriman en su lugar.",
    long: "Elija rollo u hoja, indique las medidas, los márgenes y, en hojas, la distribución. El resultado se recalcula con cada cambio y muestra qué plantillas caben. Puede guardar aunque alguna no quepa: esa plantilla no se podrá imprimir en este formato. Los cambios se aplican a las próximas impresiones. Las medidas nunca se ajustan automáticamente.",
  },
  [HELP_KEYS.LABELS_DEFAULTS_OVERVIEW]: {
    i18nPrefix: "help.labels.defaultsOverview",
    title: "Configuración predeterminada",
    short: "Preferencia opcional que propone plantilla, formato de papel y perfil según el lugar desde el que se imprime.",
    long: "Central corresponde a la pantalla Impresión de etiquetas e Ítems a los productos seleccionados en su listado. Compras e Inventario están reservados: aún no imprimen. El predeterminado no restringe las plantillas disponibles y puede cambiarse en cada impresión. Sin predeterminado, o si es inválido, la configuración se elige manualmente al imprimir. «Quitar» retira solo la preferencia; la plantilla y el formato se conservan.",
  },
  [HELP_KEYS.LABELS_DEFAULT_FORM]: {
    i18nPrefix: "help.labels.defaultForm",
    title: "Predeterminado del contexto",
    short: "Elige qué plantilla, formato de papel y perfil se propondrán al imprimir desde este lugar. Es opcional.",
    long: "Se ofrecen plantillas activas publicadas y formatos activos. Si la plantilla no cabe en el formato, se indica cuánto excede y no se puede guardar: elija otro formato, revise sus márgenes o el diseño. Guardar reemplaza el predeterminado anterior de este contexto; quien imprime puede cambiarlo en cada impresión.",
  },
  [HELP_KEYS.LABELS_DESIGN_OVERVIEW]: {
    i18nPrefix: "help.labels.designOverview",
    title: "Diseñador de etiquetas",
    short: "Define el tamaño de la etiqueta y los datos que muestra cada una.",
    long: "Indique el tamaño en milímetros y añada elementos; seleccione uno en la vista o en la lista para cambiar su posición, tamaño o contenido. La vista previa PDF muestra el resultado exacto con datos de ejemplo: no guarda ni imprime. Guardar valida el diseño y publica una versión nueva, que se usará desde la próxima impresión; las anteriores quedan en el historial. Una incompatibilidad con el ejemplo de prueba no impide guardar: los datos reales se validan al preparar la impresión y el papel en Formatos de papel. Cancelar descarta los cambios sin guardar.",
  },
  [HELP_KEYS.LABELS_PRINT_OVERVIEW]: {
    i18nPrefix: "help.labels.printOverview",
    title: "Impresión de etiquetas",
    short: "Genera un PDF con las etiquetas de los productos que elija, listo para descargar o imprimir.",
    long: "1. Busque productos e indique presentación y copias. 2. Revise la configuración: si hay un predeterminado válido se propone y puede cambiarlo solo para esta impresión; si no, elija plantilla, formato, perfil y DPI. 3. Pulse Preparar para obtener los precios y códigos vigentes y revíselos. 4. Genere el PDF para verlo, descargarlo o imprimirlo. Cualquier cambio posterior exige preparar de nuevo. Imprima a escala 100 %, sin ajustar a la página.",
  },
};
