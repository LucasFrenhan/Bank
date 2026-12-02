# Serviço de bandeira (specs/025-bandeira-externa, R1, R10). Contexto de build: src/bandeira.
# Só HTTPS na porta 8443; certificado e chave montados em /certs (docker-compose.yml).

FROM mcr.microsoft.com/dotnet/sdk:10.0.404-alpine3.24 AS build
WORKDIR /source

# Restore em camada própria para aproveitar o cache
COPY Directory.Build.props Directory.Packages.props ./
COPY src/Bandeira.Api/Bandeira.Api.csproj src/Bandeira.Api/
RUN dotnet restore src/Bandeira.Api/Bandeira.Api.csproj

COPY src/ src/
RUN dotnet publish src/Bandeira.Api/Bandeira.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-alpine3.24 AS final
WORKDIR /app
# curl: healthcheck por HTTPS validando a AC de desenvolvimento (o wget do BusyBox não aceita AC própria)
RUN apk add --no-cache curl
# A porta HTTPS vem de Kestrel:Endpoints (appsettings.json); nenhuma porta HTTP
ENV ASPNETCORE_HTTP_PORTS=
EXPOSE 8443
COPY --from=build /app .
USER app
ENTRYPOINT ["dotnet", "Bandeira.Api.dll"]
