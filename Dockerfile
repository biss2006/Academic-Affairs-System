# syntax=docker/dockerfile:1

# The Linux native bridge used by vue-tsc requires glibc on both x64 and arm64.
FROM --platform=$BUILDPLATFORM node:26.14.0-bookworm-slim AS frontend
WORKDIR /source
COPY web/package.json web/pnpm-lock.yaml web/pnpm-workspace.yaml ./web/
RUN npm install --global pnpm@12.31.0 && pnpm --prefix web install --frozen-lockfile
COPY versions.props ./
COPY src/Jiaowu.Api/appsettings.json ./src/Jiaowu.Api/appsettings.json
COPY web/ ./web/
RUN pnpm --prefix web run build

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0-alpine AS build
ARG TARGETARCH
WORKDIR /source
COPY global.json ./
COPY versions.props ./
COPY src/Jiaowu.Api/Jiaowu.Api.csproj ./src/Jiaowu.Api/
COPY src/Jiaowu.Licensing/Jiaowu.Licensing.csproj ./src/Jiaowu.Licensing/
COPY src/Jiaowu.Plugin.Abstractions/Jiaowu.Plugin.Abstractions.csproj ./src/Jiaowu.Plugin.Abstractions/
COPY packages/CaptchaKit/src/CaptchaKit.Core/CaptchaKit.Core.csproj ./packages/CaptchaKit/src/CaptchaKit.Core/
COPY packages/CaptchaKit/src/CaptchaKit.AspNetCore/CaptchaKit.AspNetCore.csproj ./packages/CaptchaKit/src/CaptchaKit.AspNetCore/
RUN dotnet restore ./src/Jiaowu.Api/Jiaowu.Api.csproj --arch "$TARGETARCH"
COPY .env.example ./
COPY src/Jiaowu.Api/ ./src/Jiaowu.Api/
COPY src/Jiaowu.Licensing/ ./src/Jiaowu.Licensing/
COPY src/Jiaowu.Plugin.Abstractions/ ./src/Jiaowu.Plugin.Abstractions/
COPY packages/CaptchaKit/ ./packages/CaptchaKit/
# The API publish target checks for this manifest before including prebuilt wwwroot.
COPY web/package.json ./web/
COPY --from=frontend /source/src/Jiaowu.Api/wwwroot/ ./src/Jiaowu.Api/wwwroot/
RUN dotnet publish ./src/Jiaowu.Api/Jiaowu.Api.csproj \
    --configuration Release \
    --arch "$TARGETARCH" \
    --no-restore \
    --no-self-contained \
    --output /app/publish \
    -p:BuildFrontendOnPublish=false \
    -p:DebugSymbols=false \
    -p:DebugType=None \
    && test -s /app/publish/Jiaowu.Licensing.dll \
    && test -s /app/publish/CaptchaKit.Core.dll \
    && test -s /app/publish/CaptchaKit.AspNetCore.dll \
    && test -s /app/publish/wwwroot/index.html

FROM mcr.microsoft.com/dotnet/aspnet:11.0-alpine AS final
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0 \
    Operations__BackupDirectory=/var/lib/jiaowu/backups \
    Operations__MySqlDumpPath=mariadb-dump \
    Operations__MySqlClientPath=mariadb
EXPOSE 8080
COPY --from=build /app/publish/ ./
ARG UID=10001
RUN apk add --no-cache font-noto-cjk mariadb-client
RUN adduser \
    --disabled-password \
    --gecos "" \
    --home "/nonexistent" \
    --shell "/sbin/nologin" \
    --no-create-home \
    --uid "${UID}" \
    appuser
RUN mkdir -p /var/lib/jiaowu/backups /var/lib/jiaowu/attachments \
    && chown appuser:appuser /var/lib/jiaowu/backups /var/lib/jiaowu/attachments \
    && chmod 700 /var/lib/jiaowu/backups
VOLUME ["/var/lib/jiaowu/backups"]
USER appuser
ENTRYPOINT ["dotnet", "Jiaowu.Api.dll"]
