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
  [HELP_KEYS.SALES_ORDERS_OVERVIEW]: {
    i18nPrefix: "help.salesOrders.listOverview",
    title: "Órdenes de pedido",
    short: "Lista los pedidos de venta de la sucursal activa con su estado de facturación.",
    long: "Use los filtros de estado, fecha y búsqueda para localizar un pedido y «Ver» para abrir su detalle. Un pedido registra un acuerdo comercial: no reserva existencias ni mueve inventario, y por sí solo no genera factura, cuenta por cobrar ni contabilización. Su estado indica si está sin facturar, con facturación en proceso (factura en borrador), facturado (factura autorizada) o cancelado.",
  },
  [HELP_KEYS.SALES_ORDER_FORM]: {
    i18nPrefix: "help.salesOrders.form",
    title: "Orden de pedido",
    short: "Registra o edita un pedido en borrador con cliente, condición de pago y productos o servicios.",
    long: "Elija el cliente, la fecha y la condición de pago, y agregue las líneas; los impuestos y el total con impuestos se calculan como referencia. La existencia que se muestra por producto es informativa y no impide guardar. «Guardar pedido» conserva el borrador sin reservar existencias ni generar factura. Un pedido con una factura asociada no se puede modificar hasta liberar el borrador o anular la factura.",
  },
  [HELP_KEYS.SALES_ORDER_DETAIL]: {
    i18nPrefix: "help.salesOrders.detail",
    title: "Detalle del pedido",
    short: "Muestra las líneas, el resumen, la factura vigente y el historial del pedido.",
    long: "«Facturar pedido» crea una factura en borrador con el pedido completo y la abre en Facturación, donde se emite con sus reglas habituales y con turno de caja abierto; si los valores vigentes difieren de los del pedido, se muestran para que los confirme. En esa factura no se pueden cambiar los datos comerciales del pedido. «Liberar factura», con motivo, solo procede sobre un borrador: se conserva, pero ya no puede modificarse ni autorizarse, y el pedido puede editarse y facturarse de nuevo. «Cancelar pedido» lo conserva como cancelado; no está disponible con una factura vigente o con una factura autorizada en su historial.",
  },
  [HELP_KEYS.SALES_RETURNS_OVERVIEW]: {
    i18nPrefix: "help.salesReturns.listOverview",
    title: "Devoluciones de venta",
    short: "Lista las devoluciones registradas sobre facturas de venta autorizadas, con su estado interno y su estado SRI.",
    long: "«Nueva devolución» inicia un borrador sobre una factura autorizada. Un borrador no tiene efectos; cancelarlo lo conserva como cancelado. La devolución autorizada es definitiva: reingresa los productos al inventario, emite la nota de crédito y acredita su importe a la cuenta por cobrar de la factura o, por el excedente, genera un anticipo a favor del cliente. El estado SRI muestra el avance de la nota de crédito electrónica.",
  },
  [HELP_KEYS.SALES_RETURN_FORM]: {
    i18nPrefix: "help.salesReturns.form",
    title: "Devolución de venta",
    short: "Prepara la devolución de una factura autorizada con su motivo y las cantidades a devolver.",
    long: "Busque la factura autorizada, indique el motivo y la cantidad de cada línea, sin superar lo pendiente de devolver; precios, descuentos e impuestos se toman de la factura original. Guardar conserva un borrador editable y sin efectos; el motivo queda fijado al crearlo. «Autorizar devolución» muestra la liquidación prevista y, al confirmar, reingresa el inventario, emite la nota de crédito y acredita la cuenta por cobrar o genera un anticipo por el excedente; no mueve caja y no se puede deshacer. Las facturas a Consumidor Final emitidas desde el 1 de enero de 2026 que se enviaron o pudieron enviarse al SRI no admiten nota de crédito.",
  },
  [HELP_KEYS.PURCHASES_INVOICES_OVERVIEW]: {
    i18nPrefix: "help.purchasesInvoices.listOverview",
    title: "Facturas de compra",
    short: "Lista las compras a proveedores de la sucursal activa: borradores, confirmadas, anuladas y descartadas.",
    long: "«Nueva compra» abre el formulario; también puede prepararse una compra desde Documentos de proveedores. Solo un borrador se edita o se descarta, sin efectos. «Anular compra» exige motivo y se rechaza si la compra tiene pagos, devoluciones, notas de crédito o saldo a favor aplicados, o salidas de inventario posteriores de sus productos; revierte el inventario, la cuenta por pagar y la retención, pero no anula ante el SRI la factura del proveedor. Las devoluciones y descuentos se registran con la nota de crédito del proveedor.",
  },
  [HELP_KEYS.PURCHASES_INVOICE_FORM]: {
    i18nPrefix: "help.purchasesInvoices.form",
    title: "Factura de compra",
    short: "Registra la factura de un proveedor con sus líneas, bodegas, impuestos, retención y cuotas de pago.",
    long: "«Guardar borrador» conserva los datos sin efectos para retomarlos después. «Confirmar compra» valida todo y, en una sola operación, registra la entrada de los productos al Kardex con su costo, genera la cuenta por pagar, emite la retención cuando corresponde, prepara la contabilización y actualiza el precio de venta base si el PVP de la línea es distinto. Si una validación falla, el borrador se conserva sin efectos parciales. Una compra confirmada ya no se edita: se corrige con su anulación o con una nota de crédito del proveedor.",
  },
  [HELP_KEYS.PURCHASES_CREDIT_NOTES_OVERVIEW]: {
    i18nPrefix: "help.purchasesCreditNotes.listOverview",
    title: "Notas de crédito del proveedor",
    short: "Entrada única de las notas de crédito recibidas sobre facturas de compra confirmadas: devolución de productos o descuento/bonificación.",
    long: "Una nota de crédito nace en borrador, sin efectos. Al autorizarla, una devolución de productos registra la salida del inventario, reduce la cuenta por pagar hasta su saldo y deja el excedente como saldo a favor del proveedor; un descuento o bonificación solo ajusta la cuenta por pagar y no puede superar su saldo pendiente. Cancelar una nota de crédito es una cancelación interna del ERP que revierte sus efectos; no acredita su anulación ante el SRI.",
  },
  [HELP_KEYS.PURCHASES_CREDIT_NOTE_FORM]: {
    i18nPrefix: "help.purchasesCreditNotes.form",
    title: "Nota de crédito de compra",
    short: "Registra la nota de crédito del proveedor sobre una factura de compra confirmada.",
    long: "Elija la modalidad: devolución de productos, con la cantidad devuelta de cada producto sin superar lo pendiente, o descuento/promoción, con su base e impuestos. La bodega y la unidad se toman de la factura. Guardar conserva un borrador sin efectos. «Autorizar nota de crédito» aplica sus efectos de inventario y cuenta por pagar y genera saldo a favor por el excedente. La devolución de productos no se admite si la factura tiene una retención emitida.",
  },
  [HELP_KEYS.PURCHASES_RETURNS_HISTORY]: {
    i18nPrefix: "help.purchasesReturns.history",
    title: "Historial de devoluciones de compra",
    short: "Consulta las devoluciones de compra registradas, con sus documentos, vínculos y saldos.",
    long: "Esta pantalla es solo de consulta: no crea ni modifica devoluciones. Las devoluciones de productos al proveedor se registran y autorizan desde Notas de crédito del proveedor.",
  },
  [HELP_KEYS.EXPENSES_DOCUMENTS_OVERVIEW]: {
    i18nPrefix: "help.expenses.listOverview",
    title: "Documentos de gasto",
    short: "Lista los gastos registrados por proveedor, sin productos ni movimientos de inventario.",
    long: "«Nuevo gasto» abre el formulario. Un gasto en borrador se edita libremente; el confirmado ya no se edita y solo puede anularse, con motivo. Las compras de productos para inventario se registran en Facturas de compra: un mismo comprobante no puede registrarse como compra y como gasto.",
  },
  [HELP_KEYS.EXPENSES_DOCUMENT_FORM]: {
    i18nPrefix: "help.expenses.form",
    title: "Gasto",
    short: "Registra un comprobante del proveedor y clasifica cada línea en una subcategoría de gasto.",
    long: "Indique proveedor, documento, fechas y condición de pago, y agregue las líneas con su subcategoría e IVA; la retención se define antes de confirmar. Guardar conserva un borrador sin efectos. «Confirmar gasto» congela los totales, genera la contabilización y, según la política de la empresa, la cuenta por pagar, y emite la retención. «Anular gasto» exige motivo y revierte conjuntamente cuenta por pagar, asiento y retención; se bloquea si hay saldo a favor del proveedor aplicado o pagos que impiden reversar la retención.",
  },
  [HELP_KEYS.ITEMS_OVERVIEW]: {
    i18nPrefix: "help.items.overview",
    title: "Productos",
    short: "Catálogo de productos y servicios de la empresa, con su configuración de venta, impuestos, inventario y presentaciones.",
    long: "La naturaleza se fija al crear y no cambia: un producto participa en el inventario y un servicio no usa bodega, existencias ni Kardex. Al crear un producto se registra su presentación base «Unidad»; otras presentaciones indican cuántas unidades base contienen. Una presentación usada en documentos confirmados no cambia su cantidad base: cree una nueva. El precio de venta base es la referencia de las listas de precios. Los ítems no se eliminan: se deshabilitan y pueden habilitarse de nuevo.",
  },
  [HELP_KEYS.INVENTORY_ADJUSTMENTS_OVERVIEW]: {
    i18nPrefix: "help.inventory.adjustmentsOverview",
    title: "Ajustes de inventario",
    short: "Lista los ajustes que corrigen el saldo de una bodega contra un motivo de ajuste.",
    long: "Un ajuste nace en borrador y solo afecta el inventario al ejecutarse: el ingreso entra al costo indicado y el egreso sale al costo promedio vigente, con su registro en Kardex. Un ajuste ejecutado ya no se edita; anularlo exige motivo y registra el movimiento contrario por línea. Un saldo inicial de carga inicial no se anula desde aquí.",
  },
  [HELP_KEYS.INVENTORY_ADJUSTMENT_FORM]: {
    i18nPrefix: "help.inventory.adjustmentForm",
    title: "Ajuste de inventario",
    short: "Registra un ingreso o egreso de productos en una bodega, con su motivo y sus líneas.",
    long: "Elija bodega y motivo; el motivo define si admite ingreso, egreso o ambos y puede exigir observaciones. Cada línea indica producto, presentación y cantidad; un ingreso requiere costo unitario mayor que cero. La vista previa muestra la cantidad en unidad base, el costo estimado y los avisos de existencia insuficiente. Guardar conserva el borrador; ejecutar registra los movimientos en Kardex con la fecha de la empresa y no se puede editar después.",
  },
  [HELP_KEYS.INVENTORY_TRANSFERS_OVERVIEW]: {
    i18nPrefix: "help.inventory.transfersOverview",
    title: "Transferencias entre bodegas",
    short: "Mueve existencias entre bodegas de la misma empresa con trazabilidad en Kardex.",
    long: "Indique bodega de origen y de destino, que deben ser distintas, y las líneas de productos. Una transferencia en borrador no mueve existencias. Al confirmarla se registran la salida del origen al costo promedio vigente y la entrada en el destino con ese mismo costo. Una transferencia confirmada no se anula desde esta pantalla.",
  },
  [HELP_KEYS.INVENTORY_KARDEX_OVERVIEW]: {
    i18nPrefix: "help.inventory.kardexOverview",
    title: "Kardex",
    short: "Consulta los movimientos de inventario de compras, ventas, ajustes, transferencias y saldos iniciales.",
    long: "Cada movimiento muestra su documento de origen, cantidad en unidad base, costo y saldo resultante por producto y bodega. El Kardex es de solo lectura: los movimientos no se editan ni se eliminan; una corrección se registra con un nuevo documento, como un ajuste o una anulación.",
  },
  [HELP_KEYS.INVENTORY_PENDING_COSTS_OVERVIEW]: {
    i18nPrefix: "help.inventory.pendingCostsOverview",
    title: "Ventas con costo pendiente",
    short: "Lista las ventas de productos que se registraron cuando la bodega aún no tenía un costo válido.",
    long: "Estas ventas se regularizan automáticamente cuando el producto recibe un costo válido en esa bodega: registre la compra, un ajuste positivo con costo o la carga inicial del producto. No se requiere contabilizar manualmente. Mientras exista un costo pendiente, el cierre del período contable lo informa como motivo de bloqueo.",
  },
  [HELP_KEYS.INVENTORY_WAREHOUSES_OVERVIEW]: {
    i18nPrefix: "help.inventory.warehousesOverview",
    title: "Bodegas",
    short: "Administra las bodegas de cada sucursal de la empresa.",
    long: "Cada bodega pertenece a una sucursal y recibe un código automático. Las bodegas se deshabilitan y habilitan sin eliminarse. Una bodega solo cambia de sucursal si no es la principal y no tiene existencias, movimientos, documentos ni configuraciones que la usen; para trasladar existencias use Transferencias entre bodegas.",
  },
  [HELP_KEYS.PRICING_PRICE_LISTS_OVERVIEW]: {
    i18nPrefix: "help.pricing.priceListsOverview",
    title: "Listas de precios",
    short: "Define listas de precios de la empresa a partir del precio de venta base de cada producto.",
    long: "Cada lista tiene vigencia y una regla general (descuento o recargo porcentual, precio fijo o ajuste fijo) que se aplica a sus productos; una excepción define un precio distinto para un producto concreto. Al vender, el precio del cliente se resuelve con la lista asignada o, si no tiene, con la predeterminada de la empresa. Solo una lista es la predeterminada. Las listas y excepciones se desactivan sin eliminarse; al reactivar una excepción se aplica el valor que tenía guardado.",
  },
  [HELP_KEYS.MASTERDATA_CUSTOMERS_OVERVIEW]: {
    i18nPrefix: "help.masterData.customersOverview",
    title: "Clientes",
    short: "Registra y administra las personas o empresas que se usan en ventas.",
    long: "Un cliente es un tercero con el rol Cliente: la identificación es única y el mismo tercero puede ser también proveedor. Los datos del tercero, sus ubicaciones y contactos se comparten entre las empresas; la condición de pago habitual se guarda para la empresa activa. Los terceros no se eliminan: se desactivan y pueden activarse de nuevo.",
  },
  [HELP_KEYS.MASTERDATA_SUPPLIERS_OVERVIEW]: {
    i18nPrefix: "help.masterData.suppliersOverview",
    title: "Proveedores",
    short: "Administra los proveedores que se usan en compras, gastos, pagos y retenciones.",
    long: "Un proveedor es un tercero con el rol Proveedor y su configuración: sustento tributario, medio de pago y condiciones por defecto, exención de retención y obligación de llevar contabilidad, que los documentos usan al aplicar las reglas de retención. «Agregar también como cliente» asigna el rol Cliente al mismo tercero. Desactivar no elimina el registro y puede revertirse.",
  },
  [HELP_KEYS.FINANCE_RECEIVABLES_OVERVIEW]: {
    i18nPrefix: "help.finance.receivablesOverview",
    title: "Cuentas por cobrar",
    short: "Consulta las facturas de venta a crédito y los saldos iniciales pendientes de cobro.",
    long: "Una cuenta por cobrar nace al autorizar una factura a crédito con saldo pendiente o desde la carga inicial. Su estado es Anulada, Pagada, Vencida (venció la primera cuota sin saldar), Parcial o Pendiente. Desde «Acciones» registre un cobro, consulte o anule cobros, y aplique anticipos del cliente. Una cuenta anulada tiene saldo cero, pero no figura como pagada.",
  },
  [HELP_KEYS.FINANCE_COLLECTION_FORM]: {
    i18nPrefix: "help.finance.collectionForm",
    title: "Registro de cobro",
    short: "Registra el cobro de una cuenta por cobrar del cliente.",
    long: "Indique el monto, la forma de pago, la cuenta bancaria o caja de destino (no ambas) y la referencia; puede aplicarlo a una cuota o dejar que se reparta por orden de vencimiento. El monto no puede superar el saldo pendiente. El cobro se confirma al aceptar, reduce el saldo y genera su contabilización; no registra un movimiento de caja ni de banco.",
  },
  [HELP_KEYS.FINANCE_COLLECTION_REVERSAL]: {
    i18nPrefix: "help.finance.collectionReversal",
    title: "Consultar / anular cobro",
    short: "Consulta los cobros de la cuenta y anula uno registrado por error.",
    long: "La anulación es una corrección documental, no una devolución de dinero: se anula el cobro completo, incluidas sus aplicaciones a otras cuentas, se restituye el saldo y se revierte su contabilización. Exige un motivo y no puede deshacerse; después puede registrarse el cobro correcto. Se bloquea si el cobro tiene movimientos de caja relacionados o si una operación posterior lo impide.",
  },
  [HELP_KEYS.PAYABLES_OVERVIEW]: {
    i18nPrefix: "help.payables.overview",
    title: "Cuentas por pagar",
    short: "Consulta la deuda vigente con proveedores generada por compras, gastos y saldos iniciales.",
    long: "Cada cuenta muestra sus cuotas, vencimientos, origen y saldo pendiente, que descuenta pagos, retenciones y créditos aplicados. Filtre por proveedor, origen, estado y vencimiento. Una cuenta anulada conserva sus importes originales y tiene saldo cero, pero no figura como pagada. Los pagos se registran en Pagos a proveedores.",
  },
  [HELP_KEYS.SUPPLIER_PAYMENTS_OVERVIEW]: {
    i18nPrefix: "help.supplierPayments.overview",
    title: "Pagos a proveedores",
    short: "Lista los pagos confirmados a proveedores contra sus cuentas por pagar.",
    long: "Un pago se confirma al registrarlo: no tiene borrador ni edición posterior. Para corregir un pago erróneo se reversa una sola vez, con motivo; la reversa restituye las cuotas y su contabilización, no devuelve dinero. Si el pago generó saldo a favor, solo se reversa mientras ese saldo siga íntegro.",
  },
  [HELP_KEYS.SUPPLIER_PAYMENT_FORM]: {
    i18nPrefix: "help.supplierPayments.form",
    title: "Registrar pago a proveedor",
    short: "Paga una o varias cuotas de un mismo proveedor con uno o más medios de pago.",
    long: "Elija el proveedor, las cuotas y los medios: el efectivo sale de una caja con turno abierto bajo su control y sin superar su efectivo disponible; los demás medios requieren cuenta bancaria. La suma de los medios debe igualar el total. Si lo aplicado es menor que el total, debe confirmar el remanente, que queda como saldo a favor del proveedor. Al aceptar el modal el pago queda confirmado y genera su contabilización; si algo falla no se registra nada.",
  },
  [HELP_KEYS.CUSTOMER_ADVANCES_OVERVIEW]: {
    i18nPrefix: "help.finance.customerAdvancesOverview",
    title: "Anticipos de clientes",
    short: "Registra y consulta el dinero recibido de clientes antes de facturar y los créditos por devoluciones de venta.",
    long: "Un anticipo registrado se confirma al guardarlo, con su medio de pago y una caja o cuenta bancaria de destino. El saldo utilizable es el que puede aplicarse a cuentas por cobrar o devolverse; el de una devolución de venta solo se habilita cuando su nota de crédito electrónica está autorizada. Desde el detalle se aplica, se devuelve dinero o se reversan operaciones; cada reversa exige motivo y conserva el historial.",
  },
  [HELP_KEYS.SUPPLIER_CREDITS_OVERVIEW]: {
    i18nPrefix: "help.finance.supplierCreditsOverview",
    title: "Saldos a favor de proveedores",
    short: "Consulta el dinero que los proveedores mantienen a favor de la empresa y su historial.",
    long: "Un saldo a favor nace del remanente no aplicado de un pago o de una devolución de compra autorizada. Puede aplicarse a una cuenta por pagar del mismo proveedor, sin nuevo dinero, o reembolsarse cuando el proveedor devuelve el dinero a una caja o cuenta bancaria. Aplicaciones y reembolsos se reversan con un movimiento compensatorio; el historial no se edita ni se elimina.",
  },
  [HELP_KEYS.CAJA_SESSION_OVERVIEW]: {
    i18nPrefix: "help.caja.sessionOverview",
    title: "Turno de caja",
    short: "Abre, opera y cierra el turno de efectivo de una caja registradora.",
    long: "Cada usuario tiene como máximo un turno abierto por empresa y solo quien lo abrió lo opera y lo cierra. Durante el turno puede registrar movimientos manuales con su motivo y depósitos bancarios; ninguna salida de efectivo puede superar el efectivo esperado. Al cerrar se hace el arqueo por denominaciones y se calcula la diferencia con el efectivo esperado; según la configuración, una diferencia puede impedir el cierre o exigir notas. Un turno cerrado no se reabre.",
  },
  [HELP_KEYS.CAJA_FUNDING_REQUESTS_OVERVIEW]: {
    i18nPrefix: "help.caja.fundingRequestsOverview",
    title: "Solicitudes de efectivo",
    short: "Solicita a la caja de otro usuario de la sucursal el efectivo para un pago a proveedor.",
    long: "La solicitud no reserva efectivo ni paga. El cajero que opera esa caja la atiende, con lo que se registra el pago y su movimiento de caja, o la rechaza con motivo. Quien la creó puede cancelarla con motivo, y al cerrar el turno las pendientes se cancelan automáticamente.",
  },
  [HELP_KEYS.BANK_ACCOUNTS_OVERVIEW]: {
    i18nPrefix: "help.caja.bankAccountsOverview",
    title: "Cuentas bancarias",
    short: "Registra las cuentas bancarias de la empresa que se usan como destino en cobros, pagos y depósitos.",
    long: "Cada cuenta requiere un banco activo y una cuenta contable de la empresa activa que admita movimiento. Después de crearla solo cambian su nombre visible y su cuenta contable; banco, tipo y número no se modifican. Se deshabilita sin eliminarse. Esta pantalla no mueve dinero ni realiza conciliación bancaria.",
  },
  [HELP_KEYS.ACCOUNTING_CHART_OVERVIEW]: {
    i18nPrefix: "help.accounting.chartOverview",
    title: "Plan de cuentas",
    short: "Cuentas contables de la empresa con su clasificación, jerarquía y estado.",
    long: "Solo las cuentas que permiten movimiento reciben asientos; una cuenta con subcuentas no lo permite. No se crean subcuentas bajo una cuenta con movimiento ni con asientos publicados. Una cuenta no se desactiva ni pierde el movimiento mientras la usen reglas contables activas, formas de pago, cajas, bancos u otras configuraciones, ni mientras tenga subcuentas activas. Las cuentas no se eliminan.",
  },
  [HELP_KEYS.ACCOUNTING_JOURNAL_OVERVIEW]: {
    i18nPrefix: "help.accounting.journalOverview",
    title: "Asientos contables",
    short: "Consulta los asientos registrados por ventas, compras, finanzas y asientos manuales.",
    long: "Un asiento contabilizado es inmutable: se corrige con un asiento reverso que lo referencia. Los asientos manuales nacen en borrador, sin efecto contable, y pueden publicarse o descartarse; un borrador descartado se conserva en el historial. Con permiso, «Nuevo asiento manual» abre el editor.",
  },
  [HELP_KEYS.ACCOUNTING_MANUAL_JOURNAL_FORM]: {
    i18nPrefix: "help.accounting.manualJournalForm",
    title: "Asiento manual",
    short: "Registra un asiento con fecha, concepto y líneas de Debe y Haber en cuentas explícitas.",
    long: "Un borrador puede guardarse incompleto o descuadrado. Para publicarlo debe estar cuadrado, la fecha no puede ser futura, la contabilidad debe estar habilitada y el período abierto; las cuentas deben estar activas y permitir movimiento, y una cuenta no puede estar en el Debe y en el Haber a la vez. Al publicar recibe su número definitivo y sus montos quedan inmutables. Un asiento manual no modifica inventario, cuentas por cobrar o pagar, caja ni documentos SRI.",
  },
  [HELP_KEYS.ACCOUNTING_PERIODS_OVERVIEW]: {
    i18nPrefix: "help.accounting.periodsOverview",
    title: "Períodos contables",
    short: "Ejercicios y períodos de la empresa: creación contigua, revisión de cierre, cierre y bloqueo.",
    long: "Desde 2027 el ejercicio se divide en 12 meses; «generar ejercicio» crea los meses que faltan del año siguiente y no hay generación automática. Los períodos no se solapan ni dejan huecos, y no se editan ni se eliminan. Un período solo se cierra cuando terminó y la revisión no muestra pendientes; cada motivo lleva a su pantalla. Cerrar impide registrar en el período y bloquear es definitivo; no existe reapertura.",
  },
  [HELP_KEYS.ACCOUNTING_OPERATIONAL_MODE_OVERVIEW]: {
    i18nPrefix: "help.accounting.operationalModeOverview",
    title: "Modo contable",
    short: "Define desde qué fecha los documentos de la empresa generan contabilización.",
    long: "Cada vigencia registra un modo, su fecha de inicio y un motivo; una nueva cierra la anterior el día previo y el historial se conserva. Los documentos con fecha anterior a la vigencia no se contabilizan: activar no contabiliza la historia. Si existe fecha de apertura de la carga inicial, la vigencia debe empezar en esa fecha o antes. Mientras la empresa no elija su modo no se pueden confirmar compras, gastos ni retenciones. La obligación de llevar contabilidad se define en los datos fiscales de la empresa.",
  },
  [HELP_KEYS.ACCOUNTING_POSTINGS_OVERVIEW]: {
    i18nPrefix: "help.accounting.postingsOverview",
    title: "Asientos automáticos",
    short: "Obligaciones contables generadas por los documentos, con su estado e historial de intentos.",
    long: "Pendiente significa que aún no tiene asiento; Fallida, que un intento no pudo generarlo y muestra el error; Contabilizada, que su asiento ya existe; Cancelada, que su efecto se extinguió antes de publicarse. Corrija la causa, por ejemplo la cuenta o la regla contable, y use «Reprocesar» sobre las pendientes o fallidas. Reprocesar no duplica asientos ya generados.",
  },
  [HELP_KEYS.SETTINGS_COMPANY_OVERVIEW]: {
    i18nPrefix: "help.settings.companyOverview",
    title: "Datos de la empresa",
    short: "Perfil, marca, datos fiscales y parámetros de operación, documentos, precisión, ventas y preparación operativa de la empresa.",
    long: "Cada pestaña agrupa un área y solo aparecen las que su perfil permite consultar. Los datos fiscales se usan en los comprobantes y en las reglas tributarias; sus campos tienen ayuda propia. Revise «Preparación operativa» para ver qué falta configurar antes de operar.",
  },
  [HELP_KEYS.SETTINGS_ELECTRONIC_INVOICING_OVERVIEW]: {
    i18nPrefix: "help.settings.electronicInvoicingOverview",
    title: "Facturación electrónica",
    short: "Configuración SRI de la empresa para emitir comprobantes electrónicos.",
    long: "Elija el ambiente: Pruebas no genera comprobantes válidos y Producción emite comprobantes con validez tributaria. Indique la URL del webservice del SRI y guarde antes de cargar el certificado digital (.p12) con su contraseña, que se almacena cifrada y nunca se muestra; si deja la contraseña vacía se conserva la actual. Actualizar la configuración no reinicia los secuenciales.",
  },
  [HELP_KEYS.SETTINGS_OPERATIONAL_PREFERENCES_OVERVIEW]: {
    i18nPrefix: "help.settings.operationalPreferencesOverview",
    title: "Parámetros generales",
    short: "Comportamiento configurable por empresa de ventas, caja, compras, cuentas por pagar, inventario, impresión, documentos electrónicos y notificaciones.",
    long: "Cada pestaña agrupa los parámetros de un área. «Guardar cambios» aplica la preferencia a la empresa activa y las operaciones posteriores la consideran; el servidor vuelve a validarla en cada operación.",
  },
  [HELP_KEYS.SETTINGS_DOCUMENT_SEQUENCES_OVERVIEW]: {
    i18nPrefix: "help.settings.documentSequencesOverview",
    title: "Numeración de documentos",
    short: "Secuencias documentales por punto de emisión y tipo de comprobante.",
    long: "Seleccione un punto de emisión para ver sus secuencias. El primer secuencial se configura mientras la secuencia no se haya usado; después queda bloqueada. En un punto de emisión físico puede registrar la autorización de impresión del SRI con su rango y vigencia; registrarla no habilita por sí sola la factura física, que también debe permitir el régimen tributario de la empresa.",
  },
  [HELP_KEYS.SETTINGS_ESTABLISHMENTS_OVERVIEW]: {
    i18nPrefix: "help.settings.establishmentsOverview",
    title: "Establecimientos",
    short: "Códigos de establecimiento registrados ante el SRI, únicos por empresa.",
    long: "El código tiene de 1 a 3 dígitos, se completa con ceros a la izquierda y no se modifica después de crearlo; nombre, dirección y teléfono son editables. Puede vincularse a una sucursal activa. Un establecimiento se desactiva sin eliminarse y no puede desactivarse mientras tenga puntos de emisión activos.",
  },
  [HELP_KEYS.SETTINGS_EMISSION_POINTS_OVERVIEW]: {
    i18nPrefix: "help.settings.emissionPointsOverview",
    title: "Puntos de emisión",
    short: "Puntos de emisión de cada establecimiento, con su tipo de emisión.",
    long: "El código tiene de 1 a 3 dígitos, es único por establecimiento y no se modifica después de crearlo. Cambiar el tipo de emisión afecta solo a las ventas nuevas. Un punto puede ser el predeterminado de su establecimiento y se desactiva sin eliminarse. Sus secuencias se configuran en Numeración de documentos.",
  },
  [HELP_KEYS.ACCESS_USERS_OVERVIEW]: {
    i18nPrefix: "help.access.usersOverview",
    title: "Usuarios empresariales",
    short: "Administra el acceso, rol, perfil y sucursales autorizadas de los usuarios de la empresa.",
    long: "El Administrador de empresa tiene acceso total por su función; un Usuario operativo accede según su perfil y debe tener uno asignado. Las sucursales autorizadas limitan dónde puede operar. «Revocar» retira el acceso del usuario a esta empresa sin eliminar su cuenta y puede reactivarse. Una contraseña temporal obliga a cambiarla en el próximo inicio de sesión y cierra las sesiones activas.",
  },
  [HELP_KEYS.ACCESS_PROFILES_OVERVIEW]: {
    i18nPrefix: "help.access.profilesOverview",
    title: "Perfiles",
    short: "Perfiles funcionales de la empresa que agrupan permisos por módulo.",
    long: "Cada empresa tiene sus propios perfiles. Un perfil desactivado no concede permisos a los usuarios que lo tienen asignado; se puede activar de nuevo. «Gestionar permisos» abre la asignación de permisos del perfil.",
  },
  [HELP_KEYS.ACCESS_PERMISSIONS_ASSIGNMENT_OVERVIEW]: {
    i18nPrefix: "help.access.permissionsAssignmentOverview",
    title: "Asignación de permisos",
    short: "Activa o desactiva los permisos de un perfil por módulo, pantalla y acción.",
    long: "Seleccione un perfil. «Acceso» permite ver una pantalla y «Acción» permite ejecutar una operación en ella. Use la búsqueda y las acciones rápidas para marcar o desmarcar grupos; marcar todo pide confirmación. «Guardar permisos» muestra las diferencias con lo guardado y aplica los cambios a todos los usuarios con ese perfil.",
  },
  [HELP_KEYS.BRANCHES_OVERVIEW]: {
    i18nPrefix: "help.branches.overview",
    title: "Sucursales",
    short: "Sucursales organizativas de la empresa, con sus encargados y parámetros operativos.",
    long: "Una sucursal no es un dato fiscal: los códigos del SRI se configuran en Establecimientos. Requiere nombre, dirección y ubicación, y recibe un código interno automático. Solo una sucursal es la principal. Las sucursales se desactivan y reactivan sin eliminarse; crear o reactivar una respeta el límite de sucursales contratado.",
  },
  [HELP_KEYS.EMPLOYEES_OVERVIEW]: {
    i18nPrefix: "help.employees.overview",
    title: "Empleados",
    short: "Fichas laborales de la empresa activa, con su período laboral, sucursales y usuario vinculado.",
    long: "Al dar de alta se crea la ficha y su primer período laboral. La baja cierra el período y las asignaciones a sucursales vigentes, pero no revoca el acceso al ERP: hágalo en Usuarios. La reincorporación abre un nuevo período posterior al anterior. Los períodos registrados no se editan ni se eliminan.",
  },
  [HELP_KEYS.INITIAL_LOAD_OVERVIEW]: {
    i18nPrefix: "help.initialLoad.overview",
    title: "Carga inicial",
    short: "Importa datos maestros y saldos iniciales para empezar a operar una empresa nueva.",
    long: "Importe productos, clientes y proveedores, y los saldos de inventario, cuentas por cobrar y cuentas por pagar a la fecha de apertura. Los saldos se registran como saldos iniciales, nunca como compras o ventas históricas. El cierre de la carga inicial es definitivo: después no se cargan ni contabilizan saldos ni cambia la fecha de apertura; los catálogos siguen disponibles.",
  },
  [HELP_KEYS.INITIAL_LOAD_IMPORT_WIZARD]: {
    i18nPrefix: "help.initialLoad.importWizard",
    title: "Importación de carga inicial",
    short: "Sube, valida, revisa y confirma una plantilla Excel del tipo de dato elegido.",
    long: "Descargue la plantilla, complétela y súbala (.xlsx de hasta 10 MB). Validar aplica las mismas reglas que la confirmación y la vista previa muestra las observaciones por fila, sin cambiar datos. Confirmar procesa el lote completo en una sola operación, todo o nada.",
  },
};
