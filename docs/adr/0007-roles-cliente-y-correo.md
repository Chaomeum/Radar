# ADR 0007: rol Client vinculado a sus clientes, inicio del cliente y canal de correo

## Contexto

El portal mezclaba al personal de EY con las personas de la empresa cliente: cualquiera elegía cualquier cliente y las fuentes
se podían editar desde el portal. Además las notificaciones solo existían en el portal y por webhook; no había correo.

## Decisiones

1. **Rol `Client`** (aditivo: `ck_users_role` admite `Admin`, `Operator`, `Client`). Tiene solo `Screenings.Read` y `Screenings.Create`.
   Un `Client` se vincula a uno o más clientes en `radar.portal_user_tenants` (obligatorio al crearlo). `RequestContextFilter`
   resuelve el cliente solo entre los vinculados: otro `X-Radar-Tenant` da `403 TENANT_NOT_ALLOWED`. No hay forma de que el
   cliente llegue a `admin/*` ni a `PUT /tenant/sources` (403), y `GET /sources` le devuelve solo las fuentes asignadas.
   `Admin` y `Operator` no cambian. El claim `radar_portal_role` le dice al portal qué experiencia mostrar; la API no depende de él
   para autorizar.
2. **Experiencia del portal.** El personal de EY aterriza en «Elige un cliente», con un selector siempre visible y las secciones de
   administración. El cliente aterriza en su inicio (`GET /dashboard`), sin selector ni secciones de administración, y ve las
   fuentes en solo lectura.
3. **Desarrollo.** El encabezado `X-Radar-User` (correo) simula a una persona del portal en `Development`; los roles salen de su fila
   en `portal_users`. La semilla crea `dev.admin@radar.local` y `dev.client@radar.local` (vinculado a `demo-a`).
4. **Canal de correo** detrás de `INotificationChannel`, con dos adaptadores de `IEmailSender`: SendGrid (HTTP, sin paquetes nuevos) y
   `File` (archivos `.eml`, sin credenciales). Apagado hasta que `Radar:Email` tenga remitente (y clave en SendGrid). Los correos se
   encolan en `email_deliveries` dentro de la transacción que cierra la corrida y `EmailDispatcher` los envía con reintentos; el
   arrendamiento por `next_attempt_at` y el índice único (`monitoring_run_id`, `recipient`) lo hacen seguro con varias instancias.
5. **Destinatarios**: `monitoring_settings.notify_emails` (validados, máximo `MaxRecipients`) y, opcionalmente, los usuarios `Client` del
   cliente (`notify_client_users`).
6. **Privacidad**: el correo lleva conteos y nombres de proveedores; el detalle de los hallazgos solo está en el portal.

## Credenciales necesarias

- Clave de API de SendGrid con permiso *Mail Send*, como secreto (`Radar__Email__SendGridApiKey` o Key Vault).
- Remitente o dominio verificado en SendGrid (`Radar:Email:FromAddress`).
- URL pública del portal (`Radar:Email:PortalBaseUrl`) para los enlaces.

## Consecuencias

- Todo es aditivo en v1 (campos opcionales, un endpoint nuevo, tablas nuevas).
- La entrega de correo es al menos una vez; un correo puede repetirse si la instancia cae entre el envío y el registro.
- Diferido: boletines por usuario, plantillas por cliente, y bajas desde el correo.
