# Manual de Usuario — ERP ZH Technologies

Manual para usuarios empresariales: explica cómo realizar las operaciones disponibles en el ERP.
Cada proceso indica su finalidad, ubicación en el menú, requisitos previos, instrucciones, resultado y
restricciones aplicables. El comportamiento funcional se rige por las
[SSOT funcionales](../functional/README.md), enlazadas al final de cada capítulo; este manual no las
sustituye. Índice: [capítulos](./README.md). Tareas de configuración, permisos y preparación operativa:
[manual de administración](../operations/administration-guide.md).

**Producción NO-GO**, según [STATUS](../../STATUS.md#requisitos-previos-a-producción).
Capacitación y ensayos no autorizan operar en producción ni cambiar el ambiente SRI.
ERP FIRST: el ERP Standalone funciona independientemente de Platform.

Solo se describen capacidades implementadas ([FEATURES](../../FEATURES.md)). Pedidos de venta cubre el
pedido y su facturación completa; Empleados cubre la ficha laboral, sin nómina ni agenda; **Spa no está
implementado**.

Las instrucciones describen acciones, sin atribuir nombres a botones que las fuentes no
documentan. El menú y las acciones visibles dependen de los permisos y del estado del registro.
Si falta acceso, solicitar asistencia al administrador; no usar la cuenta de otra persona.

---

# 1. Conceptos base del ERP

## 1.0 Comprender el contexto y los documentos

- **Finalidad:** distinguir qué empresa opera, qué documento registra y qué efecto produce.
- **Ubicación en el menú:** conceptos comunes a todos los módulos; Inicio se accede desde
  la cabecera. No existe una pantalla adicional para estos conceptos.
- **Requisitos previos:** cuenta autorizada y conocimiento de la empresa y sucursal de trabajo.
- **Instrucciones:** identifique la empresa y sucursal; distinga un maestro (cliente o ítem)
  de un documento (factura, compra o cobro); revise el estado antes de editar o confirmar;
  después compruebe por separado el resultado comercial, contable y electrónico que corresponda.
- **Resultado:** saber dónde consultar cada efecto sin confundirlo con los demás.
- **Advertencias y restricciones:** una venta «Confirmada» no significa «Autorizada por SRI»;
  un borrador no equivale a una operación completada y una contabilización pendiente no es un
  asiento publicado. Las reglas y límites pertenecen a las [SSOT funcionales](../functional/README.md).

## 1.1 Ítem, unidad base, presentación y código proveedor

- **Ítem:** el producto real.
- **Unidad base:** la unidad en la que se controla el inventario.
- **Presentación:** la forma en que se compra o vende.
- **Código proveedor:** el código con el que el proveedor identifica el producto en su XML.

Regla principal: crear un solo ítem por producto real, configurar sus presentaciones dentro del
ítem y asociar cada código del proveedor con la presentación correcta. No crear un ítem diferente
por cada presentación.

| Ejemplo | Por unidad | Por peso |
|---|---|---|
| Ítem | FANTA HARMONY NRJ 1350 PET | ARROZ FLOR |
| Unidad base | UNIDAD | LIBRA |
| Presentaciones | UNIDAD X1 · PACA X12 | LIBRA X1 · PESADA X5 · ARROBA X25 · QUINTAL X100 |
| Código proveedor | 3172 → PACA X12 | — |
| Resultado | 2 PACA X12 = 24 UNIDADES | 2 QUINTALES = 200 LIBRAS |

---

# 2. Inicio de sesión, navegación, empresa y sucursal activa

## 2.1 Ingresar y elegir el contexto de trabajo

- **Finalidad:** operar con la identidad, empresa y sucursal correctas.
- **Ubicación en el menú:** acceso inicial en `/login`; selección de empresa cuando el
  sistema la solicita y selector de sucursal de la sesión. Los módulos se abren desde el menú;
  Inicio se encuentra en la cabecera.
- **Requisitos previos:** usuario habilitado y acceso a la empresa y sucursal requeridas.
- **Instrucciones:** ingrese con sus credenciales; complete el cambio de contraseña si se
  solicita; elija empresa si tiene varias; seleccione una sucursal autorizada cuando corresponda;
  compruebe el contexto antes de entrar al módulo. Al cambiar de empresa, revise nuevamente la
  sucursal y los datos disponibles.
- **Resultado:** sesión preparada y menú correspondiente al acceso del usuario.
- **Advertencias y restricciones:** una sucursal laboral de Empleados no concede acceso al ERP.
  Una pantalla ausente puede deberse a permisos; cambiar de URL no los sustituye. Ante problemas
  de acceso, contacte al administrador sin compartir contraseñas.

Fuentes: [Identidad](../security/identity.md), [Seguridad](../security/security.md) y
[Mapa de menú](../navigation/menu-map.md).

# 3. Clientes, cuentas por cobrar y anticipos

## 3.1 Registrar o actualizar un cliente

- **Finalidad:** disponer de un cliente identificable y de su configuración comercial.
- **Ubicación en el menú:** Clientes → Gestión de clientes → Clientes.
- **Requisitos previos:** acceso al módulo y datos de identificación y contacto del cliente.
- **Instrucciones:** busque primero al cliente; abra su ficha si existe o inicie el alta;
  complete los datos que pide el formulario; revise la configuración de venta de la empresa,
  incluida la condición de pago; guarde y vuelva a consultar la ficha.
- **Resultado:** cliente disponible para seleccionar en ventas y consultas de cartera.
- **Advertencias y restricciones:** evite duplicar al mismo socio; la configuración de cliente
  corresponde al contexto de cliente, aunque la persona también sea proveedor.

## 3.2 Consultar una deuda y registrar su cobro

- **Finalidad:** revisar vencimientos y registrar dinero recibido por una cuenta por cobrar.
- **Ubicación en el menú:** Clientes → Cuentas por cobrar → Cuentas por cobrar.
- **Requisitos previos:** empresa y sucursal activas, deuda vigente y acceso a la acción de cobro.
- **Instrucciones:** localice al cliente y documento; revise saldo y cuotas; registre importe,
  medio de pago, destino y referencia cuando correspondan; indique una cuota si desea aplicarlo
  específicamente a ella; confirme y consulte el saldo resultante.
- **Resultado:** cobro registrado y saldo actualizado en la cuenta y sus cuotas.
- **Advertencias y restricciones:** no se cobra más que el saldo admitido. Sin cuota específica,
  la aplicación sigue los vencimientos. El formulario trabaja con una cuenta por cobrar por cobro;
  no ofrece cobro conjunto de varias facturas. Un destino de caja o banco en este cobro no equivale
  a un movimiento operativo de turno o a una transferencia bancaria ejecutada.

## 3.3 Corregir un cobro registrado por error

- **Finalidad:** anular documentalmente un cobro incorrecto.
- **Ubicación en el menú:** Clientes → Cuentas por cobrar → Cuentas por cobrar;
  acción «Consultar / anular cobro».
- **Requisitos previos:** acceso específico a la anulación y cobro elegible sin operaciones que la bloqueen.
- **Instrucciones:** abra la cuenta; consulte sus cobros; seleccione el incorrecto; revise el
  importe total y las aplicaciones; indique el motivo y confirme; consulte el saldo antes de
  registrar, si corresponde, un nuevo cobro correcto.
- **Resultado:** cobro original conservado como revertido y deuda restituida según sus aplicaciones.
- **Advertencias y restricciones:** no devuelve dinero. Se anula el cobro completo, no una parte;
  las referencias operativas o movimientos posteriores pueden impedirlo. Las aplicaciones de
  anticipos se corrigen desde Anticipos, no mediante esta acción.

## 3.4 Registrar, aplicar o devolver un anticipo de cliente

- **Finalidad:** registrar fondos recibidos antes de aplicarlos a una deuda y controlar su saldo.
- **Ubicación en el menú:** Clientes → Cuentas por cobrar → Anticipos de clientes;
  también «Anticipos» desde una cuenta por cobrar.
- **Requisitos previos:** cliente activo, permisos para la operación, modo contable decidido y
  fechas admitidas. El ingreso admite efectivo con turno propio abierto o transferencia a una
  cuenta bancaria activa de la empresa.
- **Instrucciones:** registre cliente, fecha, importe, medio, destino y referencias; confirme
  y consulte el detalle. Para aplicar, seleccione deudas del mismo cliente e importes dentro del
  saldo y confirme. Para devolver disponible, use la operación de devolución del detalle con
  importe, fecha, medio, destino, motivo y referencia; revise el historial después de confirmar.
- **Resultado:** anticipo con saldo e historial; una aplicación reduce la deuda y el
  disponible; una devolución registra la salida del disponible.
- **Advertencias y restricciones:** aplicar no recibe
  dinero nuevo. Una transferencia registrada no se ejecuta en el banco. Las reversas del detalle
  actúan sobre sus operaciones originales y tienen requisitos propios; la anulación administrativa
  no es una devolución de dinero. No confunda devolver un anticipo con devolver un cobro.

Fuentes: [Clientes y proveedores](../functional/business-partners.md), [CxC](../functional/receivables.md),
[Anticipos de clientes](../functional/customer-advances.md) y [administración](../operations/administration-guide.md).

# 4. Proveedores, cuentas por pagar, pagos y saldos a favor

## 4.1 Mantener la ficha de un proveedor

- **Finalidad:** preparar al proveedor para compras, gastos y pagos.
- **Ubicación en el menú:** Proveedores → Gestión de proveedores → Proveedores.
- **Requisitos previos:** identificación y datos del proveedor; acceso a su ficha y configuración.
- **Instrucciones:** busque antes de crear; registre o actualice los datos admitidos; revise
  condición de pago y configuración fiscal de la empresa; cuando se utilice, revise las
  subcategorías de gasto permitidas; guarde y consulte nuevamente.
- **Resultado:** proveedor disponible con la configuración que requieren sus documentos.
- **Advertencias y restricciones:** un proveedor inactivo puede aparecer en históricos, pero
  no queda habilitado para nuevas compras o gastos por el hecho de poder consultarlo.

## 4.2 Consultar deuda y registrar un pago a proveedor

- **Finalidad:** conocer lo pendiente y registrar su pago.
- **Ubicación en el menú:** Proveedores → Cuentas por pagar → Cuentas por pagar y Pagos a proveedores.
- **Requisitos previos:** proveedor y deuda identificados, permisos y medio de pago; para salidas
  de efectivo, turno habilitado y fondos suficientes.
- **Instrucciones:** consulte documentos y cuotas pendientes; abra el registro de pago;
  seleccione proveedor y deudas que atenderá; complete importes, medios y referencias; revise
  aplicado y remanente antes de confirmar; consulte el pago y el saldo actualizado.
- **Resultado:** pago registrado y deuda reducida por el importe aplicado.
- **Advertencias y restricciones:** no trate una cuenta anulada como deuda pendiente. Un excedente
  exige confirmación explícita para convertirse en saldo a favor; un pago sin deuda depende de
  la política de la empresa. Registrar un pago no ejecuta una orden de transferencia en el banco.

## 4.3 Aplicar o reembolsar un saldo a favor de proveedor

- **Finalidad:** utilizar un crédito disponible o registrar su recuperación.
- **Ubicación en el menú:** Proveedores → Cuentas por pagar → Saldos a favor de proveedores.
- **Requisitos previos:** saldo vigente del proveedor y acceso a las acciones habilitadas en su detalle.
- **Instrucciones:** localice el saldo; revise su origen y movimientos; elija la aplicación
  a una cuenta por pagar o el reembolso, según corresponda; complete los datos solicitados;
  revise el importe y confirme; compruebe saldo e historial.
- **Resultado:** aplicación o reembolso registrado y disponible actualizado.
- **Advertencias y restricciones:** un crédito puede proceder de una devolución o del remanente
  de un pago. No lo registre otra vez como pago nuevo. La reversa de un pago con anticipo exige
  que este siga íntegro; no se eliminan movimientos para liberar un saldo ya utilizado.

Fuentes: [Clientes y proveedores](../functional/business-partners.md), [CxP](../functional/payables.md),
[Compras](../functional/purchases.md), [Gastos](../functional/expenses.md) y [Accounting](../functional/accounting.md).

# 5. Empleados y catálogos laborales

## 5.1 Mantener los catálogos y la ficha laboral

- **Finalidad:** registrar la relación laboral de una persona con la empresa.
- **Ubicación en el menú:** Empleados → Gestión de empleados → Catálogos laborales y Empleados.
- **Requisitos previos:** acceso al módulo; persona activa con rol Empleado y catálogos que se asignarán.
- **Instrucciones:** revise cargos, profesiones y especialidades; cree o mantenga sus valores
  cuando esté autorizado; en Empleados seleccione a la persona y la fecha de inicio; complete
  los datos laborales opcionales; guarde y consulte la ficha. Si falta la persona, use el alta
  ofrecida por el sistema con los permisos correspondientes.
- **Resultado:** ficha con período laboral y clasificaciones consultables.
- **Advertencias y restricciones:** un catálogo inactivo conserva asignaciones históricas, pero
  no admite nuevas. El módulo no incluye nómina, salarios, comisiones, agenda ni horarios.

## 5.2 Registrar baja, reincorporación, sucursales o vínculo de usuario

- **Finalidad:** mantener el ciclo laboral y sus relaciones sin confundirlas con el acceso al ERP.
- **Ubicación en el menú:** Empleados → Gestión de empleados → Empleados → ficha;
  secciones General, Sucursales y Acceso ERP.
- **Requisitos previos:** ficha existente, fechas compatibles y permisos para cada acción.
- **Instrucciones:** consulte períodos y asignaciones; para baja o reincorporación indique
  la fecha y los datos solicitados; para sucursales registre o cierre la asignación con su
  rango de fechas; para vínculo ERP seleccione un usuario elegible o desvincule el actual;
  confirme la acción y revise el resultado.
- **Resultado:** historial laboral y relaciones actualizados sin borrar períodos anteriores.
- **Advertencias y restricciones:** una baja no revoca el acceso ERP y reincorporar no restaura
  asignaciones de sucursal. Las asignaciones futuras incompatibles pueden bloquear la baja;
  solicite revisión al administrador. Vincular un usuario no crea su cuenta ni concede permisos.

Fuente: [Empleados](../functional/employees.md); acceso empresarial en
[administración](../operations/administration-guide.md).

# 6. Productos, servicios, presentaciones, códigos y precios

Los ejemplos de unidades, presentaciones y códigos de proveedor del capítulo 1 se conservan
como referencia para los procesos siguientes.

## 6.1 Crear o actualizar el catálogo

- **Finalidad:** disponer de productos y servicios correctamente identificados.
- **Ubicación en el menú:** Productos y servicios → Catálogo de productos → Productos;
  los demás catálogos del mismo grupo administran tipos, categorías, marcas y atributos.
- **Requisitos previos:** permisos y catálogos activos; conocer naturaleza, unidad base,
  identificación e impuestos aplicables.
- **Instrucciones:** busque el ítem; para uno nuevo elija producto o servicio; complete SKU,
  nombre comercial, descripción, tipo, unidad base, marca, categoría, códigos e IVA de compra
  y venta; revise las validaciones; guarde y vuelva a abrir para comprobar los datos.
- **Resultado:** ítem disponible en la empresa para los usos configurados.
- **Advertencias y restricciones:** la naturaleza no se cambia después del alta. Un servicio no
  genera existencias ni Kardex. No duplique un ítem para resolver un código ya ocupado; revise
  el registro propietario que informa el sistema. Lotes y series no tienen operación implementada.

## 6.2 Mantener presentaciones, códigos y precios

- **Finalidad:** comprar y vender el mismo producto con equivalencias y precios comprensibles.
- **Ubicación en el menú:** Productos y servicios → Catálogo de productos → Productos →
  ficha; para listas, Productos y servicios → Precios → Listas de Precios.
- **Requisitos previos:** ítem existente; unidad base, equivalencias y códigos del proveedor verificados.
- **Instrucciones:** revise la presentación base; añada las presentaciones con su unidad y
  equivalencia; asocie los códigos de proveedor y barcodes a la presentación correcta; revise
  precio base y configuración de listas; guarde y compruebe la equivalencia y precio mostrados.
- **Resultado:** presentaciones y códigos resuelven el ítem correcto, con cantidades
  expresadas respecto de su unidad base y precio disponible para la operación.
- **Advertencias y restricciones:** un código corto del proveedor no es necesariamente un
  código de barras comercial. Una presentación usada puede impedir cambiar su equivalencia:
  cree otra cuando corresponda. No fuerce redondeos si el sistema informa un precio final no
  representable. El precio sugerido no sustituye revisar el precio de la transacción.

Fuentes: [Ítems](../functional/items.md) y [Compras](../functional/purchases.md).

# 7. Inventario, bodegas, Kardex, ajustes y transferencias

## 7.1 Consultar existencias y Kardex

- **Finalidad:** conocer cantidades y movimientos que explican el inventario.
- **Ubicación en el menú:** Inventario → Inventario → Kardex; Inventario → Reportes →
  Reporte de Inventario. Bodegas se encuentra en Inventario → Inventario → Bodegas.
- **Requisitos previos:** empresa y sucursal correctas, acceso de consulta y producto o bodega identificados.
- **Instrucciones:** seleccione producto, bodega y rango que permita la consulta; revise
  entradas, salidas, unidad base y documento de origen; contraste con el reporte de inventario
  para el alcance elegido; investigue diferencias desde los documentos, sin editar el Kardex.
- **Resultado:** existencias y trazabilidad de los movimientos registrados.
- **Advertencias y restricciones:** cambiar de bodega o sucursal cambia el alcance de la consulta.
  Una cantidad de presentación debe compararse con su equivalencia en unidad base; los
  servicios no tienen movimientos de inventario.

## 7.2 Registrar, ejecutar o anular un ajuste

- **Finalidad:** documentar una entrada o salida de ajuste justificada.
- **Ubicación en el menú:** Inventario → Inventario → Ajustes de inventario;
  motivos en Inventario → Configuración → Motivos de ajuste.
- **Requisitos previos:** bodega de la sucursal, productos, motivo activo para la dirección
  elegida y permisos; cuenta y modo contable cuando corresponda.
- **Instrucciones:** prepare el borrador con bodega, motivo, productos y cantidades; en
  ingresos indique el costo requerido y complete las observaciones solicitadas; revise la
  vista previa; guarde y ejecute; consulte el movimiento. Para anular uno ejecutado, revise
  la elegibilidad e indique el motivo mediante la acción correspondiente.
- **Resultado:** ajuste ejecutado con su efecto de inventario; una anulación registra
  movimientos compensatorios, conservando el historial.
- **Advertencias y restricciones:** guardar un borrador no ejecuta el ajuste. El saldo inicial
  no se corrige anulándolo desde Ajustes. Una salida no se fuerza si la operación rechaza la disponibilidad.

## 7.3 Transferir existencias entre bodegas

- **Finalidad:** trasladar productos conservando el origen y destino documentados.
- **Ubicación en el menú:** Inventario → Inventario → Transferencias entre bodegas.
- **Requisitos previos:** bodegas distintas y acceso a las sucursales involucradas, productos
  y existencias admitidas para la salida.
- **Instrucciones:** prepare el borrador con origen, destino y líneas; revise cantidades y
  presentaciones; guarde y confirme; consulte la salida en origen y entrada en destino.
- **Resultado:** transferencia confirmada con sus movimientos de inventario.
- **Advertencias y restricciones:** no cambie la sucursal de una bodega para simular un traslado.
  No existe anulación operativa de transferencias; revise antes de confirmar. No hay reservas
  de inventario disponibles como proceso de usuario.

Fuente: [Inventario](../functional/inventory.md).

# 8. Compras, recepción XML, facturas y notas de crédito

## 8.1 Recibir comprobantes y conciliar sus productos

- **Finalidad:** preparar documentos de proveedor desde la recepción electrónica.
- **Ubicación en el menú:** Compras → Compras → Documentos de proveedores.
- **Requisitos previos:** archivo TXT del SRI correspondiente a la empresa, permisos y
  configuración de acceso SRI habilitada para descargar XML.
- **Instrucciones:** importe el TXT; revise documentos por procesar y proveedores pendientes;
  descargue el XML autorizado; revise sus líneas; vincule cada código con el ítem y presentación
  correctos, o resuelva los productos pendientes con el flujo ofrecido; prepare la compra o el
  gasto según su naturaleza.
- **Resultado:** recepción consultable con XML almacenado y conciliación disponible
  para preparar el documento empresarial.
- **Advertencias y restricciones:** importar o descargar no confirma una compra. El receptor
  debe corresponder a la empresa. «Actualizar estados» consulta la situación local y no vuelve
  a verificar el comprobante ante el SRI. Una clave no se registra simultáneamente como compra
  y gasto; no vincule por semejanza de nombre sin revisar presentación y código.

## 8.2 Preparar y confirmar una factura de compra

- **Finalidad:** registrar adquisiciones de inventario y costos atribuibles a su adquisición.
- **Ubicación en el menú:** Compras → Compras → Facturas de compra; también desde la recepción.
- **Requisitos previos:** proveedor activo, condición de pago, productos y bodegas válidos,
  permisos, modo contable y configuración fiscal aplicable.
- **Instrucciones:** prepare el borrador; revise proveedor, fechas y datos del comprobante;
  compruebe producto, presentación, cantidad, costo y bodega por línea; revise impuestos,
  cuotas y retención antes de confirmar. Si necesita distribuir costos, guarde primero y use
  la distribución del borrador sin cambios pendientes. Revise totales y confirme; consulte
  compra, inventario y cuenta por pagar.
- **Resultado:** compra confirmada con costos registrados, entradas de productos y
  obligación financiera según sus condiciones; retención cuando fue definida y admitida.
- **Advertencias y restricciones:** el XML fiscal se conserva; editar cantidades o costos
  operativos no lo reescribe y exige conciliación del documento. El transporte incluido en el
  XML no se agrega otra vez como costo externo. Los gastos independientes se registran en
  Gastos; no están implementadas órdenes de compra, compras mixtas con gastos no capitalizables
  ni adquisición de servicios para reventa. Un fallo contable posterior se consulta por separado.

## 8.3 Registrar una nota de crédito o solicitar anulación

- **Finalidad:** documentar una devolución de productos o descuento del proveedor y corregir
  una compra mediante el camino permitido.
- **Ubicación en el menú:** Compras → Compras → Notas de crédito del proveedor;
  la anulación de compra se gestiona desde Facturas de compra.
- **Requisitos previos:** compra de origen y comprobante identificados; cantidades o saldo
  disponibles, permisos y ausencia de operaciones que bloqueen el camino elegido.
- **Instrucciones:** para una NC seleccione devolución de productos o descuento/bonificación;
  relacione la compra y complete datos, líneas e importes; revise y autorice. Para anular una
  compra, consulte su estado y operaciones posteriores, indique motivo y solicite la anulación;
  atienda el flujo fiscal de retención si se requiere. Consulte los efectos resultantes.
- **Resultado:** NC aplicada a la deuda y, en devolución, salida de productos; el
  excedente elegible queda como saldo a favor. La anulación solo concluye si supera sus controles.
- **Advertencias y restricciones:** el descuento no mueve inventario. Pagos, devoluciones,
  créditos aplicados o salidas posteriores pueden bloquear una anulación. Anular localmente
  no anula ante el SRI la factura del proveedor. El reproceso y la vinculación histórica son
  acciones condicionadas, no una vía para duplicar efectos.

Fuente: [Compras](../functional/purchases.md).

# 9. Gastos y retenciones

## 9.1 Registrar y confirmar un gasto

- **Finalidad:** registrar un comprobante de gasto sin entrada de inventario.
- **Ubicación en el menú:** Gastos → Gastos → Documentos de gastos;
  catálogo en Categorías de gastos.
- **Requisitos previos:** proveedor activo, subcategorías de gasto disponibles con cuenta
  configurada, condición de pago y acceso a crear y confirmar.
- **Instrucciones:** prepare un borrador manual o desde recepción; revise proveedor,
  documento, fechas y condición; seleccione Tipo, Categoría y Subcategoría por línea;
  complete importes e impuestos; defina la retención si corresponde; guarde, revise y confirme.
- **Resultado:** gasto confirmado y efectos financieros y contables según su configuración.
- **Advertencias y restricciones:** un gasto no aumenta existencias. Las restricciones del
  proveedor pueden limitar las subcategorías. Solo se edita el borrador; la anulación del
  confirmado requiere motivo y elegibilidad. No hay flujo implementado de aprobación de gastos
  por etapas, ni adjuntos o reportes operativos de Gastos disponibles como proceso.

## 9.2 Definir retención y seguir una anulación fiscal

- **Finalidad:** emitir la retención junto al documento y revisar su ciclo electrónico.
- **Ubicación en el menú:** retención dentro del formulario de Facturas de compra o
  Documentos de gastos; seguimiento en SRI → Comprobantes electrónicos → Monitor de comprobantes.
- **Requisitos previos:** origen en borrador, elegibilidad tributaria y punto de emisión
  preparados; permisos de confirmación del origen y de las acciones electrónicas aplicables.
- **Instrucciones:** revise la retención antes de confirmar el origen; compruebe los datos
  propuestos o requeridos por su formulario; confirme el documento; consulte el estado fiscal.
  Si debe anular el origen y la retención ya está autorizada, siga el flujo asistido, registre
  la presentación realizada en SRI en Línea y consulte su verificación hasta obtener resolución.
- **Resultado:** retención vinculada al origen; en anulación asistida, seguimiento
  de la decisión fiscal antes de finalizar los efectos locales.
- **Advertencias y restricciones:** no se emite después de confirmar ni se anula aisladamente.
  Registrar que presentó una solicitud no significa que el SRI la haya anulado. No repita el
  origen para eludir una retención pendiente de resolución.

Fuentes: [Gastos](../functional/expenses.md), [retenciones](../functional/retentions.md)
y [límites electrónicos](../architecture/backend.md#límites-y-finalización).

# 10. Ventas, punto de venta, pedidos y devoluciones

## 10.1 Preparar y confirmar una venta

- **Finalidad:** facturar productos o servicios y registrar sus condiciones de cobro.
- **Ubicación en el menú:** Ventas → Ventas → Punto de venta.
- **Requisitos previos:** turno propio abierto, caja preparada, cliente e ítems disponibles;
  permisos, modo contable y requisitos de la modalidad de emisión.
- **Instrucciones:** prepare la venta; seleccione el cliente correcto; busque los ítems y
  revise presentación, cantidad, bodega, precio y descuento; complete condición de pago,
  vencimientos y medios de cobro; revise total, importe aplicado, efectivo recibido y vuelto
  cuando corresponda; confirme y consulte el estado comercial y el electrónico por separado.
- **Resultado:** venta confirmada con sus efectos de inventario, cobro o cartera y
  contabilidad según el caso; comprobante electrónico en su ciclo propio.
- **Advertencias y restricciones:** una caja sin requisitos de emisión no se habilita forzando
  la venta. Revise la identificación antes de emitir a Consumidor Final: existen restricciones
  para notas de crédito posteriores. Confirmar no asegura autorización SRI ni RIDE inmediato;
  una condición de crédito no se convierte automáticamente en Contado por pagar el total.

## 10.1.1 Consultar facturas emitidas

- **Finalidad:** revisar facturas y borradores sin interrumpir la venta en curso.
- **Ubicación en el menú:** Ventas → Ventas → Facturas de venta; desde el Punto de venta,
  botón «Consultar factura».
- **Requisitos previos:** permiso de consulta de ventas.
- **Instrucciones:** en Facturas de venta busque por número o cliente, filtre por estado y
  recorra las páginas; abra una factura o un borrador para continuarlo en el Punto de venta, o
  consulte su movimiento de inventario y su RIDE cuando corresponda. En el Punto de venta,
  «Consultar factura» muestra el mismo listado y el detalle de solo lectura; cierre con Escape
  para volver a la venta.
- **Resultado:** consulta del documento tal como quedó registrado; la venta en curso conserva
  cliente, productos, cobros y demás datos capturados.
- **Advertencias y restricciones:** la consulta rápida no edita, reabre ni recalcula facturas.
  El RIDE solo existe para facturas electrónicas confirmadas.

## 10.2 Registrar y facturar un pedido completo

- **Finalidad:** conservar un acuerdo comercial y trasladarlo a la facturación oficial.
- **Ubicación en el menú:** Ventas → Ventas → Gestión de Ventas.
- **Requisitos previos:** acceso propio a Pedidos, cliente, ítems y sucursal; para facturar,
  permisos de facturación y turno abierto.
- **Instrucciones:** cree el pedido con cliente y líneas; revise cantidades, presentaciones,
  precios, bodegas y total referencial; guarde y consulte su detalle. Use «Facturar pedido»;
  revise y confirme las diferencias que se informen; continúe con pagos y emisión en la factura
  abierta por el sistema; consulte el estado operativo y el vínculo con la factura.
- **Resultado:** pedido guardado y, al facturarlo, una factura por el pedido completo
  o recuperación de su borrador vigente, con trazabilidad entre ambos.
- **Advertencias y restricciones:** el pedido no
  reserva inventario ni produce cobro, asiento o autorización SRI por sí solo. No hay facturación
  parcial, preparación ni entregas. Con factura vigente se protegen los datos comerciales; una
  liberación exige motivo, solo procede sobre borrador y deja ese borrador sin poder continuarse.

## 10.3 Devolver una venta o corregir una factura

- **Finalidad:** corregir la operación por el camino permitido, sin duplicar devoluciones.
- **Ubicación en el menú:** Ventas → Ventas → Devoluciones de venta;
  anulación desde la factura abierta en el Punto de venta (al confirmarse se vuelve a Facturas de venta).
- **Requisitos previos:** factura de origen y cliente identificados, cantidades remanentes y
  permisos; elegibilidad comercial, financiera y fiscal de la corrección.
- **Instrucciones:** consulte la factura y sus cobros/devoluciones; para devolver, prepare
  el documento con líneas y cantidades; revise la propuesta de efectivo y crédito a la cuenta
  por cobrar, modifíquela si corresponde y confirme expresamente la asignación; autorice y
  consulte devolución y NC. Si el camino es anulación, revise su elegibilidad y solicítela desde el origen.
- **Resultado:** corrección registrada con sus efectos de productos y reembolso o
  reducción de deuda; la nota de crédito sigue su propio estado SRI.
- **Advertencias y restricciones:** anulación y devolución son caminos excluyentes bajo sus
  condiciones. Una factura autorizada por SRI no se anula solo con una acción local. La NC de
  Consumidor Final puede estar bloqueada; no cambie el maestro para alterar el receptor original.
  Un rechazo fiscal con efectos internos requiere escalamiento: no existe regularización general automática.

Fuentes: [Ventas](../functional/sales.md), [Pedidos de venta](../functional/sales-orders.md),
[CxC](../functional/receivables.md) y [limitaciones vigentes](../../STATUS.md#ventas-caja-y-devoluciones).

# 11. Caja, turnos, movimientos y cuentas bancarias

## 11.1 Abrir, operar y cerrar el turno

- **Finalidad:** controlar el efectivo y rendir la jornada del cajero.
- **Ubicación en el menú:** Caja y Bancos → Caja → Turno de caja;
  configuración en Caja → Configuración → Cajas registradoras y Motivos de movimientos.
- **Requisitos previos:** caja activa y preparada de la sucursal, usuario autorizado, saldo
  inicial acordado y permisos para apertura, movimientos y cierre.
- **Instrucciones:** confirme contexto y caja; registre la apertura con el saldo inicial;
  durante el turno registre los ingresos, egresos, retiros o depósitos que correspondan con
  motivo y referencias; al cierre compare saldo esperado con contado, revise diferencias y confirme.
- **Resultado:** turno y movimientos consultables, con cierre y arqueo registrados.
- **Advertencias y restricciones:** un usuario y una caja no tienen dos turnos abiertos en la
  misma empresa. Las salidas manuales no admiten sobregiro. No simule un cobro o devolución
  comercial con un movimiento manual para ocultar su origen.

## 11.2 Consultar solicitudes de efectivo y mantener cuentas bancarias

- **Finalidad:** atender las solicitudes operativas habilitadas y disponer de cuentas identificadas.
- **Ubicación en el menú:** Caja y Bancos → Caja → Solicitudes de efectivo;
  Caja y Bancos → Bancos → Cuentas bancarias. Instituciones bancarias está en Configuración → Catálogos.
- **Requisitos previos:** permisos de la acción y empresa correcta; para una cuenta, banco del
  catálogo y cuenta contable admitida de la empresa.
- **Instrucciones:** consulte las solicitudes disponibles y su estado antes de utilizar las
  acciones que se ofrezcan; en cuentas bancarias busque antes de crear, complete banco, tipo,
  número y cuenta contable, guarde y consulte su estado.
- **Resultado:** solicitudes revisadas y catálogo de cuentas mantenido para su uso permitido.
- **Advertencias y restricciones:** el catálogo bancario no incorpora conciliación, extractos
  ni movimientos bancarios completos. Registrar una cuenta no ejecuta pagos ni concede acceso
  a solicitudes ajenas; las acciones dependen de su estado y del acceso del usuario.

Fuentes: [Caja y bancos](../functional/cash-banks.md), [Mapa de menú](../navigation/menu-map.md),
[runbook diario](../operations/daily-runbook.md) y [administración](../operations/administration-guide.md).

# 12. Contabilidad, asientos, períodos y reportes

## 12.1 Consultar asientos y atender contabilizaciones pendientes

- **Finalidad:** comprobar el registro contable de las operaciones y sus incidencias.
- **Ubicación en el menú:** Contabilidad → Asientos → Asientos contables y Asientos automáticos.
- **Requisitos previos:** acceso contable, empresa correcta y configuración del modo contable.
- **Instrucciones:** localice el documento o asiento por los filtros disponibles; revise
  origen, fecha, cuentas e importes. En asientos automáticos consulte el motivo pendiente o
  fallido; solicite corregir la configuración propietaria y ejecute el reproceso autorizado,
  individual o por lote; consulte su resultado antes de repetirlo.
- **Resultado:** asiento publicado o incidencia identificada y tratada sin duplicar
  la operación comercial.
- **Advertencias y restricciones:** una obligación pendiente no integra el libro como asiento
  publicado. No registre otra compra o venta para corregir un fallo contable; una falta de
  costo puede exigir atender el origen y no se resuelve simplemente reprocesando el asiento.

## 12.2 Preparar, publicar o reversar un asiento manual

- **Finalidad:** registrar hechos contables manuales y sus correcciones.
- **Ubicación en el menú:** Contabilidad → Asientos → Asientos contables.
- **Requisitos previos:** permisos, modo contable y período admitidos; cuentas válidas y datos
  que justifican el asiento.
- **Instrucciones:** cree el manual con fecha, concepto, referencia y líneas Debe/Haber;
  revise totales y guarde el borrador; complete el cuadre y publique con la confirmación
  prevista. Para corregir un publicado, consulte el original y use el reverso permitido con
  fecha y motivo; compruebe la relación entre ambos.
- **Resultado:** borrador conservado o asiento publicado con número y líneas;
  reverso como registro relacionado, sin borrar el original.
- **Advertencias y restricciones:** guardar no publica; publicar exige balance y período
  abierto. Un asiento manual no cambia existencias, cartera, caja ni documentos SRI. Corregir
  solo la contabilidad no corrige automáticamente el documento comercial de origen.

## 12.3 Revisar períodos y consultar reportes

- **Finalidad:** consultar información financiera y preparar un cierre con sus pendientes resueltos.
- **Ubicación en el menú:** Contabilidad → Configuración → Períodos contables;
  Contabilidad → Reportes → Reportes contables.
- **Requisitos previos:** empresa, fechas y permisos; para cerrar, período elegible y revisión
  de integridad sin bloqueos.
- **Instrucciones:** seleccione período y revise la evaluación de cierre; atienda los
  motivos en sus pantallas; vuelva a evaluar y confirme solo si procede. Consulte reportes con
  el corte y rango adecuados y revise las advertencias de integridad antes de usar los totales.
- **Resultado:** reporte del alcance seleccionado y, si se confirma, período cerrado
  conservando el historial.
- **Advertencias y restricciones:** un reporte con advertencias no es información financiera
  definitiva. El cierre y el bloqueo de períodos no tienen reapertura; revise antes de confirmar.
  La generación del siguiente ejercicio se realiza desde la pantalla, no se presupone automática.

Fuente: [Accounting](../functional/accounting.md). Configuración del plan, modo y reglas:
[manual de administración](../operations/administration-guide.md).

# 13. Facturación electrónica, monitor SRI, XML y RIDE

## 13.1 Supervisar comprobantes y tratar pendientes

- **Finalidad:** conocer el resultado fiscal y la acción permitida para cada comprobante.
- **Ubicación en el menú:** SRI → Comprobantes electrónicos → Monitor de comprobantes;
  configuración en SRI → Configuración → Facturación electrónica.
- **Requisitos previos:** acceso al monitor; para llamadas al SRI, emisión electrónica de la
  empresa habilitada, ambiente y certificado preparados y permiso de la acción.
- **Instrucciones:** localice el comprobante; revise estado, mensajes y diagnóstico;
  distinga rechazo de resultado incierto; utilice únicamente la acción habilitada para ese
  caso; consulte el resultado y escale si requiere conciliación o una decisión externa.
- **Resultado:** estado y motivo conocidos, con seguimiento sin crear otro comprobante
  para sustituir uno que podría estar en trámite.
- **Advertencias y restricciones:** ante resultado incierto se consulta, no se envía otra vez.
  La retransmisión corregida solo está disponible para rechazos elegibles, con motivo y
  condiciones del diagnóstico; no permite cambiar valores comerciales arbitrariamente.
  Habilitar la emisión tras una pausa no reanuda por sí solo todos los pendientes anteriores.

## 13.2 Consultar XML y obtener RIDE

- **Finalidad:** consultar el documento electrónico conservado y su representación para lectura.
- **Ubicación en el menú:** SRI → Comprobantes electrónicos → Monitor de comprobantes;
  también desde el documento de venta o retención cuando ofrezca la consulta correspondiente.
- **Requisitos previos:** comprobante accesible y archivos disponibles; autorización SRI para
  obtener el RIDE autorizado.
- **Instrucciones:** abra el documento correcto; compruebe ambiente y estado; consulte o
  descargue el XML disponible y el RIDE cuando corresponda; revise número, receptor e importes
  antes de entregar o imprimir. Ante un fallo de descarga, compruebe primero el estado fiscal.
- **Resultado:** archivo correspondiente al comprobante consultado, sin sustituir
  el original ni alterar sus datos.
- **Advertencias y restricciones:** un XML generado o firmado no prueba autorización. RIDE es
  la representación del comprobante; un error de PDF no anula la venta ni la autorización SRI.
  No edite un XML autorizado para corregir una operación ni comparta certificados o sus contraseñas.

Fuentes: [Ventas](../functional/sales.md#emisión-estados-y-efectivo-entregado), [Retenciones](../functional/retentions.md),
[Índice SRI](../sri/README.md), [límites y finalización](../architecture/backend.md#límites-y-finalización)
y [runbook diario](../operations/daily-runbook.md).

# 14. Configuración, administración y carga inicial

## 14.1 Revisar preparación y solicitar configuración

- **Finalidad:** identificar qué falta para la operación de la empresa y a quién corresponde resolverlo.
- **Ubicación en el menú:** Configuración → Empresa → Datos de la empresa → Preparación;
  parámetros en Configuración → Sistema → Parámetros generales. Usuarios, perfiles y sesiones
  se encuentran en Administración.
- **Requisitos previos:** acceso a la empresa y sucursal, permisos de lectura o edición pertinentes.
- **Instrucciones:** consulte Preparación en la sucursal que usará; revise capacidades y
  requisitos por caja; siga el destino de corrección si tiene acceso o solicite asistencia;
  después vuelva a consultar. Para permisos, comunique al administrador la acción y empresa
  requeridas; no use credenciales compartidas.
- **Resultado:** requisitos atendidos en su configuración propietaria o solicitud
  concreta al administrador, con diagnóstico actualizado.
- **Advertencias y restricciones:** ver una pantalla no concede edición. La preparación no modifica
  datos ni valida definitivamente el cumplimiento fiscal. Alta de empresas, RUC e identidades
  globales tienen administración reservada; instalación y servicios corresponden al responsable autorizado.

## 14.2 Importar maestros y saldos iniciales

- **Finalidad:** incorporar datos de arranque sin crear operaciones históricas ficticias.
- **Ubicación en el menú:** Configuración → Sistema → Carga inicial;
  secciones Productos, Clientes, Proveedores, Inventario, Cuentas por cobrar y Cuentas por pagar.
- **Requisitos previos:** permisos, plantillas del proceso, catálogos y fecha de apertura
  preparados; para saldos, carga inicial abierta y condiciones contables e inventario admitidas.
- **Instrucciones:** seleccione la sección y obtenga la plantilla; complete los datos;
  cargue el archivo y revise la validación y vista previa; corrija las filas informadas antes
  de confirmar el lote. Revise los saldos y la conciliación contable de apertura; el cierre
  debe realizarlo el responsable autorizado tras completar su revisión.
- **Resultado:** maestros o saldos iniciales registrados por su flujo, consultables
  en el módulo correspondiente y en la apertura cuando aplique.
- **Advertencias y restricciones:** importar productos no carga stock ni costo. Los saldos
  iniciales no representan compras o ventas antiguas. No use una carga para duplicar movimientos
  existentes. Cerrar la carga inicial es definitivo y no tiene reapertura; los catálogos siguen
  disponibles, pero no se habilitan nuevos lotes de saldos por cambiar de pantalla.

Fuentes: [Configuración empresarial](../functional/company-configuration.md), [administración](../operations/administration-guide.md),
[preparación de empresa](../architecture/company-readiness.md), [Seguridad](../security/security.md),
[Carga inicial](../functional/initial-load.md) y [Accounting](../functional/accounting.md).

# 15. Procesos frecuentes, errores operativos y contingencias

## 15.1 Organizar la jornada y resolver errores de captura

- **Finalidad:** trabajar con el contexto correcto y corregir entradas antes de confirmar.
- **Ubicación en el menú:** módulo del documento afectado; Turno de caja para apertura y
  cierre, Monitor de comprobantes para pendientes fiscales y Asientos automáticos para pendientes contables.
- **Requisitos previos:** sesión y sucursal correctas; acceso a la acción y conocimiento del
  documento que originó el mensaje.
- **Instrucciones:** al inicio revise contexto, caja e impresión; durante la jornada revise
  los datos y mensajes antes de confirmar. Ante un error, identifique el campo o motivo;
  corrija el dato en su pantalla propietaria y consulte el resultado guardado. Ante conflicto
  por cambios de otro usuario, recargue y revise antes de intentar de nuevo. Al cierre revise
  pendientes, ventas y arqueo; coordine el respaldo con el responsable técnico.
- **Resultado:** documentos revisados y errores atendidos sin operaciones duplicadas.
- **Advertencias y restricciones:** no interpretar una búsqueda fallida como catálogo vacío;
  no crear otro ítem por un código ocupado ni repetir un cobro sin comprobar si se registró.
  Un bloqueo de período, permisos o modalidad requiere atender su causa, no cambiar fechas o
  contexto para eludirlo. No borrar registros para hacer coincidir un saldo.

## 15.2 Atender una contingencia y escalar

- **Finalidad:** preservar la operación registrada y comunicar incidencias sin agravar sus efectos.
- **Ubicación en el menú:** documento de origen y Monitor de comprobantes; si no se puede
  ingresar, escalar al responsable técnico fuera del ERP.
- **Requisitos previos:** identificar empresa, sucursal, ambiente, documento y mensaje sin
  incluir contraseñas, certificados ni información sensible en el reporte.
- **Instrucciones:** consulte la contingencia en el [runbook diario](../operations/daily-runbook.md#contingencias);
  compruebe lo que quedó registrado. Si falla SRI, revise el estado del comprobante y deje
  seguimiento sin forzar envíos; si falla solo RIDE, distinga el PDF del resultado fiscal.
  Si falta disponibilidad de servicios o una decisión tributaria, comunique el motivo al
  responsable; cualquier recuperación técnica sigue sus runbooks y autorizaciones.
- **Resultado:** incidencia identificada, pendiente conservado y escalamiento con
  información suficiente para tratar el caso.
- **Advertencias y restricciones:** una caída de internet no convierte la aplicación en un
  sistema sin conexión; solo continúe si el ERP está accesible y la operación lo permite.
  No garantice una NC si su elegibilidad fiscal está bloqueada. No reinicie infraestructura,
  restablezca bases ni restaure datos como usuario empresarial. Producción permanece NO-GO.

Fuentes: [Runbook diario](../operations/daily-runbook.md),
[administración y recuperación](../operations/administration-guide.md),
[límites de comprobantes](../architecture/backend.md#límites-y-finalización) y [STATUS](../../STATUS.md).
