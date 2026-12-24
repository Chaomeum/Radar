# Contexto: workers/python. docker build -t radar-worker-python workers/python
# Debian's security index. Mounted into the upgrade step so the CI layer cache reruns it whenever a security fix ships.
FROM scratch AS debian-security
ADD https://deb.debian.org/debian-security/dists/trixie-security/InRelease /InRelease

FROM python:3.12-slim-trixie@sha256:5b5fe805d367f8f5a359ded6ab2652b7f9a206453ee6ee789c0045ba6ec15016
# The pinned base lags Debian security fixes; upgrade so the Trivy gate (HIGH/CRITICAL, fixed) passes.
RUN --mount=type=bind,from=debian-security,target=/tmp/debian-security \
    apt-get update \
 && apt-get upgrade -y --no-install-recommends \
 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
# Dependencies come from the hashed lock (see README, "Regenerar el lock"); the package itself goes in with --no-deps.
COPY requirements.txt ./
RUN pip install --no-cache-dir --require-hashes -r requirements.txt
COPY pyproject.toml ./
COPY radar_worker ./radar_worker
RUN pip install --no-cache-dir --no-deps . \
 && useradd --system --uid 10001 radar
USER radar
ENV PYTHONUNBUFFERED=1
ENTRYPOINT ["python", "-m", "radar_worker"]