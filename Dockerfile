FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ERP.Api/ERP.Api.csproj ERP.Api/
COPY ERP.Application/ERP.Application.csproj ERP.Application/
COPY ERP.Domain/ERP.Domain.csproj ERP.Domain/
COPY ERP.Infrastructure/ERP.Infrastructure.csproj ERP.Infrastructure/
RUN dotnet restore ERP.Api/ERP.Api.csproj

COPY . .
RUN dotnet publish ERP.Api/ERP.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates curl gnupg \
    && mkdir -p /usr/share/keyrings \
    && curl -fsSL https://www.postgresql.org/media/keys/ACCC4CF8.asc -o /tmp/pgdg.asc \
    && gpg --dearmor -o /usr/share/keyrings/postgresql.gpg /tmp/pgdg.asc \
    && . /etc/os-release \
    && echo "deb [signed-by=/usr/share/keyrings/postgresql.gpg] https://apt.postgresql.org/pub/repos/apt ${VERSION_CODENAME}-pgdg main" > /etc/apt/sources.list.d/pgdg.list \
    && apt-get update \
    && apt-get install -y --no-install-recommends postgresql-client-18 \
    && pg_dump --version \
    && rm -f /tmp/pgdg.asc \
    && rm -f /etc/apt/sources.list.d/pgdg.list /usr/share/keyrings/postgresql.gpg \
    && apt-get purge -y --auto-remove curl gnupg \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .
RUN mkdir -p /app/App_Data/product-images \
    && chown -R "$APP_UID:$APP_UID" /app

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_URLS=http://0.0.0.0:10000

EXPOSE 10000
USER $APP_UID
ENTRYPOINT ["dotnet", "ERP.Api.dll"]
