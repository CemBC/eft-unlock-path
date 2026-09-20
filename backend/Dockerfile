# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json ./
COPY backend/src/EftUnlock.Infrastructure/EftUnlock.Infrastructure.csproj backend/src/EftUnlock.Infrastructure/
COPY backend/src/EftUnlock.Api/EftUnlock.Api.csproj backend/src/EftUnlock.Api/
RUN dotnet restore backend/src/EftUnlock.Api/EftUnlock.Api.csproj

COPY backend/src/ backend/src/
RUN dotnet publish backend/src/EftUnlock.Api/EftUnlock.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_EnableDiagnostics=0 \
    PORT=8080
EXPOSE 8080

COPY --from=build --chown=$APP_UID:$APP_UID /app/publish ./
USER $APP_UID
ENTRYPOINT ["dotnet", "EftUnlock.Api.dll"]
