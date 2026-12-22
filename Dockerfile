# Estágio 1 — compilação
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# A restauração ocorre antes da cópia do código para aproveitar o cache
# de camadas: alterações no código não invalidam as dependências.
COPY ["ClickManager.Api/ClickManager.Api.csproj", "ClickManager.Api/"]
COPY ["ClickManager.Contracts/ClickManager.Contracts.csproj", "ClickManager.Contracts/"]
COPY ["Directory.Build.props", ".editorconfig", "./"]
RUN dotnet restore "ClickManager.Api/ClickManager.Api.csproj"

COPY . .
RUN dotnet publish "ClickManager.Api/ClickManager.Api.csproj" \
    -c Release -o /app/publish /p:UseAppHost=false

# Estágio 2 — execução
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Usuário sem privilégio administrativo: um comprometimento do processo
# não concede controle sobre o contêiner.
RUN apt-get update && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && useradd --uid 1001 --no-create-home --shell /usr/sbin/nologin appuser \
    && mkdir -p /app/armazenamento && chown appuser /app/armazenamento
# Em produção a pasta de armazenamento é um volume, e não o disco do contêiner.
USER appuser

COPY --from=build /app/publish .

# Recurso consultado pelo balanceador para decidir se a réplica recebe tráfego.
HEALTHCHECK --interval=15s --timeout=3s --retries=3 \
    CMD curl -f http://localhost:8080/health || exit 1

EXPOSE 8080
ENTRYPOINT ["dotnet", "ClickManager.Api.dll"]
