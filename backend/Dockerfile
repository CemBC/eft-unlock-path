# syntax=docker/dockerfile:1
# .NET SDK 10.0.404 multi-architecture digest, reviewed 2026-12-01.
FROM mcr.microsoft.com/dotnet/sdk:10.0.404@sha256:8c6edfb26c85153f236d26efebd9ad349aec403583f343f201ee67838b23658d AS build
WORKDIR /src

COPY global.json ./
COPY backend/Directory.Build.props backend/
COPY backend/src/EftUnlock.Infrastructure/EftUnlock.Infrastructure.csproj backend/src/EftUnlock.Infrastructure/
COPY backend/src/EftUnlock.Infrastructure/packages.lock.json backend/src/EftUnlock.Infrastructure/
COPY backend/src/EftUnlock.Api/EftUnlock.Api.csproj backend/src/EftUnlock.Api/
COPY backend/src/EftUnlock.Api/packages.lock.json backend/src/EftUnlock.Api/
RUN dotnet restore backend/src/EftUnlock.Api/EftUnlock.Api.csproj --locked-mode

COPY backend/src/ backend/src/
RUN dotnet publish backend/src/EftUnlock.Api/EftUnlock.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

# ASP.NET Core Runtime 10.0.15 multi-architecture digest, reviewed 2026-12-01.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15@sha256:aac50ceef10391e78a899e3d2ccd00bbafa2dcb56ccf4586cbccf00edb84fc21 AS final
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_EnableDiagnostics=0 \
    PORT=8080
EXPOSE 8080

COPY --from=build --chown=$APP_UID:$APP_UID /app/publish ./
USER $APP_UID
ENTRYPOINT ["dotnet", "EftUnlock.Api.dll"]
