# Contexto: la raíz del repo. docker build -f src/Radar.Api/Dockerfile --secret id=nuget_token,env=GH_PACKAGES_TOKEN -t radar-api .
# El token (read:packages) solo se usa para restaurar el chassis de FvIntegrityAi desde GitHub Packages y no queda en la imagen.
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:aff8e56307cc2389d1b07d60a2d9512402361d445be6e24630e1edf89ae50bcd AS build
WORKDIR /src
# Restore first, with only the files that define the dependency graph: a code-only change reuses this layer.
COPY global.json Directory.Build.props Directory.Packages.props nuget.config ./
COPY src/Radar.Contracts/Radar.Contracts.csproj src/Radar.Contracts/
COPY src/Radar.Api/Radar.Api.csproj src/Radar.Api/
RUN --mount=type=secret,id=nuget_token \
    dotnet nuget add source https://nuget.pkg.github.com/ey-org/index.json --name github --username radar \
      --password "$(cat /run/secrets/nuget_token)" --store-password-in-clear-text --configfile nuget.config \
 && dotnet restore src/Radar.Api/Radar.Api.csproj
COPY src/ src/
RUN dotnet publish src/Radar.Api/Radar.Api.csproj -c Release -o /app --no-restore --nologo

# Ubuntu's security index (the aspnet base is Ubuntu 24.04 noble). Mounted into the upgrade step so the CI layer cache
# reruns it whenever a security fix ships.
FROM scratch AS ubuntu-security
ADD https://security.ubuntu.com/ubuntu/dists/noble-security/InRelease /InRelease

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb AS final
# The pinned base lags Ubuntu security fixes; upgrade so the Trivy gate (HIGH/CRITICAL, fixed) passes.
RUN --mount=type=bind,from=ubuntu-security,target=/tmp/ubuntu-security \
    apt-get update && apt-get upgrade -y && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
# The image has no curl or wget: bash opens the socket and checks for a 200 (liveness only, so a database outage does not mark it unhealthy).
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 \
  CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health/live HTTP/1.0\\r\\nHost: localhost\\r\\n\\r\\n' >&3 && read -r status <&3 && [[ $status == *' 200 '* ]]"]
ENTRYPOINT ["dotnet", "Radar.Api.dll"]
