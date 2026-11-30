# Backend do Bank — build multi-stage com dois alvos (specs/002-setup-api, research R8;
# specs/010-mensageria-rabbitmq, research R1):
#   api    — API HTTP (alvo padrão do Compose: target: api)
#   worker — despachante do outbox e consumidores do RabbitMQ (target: worker)
# Contexto de build: src/backend

FROM mcr.microsoft.com/dotnet/sdk:10.0.404-alpine3.24 AS build
WORKDIR /source

# Restore em camada própria para aproveitar o cache
COPY Directory.Build.props Directory.Packages.props ./
COPY src/SharedKernel/Bank.SharedKernel/Bank.SharedKernel.csproj src/SharedKernel/Bank.SharedKernel/
COPY src/SharedKernel/Bank.SharedKernel.Infrastructure/Bank.SharedKernel.Infrastructure.csproj src/SharedKernel/Bank.SharedKernel.Infrastructure/
COPY src/SharedKernel/Bank.SharedKernel.Web/Bank.SharedKernel.Web.csproj src/SharedKernel/Bank.SharedKernel.Web/
COPY src/Modulos/Identidade/Bank.Modulos.Identidade.Contratos/Bank.Modulos.Identidade.Contratos.csproj src/Modulos/Identidade/Bank.Modulos.Identidade.Contratos/
COPY src/Modulos/Identidade/Bank.Modulos.Identidade/Bank.Modulos.Identidade.csproj src/Modulos/Identidade/Bank.Modulos.Identidade/
COPY src/Modulos/Contas/Bank.Modulos.Contas.Contratos/Bank.Modulos.Contas.Contratos.csproj src/Modulos/Contas/Bank.Modulos.Contas.Contratos/
COPY src/Modulos/Contas/Bank.Modulos.Contas/Bank.Modulos.Contas.csproj src/Modulos/Contas/Bank.Modulos.Contas/
COPY src/Modulos/Transferencias/Bank.Modulos.Transferencias.Contratos/Bank.Modulos.Transferencias.Contratos.csproj src/Modulos/Transferencias/Bank.Modulos.Transferencias.Contratos/
COPY src/Modulos/Transferencias/Bank.Modulos.Transferencias/Bank.Modulos.Transferencias.csproj src/Modulos/Transferencias/Bank.Modulos.Transferencias/
COPY src/Modulos/Cartoes/Bank.Modulos.Cartoes.Contratos/Bank.Modulos.Cartoes.Contratos.csproj src/Modulos/Cartoes/Bank.Modulos.Cartoes.Contratos/
COPY src/Modulos/Cartoes/Bank.Modulos.Cartoes/Bank.Modulos.Cartoes.csproj src/Modulos/Cartoes/Bank.Modulos.Cartoes/
COPY src/Modulos/Cobrancas/Bank.Modulos.Cobrancas.Contratos/Bank.Modulos.Cobrancas.Contratos.csproj src/Modulos/Cobrancas/Bank.Modulos.Cobrancas.Contratos/
COPY src/Modulos/Cobrancas/Bank.Modulos.Cobrancas/Bank.Modulos.Cobrancas.csproj src/Modulos/Cobrancas/Bank.Modulos.Cobrancas/
COPY src/Modulos/Notificacoes/Bank.Modulos.Notificacoes.Contratos/Bank.Modulos.Notificacoes.Contratos.csproj src/Modulos/Notificacoes/Bank.Modulos.Notificacoes.Contratos/
COPY src/Modulos/Notificacoes/Bank.Modulos.Notificacoes/Bank.Modulos.Notificacoes.csproj src/Modulos/Notificacoes/Bank.Modulos.Notificacoes/
COPY src/Bank.Domain/Bank.Domain.csproj src/Bank.Domain/
COPY src/Bank.Application/Bank.Application.csproj src/Bank.Application/
COPY src/Bank.Infrastructure/Bank.Infrastructure.csproj src/Bank.Infrastructure/
COPY src/Bank.Api/Bank.Api.csproj src/Bank.Api/
COPY src/Bank.Worker/Bank.Worker.csproj src/Bank.Worker/
RUN dotnet restore src/Bank.Api/Bank.Api.csproj \
 && dotnet restore src/Bank.Worker/Bank.Worker.csproj

COPY src/ src/
RUN dotnet publish src/Bank.Api/Bank.Api.csproj -c Release -o /app/api --no-restore \
 && dotnet publish src/Bank.Worker/Bank.Worker.csproj -c Release -o /app/worker --no-restore

# Alpine: inclui o wget do BusyBox, usado pelos healthchecks do Compose
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-alpine3.24 AS base
WORKDIR /app
# Fuso de Brasília para o limite diário: a imagem Alpine não traz /usr/share/zoneinfo
# (specs/009-limite-transferencia, research R4)
RUN apk add --no-cache tzdata
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

FROM base AS worker
COPY --from=build /app/worker .
USER app
ENTRYPOINT ["dotnet", "Bank.Worker.dll"]

# Último estágio: continua sendo o alvo padrão de um "docker build" sem --target
FROM base AS api
COPY --from=build /app/api .
USER app
ENTRYPOINT ["dotnet", "Bank.Api.dll"]
