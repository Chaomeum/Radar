# Contexto: la raíz del repo. docker build -f src/Radar.Worker/Dockerfile --secret id=nuget_token,env=GH_PACKAGES_TOKEN -t radar-worker .
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:aff8e56307cc2389d1b07d60a2d9512402361d445be6e24630e1edf89ae50bcd AS build
WORKDIR /src
# Restore first, with only the files that define the dependency graph: a code-only change reuses this layer.
COPY global.json Directory.Build.props Directory.Packages.props nuget.config ./
COPY src/Radar.Contracts/Radar.Contracts.csproj src/Radar.Contracts/
COPY src/Radar.Sources/Radar.Sources.csproj src/Radar.Sources/
COPY src/Radar.Execution/Radar.Execution.csproj src/Radar.Execution/
COPY src/Radar.Worker/Radar.Worker.csproj src/Radar.Worker/
RUN --mount=type=secret,id=nuget_token \
    dotnet nuget add source https://nuget.pkg.github.com/ey-org/index.json --name github --username radar \
      --password "$(cat /run/secrets/nuget_token)" --store-password-in-clear-text --configfile nuget.config \
 && dotnet restore src/Radar.Worker/Radar.Worker.csproj
COPY src/ src/
RUN dotnet publish src/Radar.Worker/Radar.Worker.csproj -c Release -o /app --no-restore --nologo

# Ubuntu's security index (the aspnet base is Ubuntu 24.04 noble). Mounted into the upgrade step so the CI layer cache
# reruns it whenever a security fix ships.
FROM scratch AS ubuntu-security
ADD https://security.ubuntu.com/ubuntu/dists/noble-security/InRelease /InRelease

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb AS final
# apt-get upgrade: the pinned base lags security fixes and the Trivy gate (HIGH/CRITICAL, fixed) blocks it.
RUN --mount=type=bind,from=ubuntu-security,target=/tmp/ubuntu-security \
    apt-get update && apt-get upgrade -y && apt-get install -y --no-install-recommends libatomic1 xvfb xauth && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .
# Chromium para el perfil Browser (SUNAT, medios adversos); en el contenedor no hay Edge, así que se usa el de Playwright.
# DOTNET_GCHeapHardLimitPercent: the managed heap may use at most this share of the container memory limit (default 75%),
# leaving the rest to Chromium and native memory. Workstation GC (not server) keeps one small heap. See README, "Memoria del worker".
# Radar__Browser__Args__0: Docker's default /dev/shm is 64 MB and the deployment sets no --shm-size.
ENV PLAYWRIGHT_BROWSERS_PATH=/ms-playwright \
    Radar__Browser__Channel= \
    Radar__Browser__Args__0=--disable-dev-shm-usage \
    DOTNET_gcServer=0 \
    DOTNET_GCHeapHardLimitPercent=40 \
    ASPNETCORE_URLS=http://+:8080
# The driver node binary ships as rwxr--r-- (root only); the non-root user must be able to run it or every Browser search fails.
RUN .playwright/node/linux-x64/node .playwright/package/cli.js install --with-deps chromium \
 && chmod -R a+rX /ms-playwright .playwright
EXPOSE 8080
USER $APP_UID
# The image has no curl or wget: bash opens the socket and checks for a 200 (liveness only).
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 \
  CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health/live HTTP/1.0\\r\\nHost: localhost\\r\\n\\r\\n' >&3 && read -r status <&3 && [[ $status == *' 200 '* ]]"]
# Xvfb en segundo plano y dotnet como PID 1 (exec): state.gov y dea.gov rechazan Chromium headless, asi que TEL y DEA abren un navegador visible en una pantalla virtual.
# xvfb-run como PID 1 se queda esperando a Xvfb y dotnet nunca arranca (verificado: el health check del QA fallaba por eso).
ENTRYPOINT ["bash", "-c", "Xvfb :99 -screen 0 1366x900x24 -nolisten tcp >/dev/null 2>&1 & export DISPLAY=:99; exec dotnet Radar.Worker.dll"]
