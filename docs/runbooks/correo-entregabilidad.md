# Correo de Radar: salir de «Correo no deseado»

Radar envía el resumen del monitoreo por SendGrid. Hoy esos correos caen en «Correo no deseado». Ahí Outlook desactiva los
enlaces, no muestra el formato y bloquea el adjunto, así que el correo parece roto aunque Radar lo haya generado bien.
**El arreglo es el dominio del remitente, no la plantilla.**

Este runbook usa dos nombres:

| Nombre | Qué es | Cómo obtenerlo |
| --- | --- | --- |
| `<dominio-qa>` | Dominio del portal de QA | El host de `Radar__Email__PortalBaseUrl` en el secreto `APP_ENV_API` del environment `qa` |
| `<dominio-prod>` | Dominio del portal de producción | El host público del portal de producción |

Los valores reales no van en el repositorio.

## 1. Situación (revisada el 2026-12-06)

1. **El remitente actual no sirve.** El dominio de `Radar__Email__FromAddress` no es de la organización y no tiene DNS
   operativo: su registrador lo delega en servidores DNS que no tienen la zona («lame delegation»). Sin DNS no hay SPF, DKIM
   ni DMARC, y el servidor del destinatario no puede comprobar quién envía. Además, SendGrid firma con su propio dominio
   (`sendgrid.net`), no con el del remitente. **No hay que repararlo: hay que dejar de usarlo.**
2. **Nuestros dominios son subdominios del dominio corporativo.** `<dominio-qa>` y `<dominio-prod>` son registros CNAME hacia
   el WAF de Azure, pero viven en la **zona DNS corporativa**, no en nuestra suscripción de Azure. Para crear registros
   nuevos debajo de ellos hay que pasar por el mismo canal con el que se crearon (sección 3).
3. **El dominio corporativo publica DMARC `p=reject`** y sus subdominios lo heredan. Un correo de `@<dominio-qa>` que no esté
   autenticado no llega ni a «Correo no deseado»: se rechaza. **No cambies `FromAddress` antes del paso 4.4.**
4. **`<dominio-qa>` no admite otros registros ni tiene MX**, porque es un CNAME. Los registros de SendGrid van en subnombres
   (`em<n>.<dominio-qa>`, `s1._domainkey.<dominio-qa>`, `s2._domainkey.<dominio-qa>`), que sí se pueden crear. El remitente
   será una dirección «no responder».

Para repetir la revisión desde cualquier equipo:

```powershell
$d = '<dominio-qa>'
foreach ($q in "$d CNAME", "em1.$d CNAME", "_dmarc.$d TXT") {
  $name, $type = $q -split ' '
  $r = Invoke-RestMethod "https://dns.google/resolve?name=$name&type=$type"
  "$q -> status=$($r.Status) " + (($r.Answer + $r.Authority | ForEach-Object { "$($_.name) $($_.data)" }) -join ' | ')
}
```

- La línea `CNAME` muestra el WAF.
- `em1` y `_dmarc` devuelven `status=3`. La autoridad (`AUTH`) es la zona corporativa, no Azure: esa es la zona donde hay que
  escribir.
- Si un dominio da `status=2` con «lame delegation», no tiene DNS operativo.

## 2. Qué no hacer

- Seguir con el remitente actual.
- Comprar un dominio propio para enviar en nombre de EY: para los clientes parece suplantación.
- Pedir que se permita un remitente sin autenticar.

## 3. Requisitos

- Acceso de administrador a la cuenta de SendGrid de Radar (la misma de la clave `Radar__Email__SendGridApiKey`).
- Los registros debajo de `<dominio-qa>` y `<dominio-prod>` los crea **el equipo de infraestructura (repositorio
  `fv-platform-iac`)**. Ellos crearon los CNAME actuales con la API de automatización de DNS de EY (módulo Terraform
  `ey-dns-record`), que solo opera con su service principal. Nosotros no tenemos ese acceso ni debemos pedir sus
  credenciales: les pasamos los registros y ellos los crean después de que apruebe el owner de esa aplicación.
- Permiso para editar el secreto `APP_ENV_API` del environment `qa` y lanzar `deploy.yml`.

## 4. Paso a paso (QA)

### 4.1 Autentica el dominio en SendGrid

1. SendGrid › *Settings* › *Sender Authentication* › *Domain Authentication* › **Get Started** (o *Authenticate Your Domain*).
2. *DNS host*: **Other Host (Not Listed)**. *Would you also like to brand the links for this domain?*: **No** (Radar desactiva
   el seguimiento de clics).
3. *Domain You Send From*: `<dominio-qa>`.
4. *Advanced Settings*: deja marcado **Use automated security**. Deja desmarcados *Use custom return path* y *Use a custom
   DKIM selector*.
5. **Next**. SendGrid muestra tres registros, todos de tipo CNAME:

   | Host | Valor |
   | --- | --- |
   | `em<n>.<dominio-qa>` | `u<id>.wl<n>.sendgrid.net` |
   | `s1._domainkey.<dominio-qa>` | `s1.domainkey.u<id>.wl<n>.sendgrid.net` |
   | `s2._domainkey.<dominio-qa>` | `s2.domainkey.u<id>.wl<n>.sendgrid.net` |

   Copia los valores **exactos** que muestre SendGrid; los de la tabla solo indican la forma. Si SendGrid propone además un
   TXT `_dmarc`, no lo pidas: el subdominio ya hereda el DMARC corporativo.
