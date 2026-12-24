# Rotación del secreto de un webhook

Radar firma cada entrega con el secreto de la aplicación (`webhookSecretRef`). Para cambiarlo sin perder eventos, Radar
firma con el secreto nuevo y con el anterior a la vez, y el receptor acepta cualquiera de los dos.

## Pasos

1. **Genera** un secreto nuevo (32 bytes aleatorios, por ejemplo `whsec_` + base64url).
2. **Configura Radar** con los dos valores y reinicia el servicio:
   - `Radar__Webhooks__Secrets__{ref}` = secreto **nuevo**;
   - `Radar__Webhooks__PreviousSecrets__{ref}` = secreto **anterior**.
3. **Verifica.** Cada entrega trae `X-Radar-Signature: sha256=<nueva>,sha256=<anterior>` y
   `X-Radar-Key-Id: <id nuevo>,<id anterior>`. El id son los 8 primeros hex de `SHA256("radar-webhook-key:" + secreto)`.
4. **Avisa al receptor** y pídele que configure el secreto nuevo. Mientras tanto sigue validando con el anterior: acepta
   el evento si alguna de las firmas coincide.
5. **Confirma** que el receptor ya valida con el secreto nuevo.
6. **Retira el anterior:** borra `PreviousSecrets__{ref}` y reinicia. Desde ese momento solo llega una firma.

## Notas

- Los reintentos pendientes se firman con lo que esté configurado al momento de enviar, no al de crear la entrega.
- Si el receptor falla al validar durante la rotación, no quites todavía el secreto anterior.
- Si el secreto se filtró, rota y retira el anterior de inmediato: el receptor perderá los eventos firmados solo con el
  viejo hasta que actualice.
- Nunca pongas los secretos en el repositorio: van en el almacén de secretos o variables de entorno del despliegue.
