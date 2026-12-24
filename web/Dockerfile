# Contexto: web/. docker build -t radar-web web
FROM node:22-alpine@sha256:1314fb30ec37592d5845e5a160d522c0e680972aa534549940b8d73bde88481a AS build
WORKDIR /web
RUN corepack enable
COPY package.json pnpm-lock.yaml .npmrc ./
RUN pnpm install --frozen-lockfile
COPY . .
RUN pnpm run build

# The index of Alpine 3.24 main (the nginx base's branch; Alpine ships its fixes there). Mounted into the upgrade step
# so the CI layer cache reruns it whenever a fix ships.
FROM scratch AS alpine-main
ADD https://dl-cdn.alpinelinux.org/alpine/v3.24/main/x86_64/APKINDEX.tar.gz /APKINDEX.tar.gz

FROM nginxinc/nginx-unprivileged:1.31-alpine@sha256:b5047b9b76845eac124358373c6852377c52e4b05834a47647e955dd91cb8f1e
# The pinned base lags Alpine security fixes; upgrade so the Trivy gate (HIGH/CRITICAL, fixed) passes.
USER root
RUN --mount=type=bind,from=alpine-main,target=/tmp/alpine-main \
    apk upgrade --no-cache
USER 101
# RADAR_API_URL: dirección interna de la API (por defecto el servicio "api" de compose).
ENV RADAR_API_URL=http://api:8080
# RADAR_BASE_HREF: ruta pública del portal cuando un proxy lo publica bajo un path (QA: /radar/). Debe terminar en /.
ENV RADAR_BASE_HREF=/
# Lets nginx.conf.template use the container's DNS (NGINX_LOCAL_RESOLVERS).
ENV NGINX_ENTRYPOINT_LOCAL_RESOLVERS=1
# Login con Entra ID (app registration SPA de Radar); se sirven en /config.json.
ENV RADAR_ENTRA_CLIENT_ID="" RADAR_ENTRA_TENANT_ID="" RADAR_ENTRA_API_SCOPE=""
# true muestra «Evidencia» y «Seguimiento» en el detalle de una búsqueda (oculto por defecto para la demo). Debe ser true o false.
ENV RADAR_SHOW_EVIDENCE_AND_FOLLOW_UP=false
# Destinos de «Ayuda» y «Enviar comentarios» en el menú de cuenta (https: o mailto:); vacíos, las opciones no aparecen.
ENV RADAR_HELP_URL="" RADAR_FEEDBACK_URL=""
COPY nginx.conf.template /etc/nginx/templates/default.conf.template
COPY security-headers.conf /etc/nginx/radar/security-headers.conf
COPY --from=build /web/dist/RadarWeb/browser /usr/share/nginx/html
EXPOSE 8080
# busybox wget is already in the alpine base; "/" is what the deployment probes.
HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
  CMD ["wget", "-q", "-O", "/dev/null", "http://127.0.0.1:8080/"]