6. Deja la pantalla sin verificar. La autenticación queda en *Pending* hasta el paso 4.3.

### 4.2 Pide los tres CNAME al equipo de infraestructura

1. Envía al equipo de `fv-platform-iac` (o a su agente en Orca) los tres pares **exactos** de 4.1, con este texto:

   ```text
   Solicitud: 3 registros CNAME externos para autenticar el envío de correo de Radar (SendGrid) desde <dominio-qa>.

   em<n>.<dominio-qa>            CNAME  u<id>.wl<n>.sendgrid.net
   s1._domainkey.<dominio-qa>    CNAME  s1.domainkey.u<id>.wl<n>.sendgrid.net
   s2._domainkey.<dominio-qa>    CNAME  s2.domainkey.u<id>.wl<n>.sendgrid.net

   Vista: externa (los consulta SendGrid y los servidores de correo de los destinatarios).
   No cambia el CNAME existente de <dominio-qa> ni el SPF o DMARC del dominio corporativo.
   Con esto los correos de radar-noreply@<dominio-qa> pasan SPF, DKIM y DMARC alineados con el dominio corporativo.
   ```

2. Ellos piden la aprobación al owner de la aplicación de DNS y crean los registros con el módulo `ey-dns-record`
   (`record_type = "CNAME"`, vista externa).
3. Si la API de DNS rechaza nombres `_domainkey` o registros fuera de su alcance, el mismo equipo abre el ticket a EY
   Networking/CTP con el texto anterior. No hay plazo conocido: cuéntalo desde que confirmen.

### 4.3 Verifica

1. Cuando confirmen la creación, comprueba que los tres resuelven:

   ```powershell
   $d = '<dominio-qa>'
   foreach ($h in "em<n>.$d", "s1._domainkey.$d", "s2._domainkey.$d") {
     $r = Invoke-RestMethod "https://dns.google/resolve?name=$h&type=CNAME"
     "$h -> status=$($r.Status) " + (($r.Answer | ForEach-Object data) -join ' | ')
   }
   ```

   Los tres deben dar `status=0`, cada uno con el valor que generó SendGrid.
2. En SendGrid › *Domain Authentication*, pulsa **Verify**. Los tres registros deben quedar en verde y el dominio en
   *Verified*.

### 4.4 Cambia el remitente y despliega

1. Edita el secreto `APP_ENV_API` del environment `qa`. GitHub no muestra el valor de un secreto y al guardarlo lo
   reemplaza entero: pega el contenido completo, como explica «Correo» en el README. Cambia o agrega:

   ```text
   Radar__Email__Provider=SendGrid
   Radar__Email__FromAddress=radar-noreply@<dominio-qa>
   Radar__Email__FromName=EY Radar
   Radar__Email__PortalBaseUrl=https://<dominio-qa>/<prefijo-del-portal>
   ```

   La clave `Radar__Email__SendGridApiKey` no cambia.
2. Lanza `deploy.yml` (o espera el próximo merge a `main`). Los secretos se leen solo al desplegar. En el log debe
   aparecer `APP_ENV keys loaded:` con cada `Radar__Email__*`.
3. En SendGrid › *Sender Authentication* › *Single Sender Verification*, borra el remitente anterior. Con el dominio
   autenticado ya no hace falta.

### 4.5 Prueba

1. Portal › Monitoreo › **Enviar correo de prueba**.
2. En Outlook, abre el correo › *Ver* › *Ver detalles del mensaje*. En `Authentication-Results` debe aparecer:

   ```text
   spf=pass (... smtp.mailfrom=em<n>.<dominio-qa>)
   dkim=pass (... header.d=<dominio-qa>)
   dmarc=pass action=none header.from=<dominio-qa>
   compauth=pass
   ```

3. Si todo da `pass` y aun así cae en «Correo no deseado», márcalo como «No es correo no deseado». Un dominio recién
   autenticado empieza sin reputación: envía primero a pocos destinatarios.
4. Lanza una corrida de monitoreo y comprueba que el correo llega a la bandeja de entrada con formato, enlaces y adjunto
   `.xlsx`.

### 4.6 Si algo falla

| Síntoma | Causa | Qué hacer |
| --- | --- | --- |
| SendGrid no verifica | Los CNAME no existen, tienen otro valor o se crearon solo en la vista interna | Repite 4.3.1 y compara con lo que muestra SendGrid; si no resuelven desde fuera, pide la vista externa (4.2) |
| El correo no llega y SendGrid lo marca *Bounced* o *Blocked* | `FromAddress` cambió antes de verificar (`p=reject`) | Verifica primero (4.3) y reenvía la prueba |
| La prueba da `401`/`403` | La clave no tiene *Mail Send* o el remitente no está autorizado | Revisa la clave y que el dominio esté *Verified* |
| `dkim=pass header.d=sendgrid.net` y `dmarc=fail` | El dominio no quedó autenticado o `FromAddress` usa otro dominio | Revisa 4.1 y 4.4 |

## 5. Producción

Repite la sección 4 con `<dominio-prod>`: su autenticación en SendGrid, sus tres CNAME, el secreto del environment de
producción y `radar-noreply@<dominio-prod>`. QA y producción **no comparten** autenticación.

